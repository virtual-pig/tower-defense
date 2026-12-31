using System.Text.Json;

namespace TowerDefense.Sim.Core;

public static class SimConstants
{
    public const int BasisPoints = 10_000;
    public const int MilliCellsPerCell = 1_000;
    public const int MaxMitigationBp = 7_500;
    /// <summary>Half of the 0.6-cell-wide line used by the bed crossbow.</summary>
    public const int LinePierceHalfWidthMilliCells = 300;
}

public sealed class BalanceConfig
{
    public int SchemaVersion { get; set; }
    public string RulesetId { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public int TickRateHz { get; set; } = 20;
    public GridConfig Grid { get; set; } = new();
    public RoutingConfig Routing { get; set; } = new();
    public CoreDef Core { get; set; } = new();
    public List<string> StartingBlueprints { get; set; } = new();
    public List<WallDef> Walls { get; set; } = new();
    public List<SpearDef> Spears { get; set; } = new();
    public List<ArcherDef> Archers { get; set; } = new();
    public List<EnemyDef> Enemies { get; set; } = new();

    private readonly Dictionary<string, BuildDef> _builds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, EnemyDef> _enemiesById = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, BuildDef> Builds => _builds;
    public IReadOnlyDictionary<string, EnemyDef> EnemiesById => _enemiesById;
    public IReadOnlyList<BuildDef> BuildList { get; private set; } = Array.Empty<BuildDef>();

    public static BalanceConfig Load(string path)
    {
        var json = File.ReadAllText(path);
        var config = JsonSerializer.Deserialize<BalanceConfig>(json, ConfigJson.Options)
            ?? throw new InvalidOperationException($"Balance config is empty: {path}");
        config.PrepareAndValidate();
        return config;
    }

    public void PrepareAndValidate()
    {
        if (TickRateHz != 20)
            throw new InvalidOperationException($"Only 20Hz is supported in v0.2, got {TickRateHz}Hz.");
        if (SchemaVersion != 2)
            throw new InvalidOperationException($"Unsupported balance schemaVersion: {SchemaVersion}.");
        if (string.IsNullOrWhiteSpace(RulesetId))
            throw new InvalidOperationException("rulesetId is required.");
        if (string.IsNullOrWhiteSpace(Routing.Movement) || Routing.Movement != "fourNeighbor")
            throw new InvalidOperationException($"Unsupported routing.movement: {Routing.Movement}.");
        if (Routing.DetourRatioBp <= 0)
            throw new InvalidOperationException("routing.detourRatioBp must be positive.");
        if (Grid.Columns <= 0 || Grid.Rows <= 0)
            throw new InvalidOperationException("Grid dimensions must be positive.");
        if (Core.MaxHp <= 0)
            throw new InvalidOperationException("core.maxHp must be positive.");
        if (StartingBlueprints.Count == 0)
            throw new InvalidOperationException("startingBlueprints must contain at least one blueprint.");

        _builds.Clear();
        _enemiesById.Clear();
        var builds = new List<BuildDef>();

        foreach (var wall in Walls)
        {
            var def = new BuildDef
            {
                Id = wall.Id,
                Name = wall.Name,
                Kind = BuildKind.Wall,
                Tier = wall.Tier,
                DeploymentCost = wall.DeploymentCost,
                MaxHp = wall.MaxHp,
                Armor = wall.Armor,
                FireMultiplierBp = wall.FireMultiplierBp,
                BlocksMovement = wall.BlocksMovement,
            };
            AddBuild(def, builds);
        }

        foreach (var spear in Spears)
        {
            var def = new BuildDef
            {
                Id = spear.Id,
                Name = spear.Name,
                Kind = BuildKind.Spear,
                Tier = spear.Tier,
                DeploymentCost = spear.DeploymentCost,
                MaxHp = spear.MaxHp,
                Armor = spear.Armor,
                FireMultiplierBp = 10_000,
                DamageType = spear.DamageType,
                DamagePerHit = spear.DamagePerHit,
                AttackIntervalTicks = spear.AttackIntervalTicks,
                ArmorPenBp = spear.ArmorPenBp,
                RangeMilliCells = spear.RangeMilliCells,
                MoveSpeedMilliCellsPerSec = spear.MoveSpeedMilliCellsPerSec,
                GarrisonArmorBonus = spear.GarrisonArmorBonus,
                BlocksMovement = spear.BlocksMovement,
            };
            AddBuild(def, builds);
        }

        foreach (var archer in Archers)
        {
            var def = new BuildDef
            {
                Id = archer.Id,
                Name = archer.Name,
                Kind = BuildKind.Archer,
                Tier = archer.Tier,
                DeploymentCost = archer.DeploymentCost,
                MaxHp = archer.MaxHp,
                Armor = archer.Armor,
                FireMultiplierBp = 10_000,
                DamageType = archer.DamageType,
                DamagePerHit = archer.DamagePerHit,
                AttackIntervalTicks = archer.AttackIntervalTicks,
                ArmorPenBp = archer.ArmorPenBp,
                RangeMilliCells = archer.RangeMilliCells,
                MinRangeMilliCells = archer.MinRangeMilliCells,
                SiegeDamageMultiplierBp = archer.SiegeDamageMultiplierBp,
                PierceCount = archer.PierceCount,
                PierceFalloffBp = archer.PierceFalloffBp.ToArray(),
                Traits = archer.Traits.ToArray(),
                BlocksMovement = archer.BlocksMovement,
            };
            AddBuild(def, builds);
        }

        BuildList = builds;

        foreach (var enemy in Enemies)
        {
            if (string.IsNullOrWhiteSpace(enemy.Id))
                throw new InvalidOperationException("Enemy id is required.");
            if (!_enemiesById.TryAdd(enemy.Id, enemy))
                throw new InvalidOperationException($"Duplicate enemy id: {enemy.Id}");
            if (enemy.MaxHp <= 0 || enemy.AttackIntervalTicks <= 0 || enemy.DamagePerHit < 0)
                throw new InvalidOperationException($"Enemy {enemy.Id} has invalid combat values.");
            if (enemy.RangeMilliCells < 0 || enemy.MoveSpeedMilliCellsPerSec <= 0)
                throw new InvalidOperationException($"Enemy {enemy.Id} has invalid range or speed.");
            if (enemy.AggroRangeMilliCells < enemy.RangeMilliCells)
                throw new InvalidOperationException($"Enemy {enemy.Id} aggro range must be at least its attack range.");
            if (enemy.SplashRadiusMilliCells < 0 || enemy.SplashRatioBp < 0 || enemy.SplashRatioBp > SimConstants.BasisPoints)
                throw new InvalidOperationException($"Enemy {enemy.Id} has invalid splash values.");
            if (enemy.SplashRadiusMilliCells > 0
                && (enemy.SplashRatioBp == 0
                    || enemy.SplashTargets.Length == 0
                    || enemy.SplashTargets.Any(target => target is not ("wall" or "emplacement" or "core"))))
                throw new InvalidOperationException($"Enemy {enemy.Id} has an incomplete splash definition.");
            if (enemy.Aura is { } aura
                && (aura.RadiusMilliCells <= 0
                    || aura.DamageBonusBp < 0
                    || aura.SpeedBonusBp < 0
                    || (aura.DamageBonusBp == 0 && aura.SpeedBonusBp == 0)))
                throw new InvalidOperationException($"Enemy {enemy.Id} has invalid aura values.");
            if (enemy.Slam is { } slam
                && (slam.IntervalTicks <= 0
                    || slam.TelegraphTicks < 0
                    || slam.TelegraphTicks >= slam.IntervalTicks
                    || slam.WallDamageMultiplierBp <= 0
                    || slam.SpearBehindWallSplashBp < 0
                    || slam.SpearBehindWallSplashBp > SimConstants.BasisPoints))
                throw new InvalidOperationException($"Enemy {enemy.Id} has invalid slam values.");
        }

        if (!_enemiesById.ContainsKey("raider"))
            throw new InvalidOperationException("Enemy 'raider' is required for the 1-1 prototype.");
        if (Grid.EntryPoints.Count == 0)
            throw new InvalidOperationException("At least one entry point is required.");

        void AddBuild(BuildDef def, List<BuildDef> target)
        {
            if (string.IsNullOrWhiteSpace(def.Id) || string.IsNullOrWhiteSpace(def.Name))
                throw new InvalidOperationException("Blueprint id and name are required.");
            if (def.MaxHp <= 0 || def.DeploymentCost < 0)
                throw new InvalidOperationException($"Blueprint {def.Id} has invalid HP or cost.");
            if (def.Kind != BuildKind.Wall)
            {
                if (def.DamagePerHit <= 0 || def.AttackIntervalTicks <= 0)
                    throw new InvalidOperationException($"Blueprint {def.Id} has invalid attack values.");
                if (def.RangeMilliCells <= 0)
                    throw new InvalidOperationException($"Blueprint {def.Id} has invalid range.");
                if (def.MinRangeMilliCells < 0 || def.MinRangeMilliCells > def.RangeMilliCells)
                    throw new InvalidOperationException($"Blueprint {def.Id} has an invalid minimum range.");
                if (def.PierceCount < 0 || def.PierceCount > 3)
                    throw new InvalidOperationException($"Blueprint {def.Id} has an invalid pierce count.");
                if (def.PierceCount > 0 && def.PierceFalloffBp.Length < def.PierceCount)
                    throw new InvalidOperationException($"Blueprint {def.Id} needs one pierce falloff per target.");
                if (def.PierceFalloffBp.Any(falloff => falloff <= 0 || falloff > SimConstants.BasisPoints))
                    throw new InvalidOperationException($"Blueprint {def.Id} has an invalid pierce falloff.");
            }
            if (!_builds.TryAdd(def.Id, def))
                throw new InvalidOperationException($"Duplicate blueprint id: {def.Id}");
            target.Add(def);
        }

        foreach (var blueprintId in StartingBlueprints)
        {
            if (!_builds.ContainsKey(blueprintId))
                throw new InvalidOperationException($"Unknown starting blueprint '{blueprintId}'.");
        }
        if (StartingBlueprints.Distinct(StringComparer.Ordinal).Count() != StartingBlueprints.Count)
            throw new InvalidOperationException("startingBlueprints contains duplicate ids.");
    }
}

public enum BuildKind
{
    Wall,
    Spear,
    Archer,
}

public sealed class BuildDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public BuildKind Kind { get; init; }
    public int Tier { get; init; }
    public int DeploymentCost { get; init; }
    public int MaxHp { get; init; }
    public int Armor { get; init; }
    public int FireMultiplierBp { get; init; } = SimConstants.BasisPoints;
    public string DamageType { get; init; } = "pierce";
    public int DamagePerHit { get; init; }
    public int AttackIntervalTicks { get; init; }
    public int ArmorPenBp { get; init; }
    public int RangeMilliCells { get; init; }
    public int MinRangeMilliCells { get; init; }
    public int MoveSpeedMilliCellsPerSec { get; init; }
    public int GarrisonArmorBonus { get; init; }
    public int SiegeDamageMultiplierBp { get; init; } = SimConstants.BasisPoints;
    public int PierceCount { get; init; }
    public int[] PierceFalloffBp { get; init; } = Array.Empty<int>();
    public string[] Traits { get; init; } = Array.Empty<string>();
    public bool BlocksMovement { get; init; } = true;
    public bool CanAttack => Kind != BuildKind.Wall;
}

