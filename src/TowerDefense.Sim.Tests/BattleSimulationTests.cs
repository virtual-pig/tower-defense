using TowerDefense.Sim.Core;

namespace TowerDefense.Sim.Tests;

public sealed class BattleSimulationTests
{
    [Fact]
    public void RecommendedDefenseWinsStage11()
    {
        var (config, stage) = TestFixtures.Load();
        var sim = new BattleSimulation(config, stage, TestFixtures.Recommended(stage));
        sim.RunToCompletion();
        var snapshot = sim.GetSnapshot();

        Assert.Equal(BattleOutcome.Victory, snapshot.Outcome);
        Assert.Equal(23, snapshot.EnemiesKilled);
        Assert.Equal(0, snapshot.AliveEnemies);
        Assert.Equal(5, snapshot.WavesStarted);
        Assert.True(snapshot.BaseHp >= 800, $"Base HP was {snapshot.BaseHp}");
        Assert.True(snapshot.Tick > 0);
        Assert.True(snapshot.DamageBySpears > 0);
        Assert.True(snapshot.DamageByArchers > 0);
        Assert.True(snapshot.WallsDestroyed >= 1);
    }

    [Fact]
    public void EmptyDefenseLoses()
    {
        var (config, stage) = TestFixtures.Load();
        var sim = new BattleSimulation(config, stage, Array.Empty<Placement>());
        sim.RunToCompletion();
        var snapshot = sim.GetSnapshot();

        Assert.Equal(BattleOutcome.Defeat, snapshot.Outcome);
        Assert.Equal(0, snapshot.BaseHp);
        Assert.Equal(0, snapshot.EnemiesKilled);
    }

    [Fact]
    public void ShortWallIsBypassedInsteadOfBeingAttacked()
    {
        var (config, stage) = TestFixtures.Load();
        var sim = new BattleSimulation(config, stage, TestFixtures.ShortWall());
        sim.RunToCompletion();
        var snapshot = sim.GetSnapshot();

        Assert.Equal(0, snapshot.WallsDestroyed);
        Assert.True(snapshot.EnemiesKilled > 0);
        Assert.True(snapshot.DefendersLost > 0, "With the new priority, bypassing raiders should attack reachable defenders.");
    }

    [Fact]
    public void ReachableDefenderInAggroRangeIsAttackedBeforeAdvancingToBase()
    {
        var (config, stage) = TestFixtures.Load();
        var singleRaiderStage = TestFixtures.SingleRaiderStage(stage);
        var placements = new[]
        {
            new Placement { BlueprintId = "bow_wood", X = 12, Y = 7 },
        };
        var sim = new BattleSimulation(config, singleRaiderStage, placements);
        var sawDefenderTarget = false;
        var sawBaseDamage = false;

        while (sim.Outcome == BattleOutcome.Ongoing && sim.CurrentTick < 3000)
        {
            sim.Step();
            var snapshot = sim.GetSnapshot();
            if (snapshot.Enemies.Any(e => e.TargetDefenderId is not null))
                sawDefenderTarget = true;
            if (snapshot.BaseHp < snapshot.BaseMaxHp)
                sawBaseDamage = true;
        }
        var final = sim.GetSnapshot();

        Assert.Equal(BattleOutcome.Victory, final.Outcome);
        Assert.True(sawDefenderTarget, "The raider should divert to the nearby reachable archer.");
        Assert.False(sawBaseDamage, "The raider should not reach the base before dealing with the archer.");
        Assert.Equal(0, final.WallsDestroyed);
    }

    [Fact]
    public void DefenderBehindAnIntactWallIsNotChasedThroughTheWall()
    {
        var (config, stage) = TestFixtures.Load();
        var singleRaiderStage = TestFixtures.SingleRaiderStage(stage);
        var placements = new List<Placement>();
        for (var y = 5; y <= 11; y++)
            placements.Add(new Placement { BlueprintId = "wall_wood", X = 12, Y = y });
        placements.Add(new Placement { BlueprintId = "spear_wood", X = 11, Y = 8 });
        var sim = new BattleSimulation(config, singleRaiderStage, placements);
        var sawDefenderTarget = false;

        while (sim.Outcome == BattleOutcome.Ongoing && sim.CurrentTick < 3000)
        {
            sim.Step();
            if (sim.GetSnapshot().Enemies.Any(e => e.TargetDefenderId is not null))
                sawDefenderTarget = true;
        }
        var final = sim.GetSnapshot();

        Assert.Equal(BattleOutcome.Victory, final.Outcome);
        Assert.False(sawDefenderTarget, "A defender behind an intact wall is not reachable and must not be focused.");
        Assert.Equal(0, final.WallsDestroyed);
        Assert.Equal(0, final.DefendersLost);
    }

    [Fact]
    public void RunningTheSameBattleRepeatedlyProducesTheSameHash()
    {
        var (config, stage) = TestFixtures.Load();
        var placements = TestFixtures.Recommended(stage);
        ulong? expected = null;

        for (var i = 0; i < 200; i++)
        {
            var sim = new BattleSimulation(config, stage, placements);
            sim.RunToCompletion();
            var snapshot = sim.GetSnapshot();
            expected ??= snapshot.StateHash;
            Assert.Equal(expected.Value, snapshot.StateHash);
        }
    }
}
