using TowerDefense.Sim.Core;

namespace TowerDefense.Sim.Tests;

internal static class TestFixtures
{
    public static (BalanceConfig Config, StageDef Stage) Load()
    {
        var root = RepoPaths.FindRoot();
        var config = BalanceConfig.Load(Path.Combine(root, "config", "balance.v0.2.json"));
        var stage = StageDef.Load(Path.Combine(root, "config", "stages", "1-1.v0.2.json"));
        stage.Validate(config);
        return (config, stage);
    }

    public static List<Placement> Recommended(StageDef stage) =>
        stage.RecommendedDefense
            .Select(p => new Placement { BlueprintId = p.BlueprintId, X = p.X, Y = p.Y })
            .ToList();

    public static List<Placement> ShortWall() => new()
    {
        new() { BlueprintId = "wall_wood", X = 12, Y = 7 },
        new() { BlueprintId = "wall_wood", X = 12, Y = 8 },
        new() { BlueprintId = "wall_wood", X = 12, Y = 9 },
        new() { BlueprintId = "spear_wood", X = 11, Y = 7 },
        new() { BlueprintId = "bow_wood", X = 10, Y = 7 },
        new() { BlueprintId = "bow_wood", X = 10, Y = 9 },
    };

    public static StageDef SingleRaiderStage(StageDef source) => new()
    {
        SchemaVersion = source.SchemaVersion,
        Id = source.Id + "-single-raider-test",
        Name = "single-raider priority test",
        RulesetId = source.RulesetId,
        Description = "Test fixture: one raider, first wave at tick 0.",
        DeploymentBudget = source.DeploymentBudget,
        EntryPoint = source.EntryPoint,
        FirstWaveDelayTicks = 0,
        MaxDurationTicks = 3000,
        WaveTrigger = new WaveTriggerDef
        {
            NextWaveAliveRatioBp = source.WaveTrigger.NextWaveAliveRatioBp,
            NextWaveMaxDelayTicks = source.WaveTrigger.NextWaveMaxDelayTicks,
        },
        Waves = new List<WaveDef>
        {
            new() { Wave = 1, EnemyId = "raider", Count = 1, SpawnIntervalTicks = 10 },
        },
        RecommendedDefense = new List<Placement>(),
    };
}