public sealed class GridConfig
{
    public int Columns { get; set; }
    public int Rows { get; set; }
    public BaseRectConfig Base { get; set; } = new();
    public Dictionary<string, GridPointConfig> EntryPoints { get; set; } = new();
    public bool BorderBuildable { get; set; }
    public string FirstStageAttackSide { get; set; } = string.Empty;
    public string FirstStageEntryPoint { get; set; } = string.Empty;
}

public sealed class BaseRectConfig
{
    public int XMin { get; set; }
    public int XMax { get; set; }
    public int YMin { get; set; }
    public int YMax { get; set; }
}

public sealed class GridPointConfig
{
    public int X { get; set; }
    public int Y { get; set; }
}

public sealed class RoutingConfig
{
    public string Movement { get; set; } = "fourNeighbor";
    public string Heuristic { get; set; } = "manhattan";
    public int DetourRatioBp { get; set; }
    public bool RecomputeOnWallBreach { get; set; }
    public bool WallsBlockMovement { get; set; }
    public bool DefendersBlockMovement { get; set; }
    public bool DestroyedWallBecomesPassable { get; set; }
    public bool RangedAttacksIgnoreWalls { get; set; }
    public string Fallback { get; set; } = string.Empty;
}

public sealed class CoreDef
{
    public string Id { get; set; } = "core";
    public string Name { get; set; } = "基地";
    public int MaxHp { get; set; }
    public int Armor { get; set; }
    public int FireMultiplierBp { get; set; } = 10_000;
}

