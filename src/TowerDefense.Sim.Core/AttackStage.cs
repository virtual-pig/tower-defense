using System.Text.Json;

namespace TowerDefense.Sim.Core;

/// <summary>
/// A one-direction attack scenario.  The town defense is fixed and becomes the
/// defender placements of the underlying BattleSimulation; the player's chosen
/// attackers become the simulation's waves.  Attack successes are victories in
/// the reverse direction: the town core reaches zero HP.
/// </summary>
public sealed class AttackStageDef
{
    public int SchemaVersion { get; set; } = 1;
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string RulesetId { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string EntryPoint { get; set; } = "right";
    public int AttackBudget { get; set; }
    public int FirstWaveDelayTicks { get; set; } = 60;
    public int MaxDurationTicks { get; set; } = 4_800;
    public int SpawnIntervalTicks { get; set; } = 18;
    public WaveTriggerDef WaveTrigger { get; set; } = new();
    public List<string> AllowedAttackers { get; set; } = new();
    public Dictionary<string, int> RecommendedForce { get; set; } = new();
    public List<Placement> TownDefense { get; set; } = new();

    public int GetForceCost(BalanceConfig config, IReadOnlyDictionary<string, int> force)
    {
        var total = 0;
        foreach (var pair in force)
        {
            if (pair.Value <= 0)
                continue;
            if (!config.EnemiesById.TryGetValue(pair.Key, out var enemy))
                throw new InvalidOperationException($"Unknown attacker '{pair.Key}'.");
            total += enemy.ThreatCost * pair.Value;
        }
        return total;
    }

    public void Validate(BalanceConfig config)
    {
        if (SchemaVersion != 1)
            throw new InvalidOperationException($"Unsupported attack stage schemaVersion: {SchemaVersion}.");
        if (string.IsNullOrWhiteSpace(Id) || string.IsNullOrWhiteSpace(Name))
            throw new InvalidOperationException("Attack stage id and name are required.");
        if (RulesetId != config.RulesetId)
            throw new InvalidOperationException($"Attack stage '{Id}' ruleset '{RulesetId}' does not match '{config.RulesetId}'.");
        if (!config.Grid.EntryPoints.ContainsKey(EntryPoint))
            throw new InvalidOperationException($"Attack stage '{Id}' references unknown entryPoint '{EntryPoint}'.");
        if (AttackBudget <= 0)
            throw new InvalidOperationException($"Attack stage '{Id}' must have a positive attackBudget.");
        if (FirstWaveDelayTicks < 0 || MaxDurationTicks <= 0 || SpawnIntervalTicks <= 0)
            throw new InvalidOperationException($"Attack stage '{Id}' has invalid timing values.");
        if (WaveTrigger.NextWaveAliveRatioBp <= 0 || WaveTrigger.NextWaveAliveRatioBp > SimConstants.BasisPoints)
            throw new InvalidOperationException($"Attack stage '{Id}' has an invalid next-wave alive ratio.");
        if (WaveTrigger.NextWaveMaxDelayTicks < 0)
            throw new InvalidOperationException($"Attack stage '{Id}' has an invalid next-wave max delay.");
        if (AllowedAttackers.Count == 0)
            throw new InvalidOperationException($"Attack stage '{Id}' must allow at least one attacker.");
        if (AllowedAttackers.Distinct(StringComparer.Ordinal).Count() != AllowedAttackers.Count)
            throw new InvalidOperationException($"Attack stage '{Id}' has duplicate allowed attackers.");
        foreach (var attackerId in AllowedAttackers)
        {
            if (!config.EnemiesById.TryGetValue(attackerId, out var attacker))
                throw new InvalidOperationException($"Attack stage '{Id}' allows unknown attacker '{attackerId}'.");
            if (attacker.ThreatCost <= 0)
                throw new InvalidOperationException($"Attacker '{attackerId}' needs a positive threatCost.");
        }
        if (RecommendedForce.Count == 0)
            throw new InvalidOperationException($"Attack stage '{Id}' needs a recommended attack force.");
        foreach (var pair in RecommendedForce)
        {
            if (!AllowedAttackers.Contains(pair.Key, StringComparer.Ordinal))
                throw new InvalidOperationException($"Attack stage '{Id}' recommends disallowed attacker '{pair.Key}'.");
            if (pair.Value <= 0)
                throw new InvalidOperationException($"Attack stage '{Id}' recommends a non-positive count for '{pair.Key}'.");
        }
        if (GetForceCost(config, RecommendedForce) > AttackBudget)
            throw new InvalidOperationException($"Attack stage '{Id}' recommended force exceeds attackBudget.");

        var map = new GameMap(config);
        var cells = new HashSet<GridPos>();
        foreach (var placement in TownDefense)
        {
            if (!config.Builds.ContainsKey(placement.BlueprintId))
                throw new InvalidOperationException($"Attack stage '{Id}' town defense references unknown blueprint '{placement.BlueprintId}'.");
            if (!map.IsBuildable(placement.Cell))
                throw new InvalidOperationException($"Attack stage '{Id}' has an unbuildable town defense cell ({placement.X},{placement.Y}).");
            if (!cells.Add(placement.Cell))
                throw new InvalidOperationException($"Attack stage '{Id}' has duplicate town defense cell ({placement.X},{placement.Y}).");
        }
        if (TownDefense.Count == 0)
            throw new InvalidOperationException($"Attack stage '{Id}' needs a defended town.");
    }

    /// <summary>
    /// Converts this attack scenario plus the player's chosen force into the
    /// regular StageDef consumed by BattleSimulation.  Wave order follows
    /// AllowedAttackers, not dictionary insertion order, so the same force
    /// always yields the same battle regardless of UI click order.
    /// </summary>
    public StageDef BuildBattleStage(BalanceConfig config, IReadOnlyDictionary<string, int> force)
    {
        var allowed = new HashSet<string>(AllowedAttackers, StringComparer.Ordinal);
        foreach (var pair in force)
        {
            if (pair.Value < 0)
                throw new ArgumentOutOfRangeException(nameof(force), $"Negative attacker count for '{pair.Key}'.");
            if (pair.Value > 0 && !allowed.Contains(pair.Key))
                throw new InvalidOperationException($"Attacker '{pair.Key}' is not available in attack stage '{Id}'.");
        }

        var waves = new List<WaveDef>();
        foreach (var attackerId in AllowedAttackers)
        {
            if (!force.TryGetValue(attackerId, out var count) || count <= 0)
                continue;
            waves.Add(new WaveDef
            {
                Wave = waves.Count + 1,
                EnemyId = attackerId,
                Count = count,
                SpawnIntervalTicks = SpawnIntervalTicks,
                EntryPoint = EntryPoint,
            });
        }

        var townBudget = TownDefense.Sum(placement =>
            config.Builds.TryGetValue(placement.BlueprintId, out var build)
                ? build.DeploymentCost
                : throw new InvalidOperationException($"Unknown blueprint '{placement.BlueprintId}'."));
        return new StageDef
        {
            SchemaVersion = 1,
            Id = "attack-" + Id,
            Name = Name,
            RulesetId = RulesetId,
            Description = Description,
            DeploymentBudget = townBudget,
            EntryPoint = EntryPoint,
            FirstWaveDelayTicks = FirstWaveDelayTicks,
            MaxDurationTicks = MaxDurationTicks,
            WaveTrigger = new WaveTriggerDef
            {
                NextWaveAliveRatioBp = WaveTrigger.NextWaveAliveRatioBp,
                NextWaveMaxDelayTicks = WaveTrigger.NextWaveMaxDelayTicks,
            },
            Waves = waves,
            RecommendedDefense = TownDefense
                .Select(placement => new Placement
                {
                    BlueprintId = placement.BlueprintId,
                    X = placement.X,
                    Y = placement.Y,
                })
                .ToList(),
            UnlockRewards = new List<string>(),
        };
    }
}

public static class AttackStageCatalog
{
    public static IReadOnlyList<AttackStageDef> LoadDirectory(string directory, BalanceConfig config)
    {
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException($"Attack stage directory not found: {directory}");
        var stages = Directory
            .GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
            .Select(path =>
            {
                var json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<AttackStageDef>(json, ConfigJson.Options)
                    ?? throw new InvalidOperationException($"Attack stage config is empty: {path}");
            })
            .OrderBy(stage => stage.Id, NaturalIdComparer.Instance)
            .ToList();
        if (stages.Count == 0)
            throw new InvalidOperationException($"No attack stage files found in {directory}.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var stage in stages)
        {
            if (!ids.Add(stage.Id))
                throw new InvalidOperationException($"Duplicate attack stage id: {stage.Id}");
            stage.Validate(config);
        }
        return stages;
    }
}
