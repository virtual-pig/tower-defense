using TowerDefense.Sim.Core;

namespace TowerDefense.Sim.Tests;

public sealed class ProgressionTests
{
    [Fact]
    public void FreshCampaignStartsWithSixBlueprintsAndOnlyTheFirstStage()
    {
        var (config, stages) = TestFixtures.LoadCampaign();
        var progress = new CampaignProgress();

        Assert.True(progress.IsStageUnlocked("1-1", stages));
        Assert.False(progress.IsStageUnlocked("1-2", stages));
        Assert.False(progress.IsStageUnlocked("1-9", stages));
        Assert.False(progress.IsStageUnlocked("9-9", stages));
        Assert.Equal(
            new[] { "bow_stone", "bow_wood", "spear_stone", "spear_wood", "wall_stone", "wall_wood" },
            progress.UnlockedBlueprints(config, stages).OrderBy(id => id, StringComparer.Ordinal).ToArray());
        Assert.Throws<InvalidOperationException>(() =>
            progress.RecordVictory("1-2", 1000, 10, config, stages));
    }

    [Fact]
    public void ClearingTheCampaignUnlocksStagesAndIronBlueprintsInOrder()
    {
        var (config, stages) = TestFixtures.LoadCampaign();
        var progress = new CampaignProgress();
        var rewards = new Dictionary<string, IReadOnlyList<string>>();

        foreach (var stage in stages)
        {
            Assert.True(progress.IsStageUnlocked(stage.Id, stages), $"{stage.Id} should be unlocked before playing it.");
            var unlocked = progress.UnlockedBlueprints(config, stages);
            Assert.All(stage.RecommendedDefense, placement =>
                Assert.Contains(placement.BlueprintId, unlocked));
            rewards[stage.Id] = progress.RecordVictory(stage.Id, 1000, 120, config, stages);
        }

        Assert.Equal(new[] { "wall_iron" }, rewards["1-6"]);
        Assert.Equal(new[] { "spear_iron" }, rewards["1-7"]);
        Assert.Equal(new[] { "bow_iron" }, rewards["1-8"]);
        Assert.Empty(rewards["1-9"]);
        Assert.Empty(rewards["1-10"]);
        Assert.Empty(rewards["1-1"]);
        Assert.False(progress.IsStageUnlocked("1-11", stages));

        var allBlueprints = progress.UnlockedBlueprints(config, stages);
        Assert.Equal(9, allBlueprints.Count);
        Assert.Contains("wall_iron", allBlueprints);
        Assert.Contains("spear_iron", allBlueprints);
        Assert.Contains("bow_iron", allBlueprints);
        Assert.Equal("1-6", progress.UnlockSourceForBlueprint("wall_iron", stages)?.Id);
        Assert.Equal("1-7", progress.UnlockSourceForBlueprint("spear_iron", stages)?.Id);
        Assert.Equal("1-8", progress.UnlockSourceForBlueprint("bow_iron", stages)?.Id);
        Assert.Equal("1-10", progress.CurrentStageId);
        Assert.Equal(3, progress.BestStars("1-10"));
        Assert.Equal(1000, progress.BestBaseHp("1-10"));
        Assert.Equal(120, progress.BestTimeTicks("1-10"));
    }

    [Fact]
    public void BestRecordsAreKeptWhenAStageIsReplayed()
    {
        var (config, stages) = TestFixtures.LoadCampaign();
        var progress = new CampaignProgress();

        progress.RecordVictory("1-1", 450, 900, config, stages);
        Assert.Equal(2, progress.BestStars("1-1"));
        Assert.Equal(450, progress.BestBaseHp("1-1"));
        Assert.Equal(900, progress.BestTimeTicks("1-1"));

        progress.RecordVictory("1-1", 1000, 700, config, stages);
        Assert.Equal(3, progress.BestStars("1-1"));
        Assert.Equal(1000, progress.BestBaseHp("1-1"));
        Assert.Equal(700, progress.BestTimeTicks("1-1"));

        progress.RecordVictory("1-1", 500, 1200, config, stages);
        Assert.Equal(3, progress.BestStars("1-1"));
        Assert.Equal(1000, progress.BestBaseHp("1-1"));
        Assert.Equal(700, progress.BestTimeTicks("1-1"));
        Assert.Equal(2, CampaignProgress.StarsFor(400, 1000));
        Assert.Equal(1, CampaignProgress.StarsFor(1, 1000));
        Assert.Equal(0, CampaignProgress.StarsFor(0, 1000));
    }

    [Fact]
    public void SaveRoundTripsAndAnInvalidFileIsBackedUp()
    {
        var (config, stages) = TestFixtures.LoadCampaign();
        var directory = Path.Combine(Path.GetTempPath(), "TowerDefenseSimTests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "campaign_progress.json");
        try
        {
            var progress = new CampaignProgress();
            progress.RecordVictory("1-1", 1000, 700, config, stages);
            progress.Normalize();
            CampaignProgressStorage.Save(path, progress);

            var loaded = CampaignProgressStorage.LoadOrNew(path);
            Assert.Equal(CampaignProgress.CurrentSchemaVersion, loaded.SchemaVersion);
            Assert.Equal("1-1", loaded.CurrentStageId);
            Assert.True(loaded.IsCleared("1-1"));
            Assert.Equal(3, loaded.BestStars("1-1"));
            Assert.Equal(1000, loaded.BestBaseHp("1-1"));
            Assert.Equal(700, loaded.BestTimeTicks("1-1"));
            var json = File.ReadAllText(path);
            Assert.Contains("\"currentStageId\"", json);
            Assert.Contains("\"bestStars\"", json);

            File.WriteAllText(path, "{ this is not valid JSON");
            var recovered = CampaignProgressStorage.LoadOrNew(path);
            Assert.False(recovered.IsCleared("1-1"));
            Assert.Equal("1-1", recovered.CurrentStageId);
            Assert.True(File.Exists(path + ".invalid"));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }
}
