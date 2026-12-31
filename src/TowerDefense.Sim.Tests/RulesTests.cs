using TowerDefense.Sim.Core;

namespace TowerDefense.Sim.Tests;

public sealed class RulesTests
{
    [Fact]
    public void ConfigLoadsExpectedBlueprintsAndEnemies()
    {
        var (config, stage) = TestFixtures.Load();

        Assert.Equal("solo-baseline-v0.2", config.RulesetId);
        Assert.Equal(20, config.TickRateHz);
        Assert.Equal(17, config.Grid.Columns);
        Assert.Equal(17, config.Grid.Rows);
        Assert.Equal(3, config.Walls.Count);
        Assert.Equal(3, config.Spears.Count);
        Assert.Equal(3, config.Archers.Count);
        Assert.Equal(9, config.Builds.Count);
        Assert.Equal(
            new[] { "wall_wood", "wall_stone", "spear_wood", "spear_stone", "bow_wood", "bow_stone" },
            config.StartingBlueprints.ToArray());
        Assert.Equal(8, config.Enemies.Count);
        Assert.Equal("1-1", stage.Id);
        Assert.Equal("right", stage.EntryPoint);
        Assert.Equal(220, stage.DeploymentBudget);
        Assert.Equal(new[] { 3, 4, 5, 5, 6 }, stage.Waves.Select(w => w.Count).ToArray());
        Assert.Equal("木墙", config.Builds["wall_wood"].Name);
        Assert.Equal(2_000, config.EnemiesById["raider"].AggroRangeMilliCells);
    }

    [Fact]
    public void ArmorAndPerHitDamageMatchTheBaselineCalculations()
    {
        Assert.Equal(476, CombatMath.MitigationBp(5, 0));
        Assert.Equal(11, CombatMath.PhysicalDamage(12, 5, 0));
        Assert.Equal(12, CombatMath.PhysicalDamage(18, 45, 1_000));
        Assert.Equal(35, CombatMath.PhysicalDamage(14, 0, 2_000, 25_000));
        Assert.Equal(30, CombatMath.FireDamage(20, 15_000));
        Assert.Equal(10, CombatMath.PhysicalDamage(12, 20, 0));
    }

    [Fact]
    public void SevenCellWallForcesAttackAndThreeCellWallIsBypassed()
    {
        var (config, _) = TestFixtures.Load();
        var map = new GameMap(config);
        var entry = map.GetEntryPoint("right");

        HashSet<GridPos> BaseAndWalls(IEnumerable<int> wallY)
        {
            var blocked = new HashSet<GridPos>();
            for (var y = 0; y < map.Height; y++)
                for (var x = 0; x < map.Width; x++)
                    if (map.IsBaseCell(new GridPos(x, y)))
                        blocked.Add(new GridPos(x, y));
            foreach (var y in wallY)
                blocked.Add(new GridPos(12, y));
            return blocked;
        }

        var longWall = GridPathfinder.FindOpenPath(
            map, entry, p => BaseAndWalls(Enumerable.Range(5, 7)).Contains(p), config.Routing.DetourRatioBp);
        Assert.True(longWall.Found);
        Assert.Equal(6, longWall.DirectDistance);
        Assert.Equal(13, longWall.Length);
        Assert.False(longWall.WithinTolerance);

        var shortWall = GridPathfinder.FindOpenPath(
            map, entry, p => BaseAndWalls(Enumerable.Range(7, 3)).Contains(p), config.Routing.DetourRatioBp);
        Assert.True(shortWall.Found);
        Assert.Equal(6, shortWall.DirectDistance);
        Assert.Equal(9, shortWall.Length);
        Assert.True(shortWall.WithinTolerance);
    }

    [Fact]
    public void DestroyedWallCellBecomesAUsableBreach()
    {
        var (config, _) = TestFixtures.Load();
        var map = new GameMap(config);
        var entry = map.GetEntryPoint("right");
        var blocked = new HashSet<GridPos>();
        for (var y = 5; y <= 11; y++)
            blocked.Add(new GridPos(12, y));

        var before = GridPathfinder.FindOpenPath(map, entry, blocked.Contains, config.Routing.DetourRatioBp);
        Assert.False(before.WithinTolerance);

        blocked.Remove(new GridPos(12, 8));
        var after = GridPathfinder.FindOpenPath(map, entry, blocked.Contains, config.Routing.DetourRatioBp);
        Assert.True(after.WithinTolerance);
        Assert.Equal(6, after.Length);
        Assert.Contains(new GridPos(12, 8), after.Steps);
    }

    [Fact]
    public void PlacementRulesRejectInvalidCellsDuplicatesAndOverspending()
    {
        var (config, stage) = TestFixtures.Load();

        Assert.Throws<InvalidOperationException>(() => new BattleSimulation(config, stage, new[]
        {
            new Placement { BlueprintId = "wall_wood", X = 0, Y = 0 },
        }));
        Assert.Throws<InvalidOperationException>(() => new BattleSimulation(config, stage, new[]
        {
            new Placement { BlueprintId = "wall_wood", X = 8, Y = 8 },
        }));
        Assert.Throws<InvalidOperationException>(() => new BattleSimulation(config, stage, new[]
        {
            new Placement { BlueprintId = "wall_wood", X = 12, Y = 8 },
            new Placement { BlueprintId = "wall_wood", X = 12, Y = 8 },
        }));
        Assert.Throws<InvalidOperationException>(() => new BattleSimulation(config, stage, new[]
        {
            new Placement { BlueprintId = "wall_iron", X = 12, Y = 7 },
            new Placement { BlueprintId = "wall_iron", X = 12, Y = 8 },
        }));
        Assert.Throws<InvalidOperationException>(() => new BattleSimulation(config, stage, new[]
        {
            new Placement { BlueprintId = "does_not_exist", X = 12, Y = 8 },
        }));
    }

    [Fact]
    public void PlacementOrderDoesNotChangeCanonicalEntityIdsOrInitialHash()
    {
        var (config, stage) = TestFixtures.Load();
        var forward = TestFixtures.Recommended(stage);
        var reversed = forward.AsEnumerable().Reverse().ToList();

        var a = new BattleSimulation(config, stage, forward).GetSnapshot();
        var b = new BattleSimulation(config, stage, reversed).GetSnapshot();

        Assert.Equal(a.StateHash, b.StateHash);
        Assert.Equal(208, a.DeploymentSpent);
        Assert.Equal(11, a.Defenders.Count);
    }
}