public sealed class WallDef
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Tier { get; set; }
    public int DeploymentCost { get; set; }
    public int MaxHp { get; set; }
    public int Armor { get; set; }
    public int FireMultiplierBp { get; set; } = 10_000;
    public bool BlocksMovement { get; set; } = true;
}

public sealed class SpearDef
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Tier { get; set; }
    public int DeploymentCost { get; set; }
    public int MaxHp { get; set; }
    public int Armor { get; set; }
    public string DamageType { get; set; } = "pierce";
    public int DamagePerHit { get; set; }
    public int AttackIntervalTicks { get; set; }
    public int Dps { get; set; }
    public int ArmorPenBp { get; set; }
    public int RangeMilliCells { get; set; }
    public int MoveSpeedMilliCellsPerSec { get; set; }
    public int GarrisonArmorBonus { get; set; }
    public bool BlocksMovement { get; set; } = true;
}

public sealed class ArcherDef
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Tier { get; set; }
    public int DeploymentCost { get; set; }
    public int MaxHp { get; set; }
    public int Armor { get; set; }
    public string DamageType { get; set; } = "pierce";
    public int DamagePerHit { get; set; }
    public int AttackIntervalTicks { get; set; }
    public int Dps { get; set; }
    public int ArmorPenBp { get; set; }
    public int RangeMilliCells { get; set; }
    public int MinRangeMilliCells { get; set; }
    public int SiegeDamageMultiplierBp { get; set; } = 10_000;
    public int PierceCount { get; set; }
    public int[] PierceFalloffBp { get; set; } = Array.Empty<int>();
    public string[] Traits { get; set; } = Array.Empty<string>();
    public bool BlocksMovement { get; set; } = true;
}

