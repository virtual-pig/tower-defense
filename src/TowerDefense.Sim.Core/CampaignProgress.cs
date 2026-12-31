using System.Text;
using System.Text.Json;

namespace TowerDefense.Sim.Core;

public sealed class StageRecord
{
    public bool Cleared { get; set; }
    public int BestStars { get; set; }
    public int BestBaseHp { get; set; }
    public int BestTimeTicks { get; set; }
}

/// <summary>
/// Serializable local campaign progress: cleared stages, best stars/base HP/time,
/// and the last selected stage.  Stage and blueprint unlocks are derived from
/// cleared stages plus the static starting-blueprint list, so a save cannot
/// silently desynchronise those two views.
/// </summary>
public sealed class CampaignProgress
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public string CurrentStageId { get; set; } = "1-1";
    public Dictionary<string, StageRecord> Stages { get; set; } = new(StringComparer.Ordinal);

    public StageRecord? FindRecord(string stageId) =>
        Stages.TryGetValue(stageId, out var record) ? record : null;

    public bool IsCleared(string stageId) => FindRecord(stageId)?.Cleared == true;

    public int BestStars(string stageId) => FindRecord(stageId)?.BestStars ?? 0;

    public int BestBaseHp(string stageId) => FindRecord(stageId)?.BestBaseHp ?? 0;

    public int BestTimeTicks(string stageId) => FindRecord(stageId)?.BestTimeTicks ?? 0;

    public static int StarsFor(int baseHp, int baseMaxHp)
    {
        if (baseHp <= 0 || baseMaxHp <= 0)
            return 0;
        var ratio = baseHp / (double)baseMaxHp;
        return ratio >= 0.8 ? 3 : ratio >= 0.4 ? 2 : 1;
    }

    public bool IsStageUnlocked(string stageId, IReadOnlyList<StageDef> stages)
    {
        var index = -1;
        for (var i = 0; i < stages.Count; i++)
        {
            if (stages[i].Id == stageId)
            {
                index = i;
                break;
            }
        }
        if (index < 0)
            return false;
        if (index == 0 || IsCleared(stageId))
            return true;
        return IsCleared(stages[index - 1].Id);
    }

    public IReadOnlySet<string> UnlockedBlueprints(BalanceConfig config, IReadOnlyList<StageDef> stages)
    {
        var unlocked = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in config.StartingBlueprints)
        {
            if (config.Builds.ContainsKey(id))
                unlocked.Add(id);
        }
        foreach (var stage in stages)
        {
            if (!IsCleared(stage.Id))
                continue;
            foreach (var reward in stage.UnlockRewards)
            {
                if (config.Builds.ContainsKey(reward))
                    unlocked.Add(reward);
            }
        }
        return unlocked;
    }

    public StageDef? UnlockSourceForBlueprint(string blueprintId, IReadOnlyList<StageDef> stages)
    {
        foreach (var stage in stages)
        {
            if (stage.UnlockRewards.Contains(blueprintId, StringComparer.Ordinal))
                return stage;
        }
        return null;
    }

    /// <summary>
    /// Records a victory and returns the blueprint ids unlocked by this clear,
    /// in config order.  Replaying a stage with a worse result never lowers a
    /// saved best record.
    /// </summary>
    public IReadOnlyList<string> RecordVictory(
        string stageId,
        int baseHp,
        int elapsedTicks,
        BalanceConfig config,
        IReadOnlyList<StageDef> stages)
    {
        var knownStage = stages.Any(stage => stage.Id == stageId);
        if (!knownStage)
            throw new InvalidOperationException($"Cannot record unknown stage '{stageId}'.");
        if (!IsStageUnlocked(stageId, stages))
            throw new InvalidOperationException($"Stage '{stageId}' is still locked.");
        if (baseHp <= 0)
            throw new ArgumentOutOfRangeException(nameof(baseHp));
        if (elapsedTicks < 0)
            throw new ArgumentOutOfRangeException(nameof(elapsedTicks));

        var before = UnlockedBlueprints(config, stages);
        if (!Stages.TryGetValue(stageId, out var record))
        {
            record = new StageRecord();
            Stages[stageId] = record;
        }
        var stars = StarsFor(baseHp, config.Core.MaxHp);
        record.Cleared = true;
        record.BestStars = Math.Max(record.BestStars, stars);
        record.BestBaseHp = Math.Max(record.BestBaseHp, baseHp);
        record.BestTimeTicks = record.BestTimeTicks <= 0
            ? elapsedTicks
            : Math.Min(record.BestTimeTicks, elapsedTicks);
        CurrentStageId = stageId;

        var after = UnlockedBlueprints(config, stages);
        return config.BuildList
            .Where(build => after.Contains(build.Id) && !before.Contains(build.Id))
            .Select(build => build.Id)
            .ToList();
    }

    public void Normalize()
    {
        SchemaVersion = CurrentSchemaVersion;
        if (Stages is null)
            Stages = new Dictionary<string, StageRecord>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(CurrentStageId))
            CurrentStageId = "1-1";
        foreach (var record in Stages.Values)
        {
            if (record is null)
                continue;
            record.BestStars = Math.Clamp(record.BestStars, 0, 3);
            record.BestBaseHp = Math.Max(0, record.BestBaseHp);
            record.BestTimeTicks = Math.Max(0, record.BestTimeTicks);
            if (!record.Cleared && record.BestStars > 0)
                record.Cleared = true;
        }
    }
}

public static class CampaignProgressStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Loads local progress, or starts a fresh campaign when no save exists.  An
    /// unreadable/invalid save is copied to *.invalid before a new campaign is
    /// returned, so a bad file never crashes the game and is not silently lost.
    /// </summary>
    public static CampaignProgress LoadOrNew(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
            return new CampaignProgress();
        try
        {
            var progress = JsonSerializer.Deserialize<CampaignProgress>(
                File.ReadAllText(fullPath), JsonOptions);
            if (progress is null || progress.SchemaVersion != CampaignProgress.CurrentSchemaVersion)
            {
                BackupInvalid(fullPath);
                return new CampaignProgress();
            }
            progress.Normalize();
            return progress;
        }
        catch (Exception exception) when (
            exception is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            BackupInvalid(fullPath);
            return new CampaignProgress();
        }
    }

    public static void Save(string path, CampaignProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new ArgumentException("Save path has no directory.", nameof(path));
        Directory.CreateDirectory(directory);
        progress.Normalize();
        var json = JsonSerializer.Serialize(progress, JsonOptions);
        var temporaryPath = fullPath + ".tmp";
        File.WriteAllText(temporaryPath, json, new UTF8Encoding(false));
        File.Move(temporaryPath, fullPath, overwrite: true);
    }

    private static void BackupInvalid(string path)
    {
        try
        {
            File.Copy(path, path + ".invalid", overwrite: true);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // The game can always fall back to a fresh campaign even if the
            // optional backup cannot be written.
        }
    }
}