public sealed class EnemyDef
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public bool IsBoss { get; set; }
    public int MaxHp { get; set; }
    public int Armor { get; set; }
    public int MoveSpeedMilliCellsPerSec { get; set; }
    public string DamageType { get; set; } = "pierce";
    public int DamagePerHit { get; set; }
    public int AttackIntervalTicks { get; set; }
    public int Dps { get; set; }
    public int ArmorPenBp { get; set; }
    public int RangeMilliCells { get; set; }
    public int AggroRangeMilliCells { get; set; } = 3_000;
    public int MinRangeMilliCells { get; set; }
    public int StructureDamageMultiplierBp { get; set; } = 10_000;
    public int SplashRadiusMilliCells { get; set; }
    public int SplashRatioBp { get; set; }
    public string[] SplashTargets { get; set; } = Array.Empty<string>();
    public int ThreatCost { get; set; }
    public string[] Tags { get; set; } = Array.Empty<string>();
    /// <summary>
    /// Optional target classes this enemy prefers over ordinary defenders.
    /// "wall" = walls, "emplacement" = archer towers, "core" = the base.
    /// An empty list keeps the original defender-first behaviour.
    /// </summary>
    public string[] PrimaryTargets { get; set; } = Array.Empty<string>();
    public AuraDef? Aura { get; set; }
    public SlamDef? Slam { get; set; }
}

public sealed class AuraDef
{
    public int RadiusMilliCells { get; set; }
    public int DamageBonusBp { get; set; }
    public int SpeedBonusBp { get; set; }
    public bool Stacks { get; set; }
}

public sealed class SlamDef
{
    public int IntervalTicks { get; set; }
    public int TelegraphTicks { get; set; }
    public int WallDamageMultiplierBp { get; set; }
    public int SpearBehindWallSplashBp { get; set; }
}

public sealed class StageDef
{
    public int SchemaVersion { get; set; }
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string RulesetId { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int DeploymentBudget { get; set; }
    public string EntryPoint { get; set; } = "right";
    public int FirstWaveDelayTicks { get; set; }
    public int MaxDurationTicks { get; set; }
    public WaveTriggerDef WaveTrigger { get; set; } = new();
    public List<WaveDef> Waves { get; set; } = new();
    public List<Placement> RecommendedDefense { get; set; } = new();
    /// <summary>
    /// Blueprint ids granted by the first clear of this stage.  The blueprints
    /// become available for the following stage; the reward is persisted in the
    /// campaign save alongside the stage's best stars and base HP.
    /// </summary>
    public List<string> UnlockRewards { get; set; } = new();

    public string GetEffectiveEntryPoint(int waveIndex) =>
        GetEffectiveEntryPoint(Waves[waveIndex]);

    public string GetEffectiveEntryPoint(WaveDef wave) =>
        string.IsNullOrWhiteSpace(wave.EntryPoint) ? EntryPoint : wave.EntryPoint;

    /// <summary>
    /// Distinct entry points used by this stage, in wave order.  A stage with
    /// only the legacy stage-level entryPoint simply returns that one.
    /// </summary>
    public IReadOnlyList<string> ActiveEntryPoints()
    {
        var result = new List<string>();
        foreach (var wave in Waves)
        {
            var entry = GetEffectiveEntryPoint(wave);
            if (!result.Contains(entry))
                result.Add(entry);
        }
        if (result.Count == 0)
            result.Add(EntryPoint);
        return result;
    }

    public static StageDef Load(string path)
    {
        var json = File.ReadAllText(path);
        var stage = JsonSerializer.Deserialize<StageDef>(json, ConfigJson.Options)
            ?? throw new InvalidOperationException($"Stage config is empty: {path}");
        return stage;
    }

    public void Validate(BalanceConfig config)
    {
        if (RulesetId != config.RulesetId)
            throw new InvalidOperationException($"Stage ruleset '{RulesetId}' does not match balance ruleset '{config.RulesetId}'.");
        if (DeploymentBudget < 0)
            throw new InvalidOperationException("deploymentBudget must be non-negative.");
        if (MaxDurationTicks <= 0 || FirstWaveDelayTicks < 0)
            throw new InvalidOperationException("Invalid stage timing values.");
        if (!config.Grid.EntryPoints.ContainsKey(EntryPoint))
            throw new InvalidOperationException($"Unknown entryPoint '{EntryPoint}'.");
        if (Waves.Count == 0)
            throw new InvalidOperationException("Stage must have at least one wave.");
        if (WaveTrigger.NextWaveAliveRatioBp <= 0 || WaveTrigger.NextWaveAliveRatioBp > 10_000)
            throw new InvalidOperationException("Invalid next-wave alive ratio.");
        if (WaveTrigger.NextWaveMaxDelayTicks < 0)
            throw new InvalidOperationException("Invalid next-wave max delay.");
        for (var i = 0; i < Waves.Count; i++)
        {
            var wave = Waves[i];
            if (wave.Count <= 0 || wave.SpawnIntervalTicks <= 0)
                throw new InvalidOperationException($"Wave {i + 1} has invalid count or spawn interval.");
            if (!config.EnemiesById.ContainsKey(wave.EnemyId))
                throw new InvalidOperationException($"Wave {i + 1} references unknown enemy '{wave.EnemyId}'.");
            var entryPoint = GetEffectiveEntryPoint(wave);
            if (!config.Grid.EntryPoints.ContainsKey(entryPoint))
                throw new InvalidOperationException($"Wave {i + 1} references unknown entryPoint '{entryPoint}'.");
        }
        if (UnlockRewards.Distinct(StringComparer.Ordinal).Count() != UnlockRewards.Count)
            throw new InvalidOperationException($"Stage {Id} has duplicate unlock rewards.");
        foreach (var blueprintId in UnlockRewards)
        {
            if (!config.Builds.ContainsKey(blueprintId))
                throw new InvalidOperationException($"Stage {Id} unlocks unknown blueprint '{blueprintId}'.");
        }
    }
}

public sealed class WaveTriggerDef
{
    public int NextWaveAliveRatioBp { get; set; } = 2_000;
    public int NextWaveMaxDelayTicks { get; set; } = 360;
}

public sealed class WaveDef
{
    public int Wave { get; set; }
    public string EnemyId { get; set; } = "raider";
    public int Count { get; set; }
    public int SpawnIntervalTicks { get; set; } = 12;
    /// <summary>Optional override of the stage-level entry point for this wave.</summary>
    public string? EntryPoint { get; set; }
}

public sealed class Placement
{
    public string BlueprintId { get; set; } = string.Empty;
    public int X { get; set; }
    public int Y { get; set; }

    public GridPos Cell => new(X, Y);
}

internal static class ConfigJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
}

public static class RepoPaths
{
    public static string FindRoot(string? startDirectory = null)
    {
        var dir = new DirectoryInfo(startDirectory ?? AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "config", "balance.v0.2.json")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Cannot locate repository root containing config/balance.v0.2.json.");
    }
}
