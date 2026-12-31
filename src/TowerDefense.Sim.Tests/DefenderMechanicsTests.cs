using TowerDefense.Sim.Core;

namespace TowerDefense.Sim.Tests;

public sealed class DefenderMechanicsTests
{
    [Fact]
    public void IronBlueprintsMatchTheSoloBaselineNumbers()
    {
        var (config, _) = TestFixtures.Load();
        var ironWall = config.Builds["wall_iron"];
        var ironSpear = config.Builds["spear_iron"];
        var bedCrossbow = config.Builds["bow_iron"];

        Assert.Equal(140, ironWall.DeploymentCost);
        Assert.Equal(2_000, ironWall.MaxHp);
        Assert.Equal(55, ironWall.Armor);
        Assert.Equal(8_000, ironWall.FireMultiplierBp);
        Assert.Equal(16, CombatMath.FireDamage(20, ironWall.FireMultiplierBp));

        Assert.Equal(100, ironSpear.DeploymentCost);
        Assert.Equal(680, ironSpear.MaxHp);
        Assert.Equal(30, ironSpear.Armor);
        Assert.Equal(66, ironSpear.DamagePerHit);
        Assert.Equal(15, ironSpear.AttackIntervalTicks);
        Assert.Equal(5_000, ironSpear.ArmorPenBp);
        Assert.Equal(2_800, ironSpear.RangeMilliCells);
        Assert.Equal(1_300, ironSpear.MoveSpeedMilliCellsPerSec);
        Assert.Equal(88, ironSpear.DamagePerHit * config.TickRateHz / ironSpear.AttackIntervalTicks);

        Assert.Equal(100, bedCrossbow.DeploymentCost);
        Assert.Equal(600, bedCrossbow.MaxHp);
        Assert.Equal(25, bedCrossbow.Armor);
        Assert.Equal(123, bedCrossbow.DamagePerHit);
        Assert.Equal(30, bedCrossbow.AttackIntervalTicks);
        Assert.Equal(4_000, bedCrossbow.ArmorPenBp);
        Assert.Equal(6_000, bedCrossbow.RangeMilliCells);
        Assert.Equal(1_500, bedCrossbow.MinRangeMilliCells);
        Assert.Equal(15_000, bedCrossbow.SiegeDamageMultiplierBp);
        Assert.Equal(3, bedCrossbow.PierceCount);
        Assert.Equal(new[] { 10_000, 7_000, 5_000 }, bedCrossbow.PierceFalloffBp);
        Assert.Equal(82, bedCrossbow.DamagePerHit * config.TickRateHz / bedCrossbow.AttackIntervalTicks);

        Assert.Contains("siege_engine", config.EnemiesById["catapult"].Tags);
        Assert.Contains("siege_engine", config.EnemiesById["ram"].Tags);
        Assert.Contains("siege_engine", config.EnemiesById["boss_vanguard"].Tags);
        Assert.DoesNotContain("siege_engine", config.EnemiesById["engineer"].Tags);
    }

    [Fact]
    public void BedCrossbowCannotFireAtAnEnemyInsideItsMinimumRange()
    {
        var (config, stage) = TestFixtures.Load();
        var fixture = TestFixtures.SingleEnemyStage(stage, "raider");
        fixture.FirstWaveDelayTicks = 0;
        fixture.MaxDurationTicks = 3_000;
        var placements = new[]
        {
            new Placement { BlueprintId = "bow_iron", X = 15, Y = 8 },
        };
        var sim = new BattleSimulation(config, fixture, placements);

        for (var i = 0; i < 100; i++)
            sim.Step();

        var snapshot = sim.GetSnapshot();
        var defender = Assert.Single(snapshot.Defenders);
        var enemy = Assert.Single(snapshot.Enemies);
        Assert.Equal(-9999, defender.LastAttackTick);
        Assert.Null(defender.TargetEnemyId);
        Assert.Equal(config.EnemiesById["raider"].MaxHp, enemy.Hp);
        Assert.True(defender.Hp < defender.MaxHp, "The raider should be attacking the adjacent bed crossbow.");
    }

    [Theory]
    [InlineData("engineer", 10_000)]
    [InlineData("catapult", 15_000)]
    public void ArcherSiegeBonusOnlyAppliesToSiegeEngines(string enemyId, int expectedMultiplierBp)
    {
        var (config, stage) = TestFixtures.Load();
        var fixture = TestFixtures.SingleEnemyStage(stage, enemyId);
        fixture.FirstWaveDelayTicks = 0;
        fixture.DeploymentBudget = 150;
        var placements = new[]
        {
            new Placement { BlueprintId = "bow_iron", X = 10, Y = 8 },
        };
        var sim = new BattleSimulation(config, fixture, placements);
        sim.Step();

        var snapshot = sim.GetSnapshot();
        var enemy = Assert.Single(snapshot.Enemies);
        var enemyDef = config.EnemiesById[enemyId];
        var bed = config.Builds["bow_iron"];
        var expectedDamage = CombatMath.PhysicalDamage(
            bed.DamagePerHit, enemyDef.Armor, bed.ArmorPenBp, expectedMultiplierBp);

        Assert.Equal(enemyDef.MaxHp - expectedDamage, enemy.Hp);
    }

    [Fact]
    public void BedCrossbowPiercesAtMostThreeEnemiesWithTheConfiguredFalloff()
    {
        var (config, stage) = TestFixtures.Load();
        var fixture = TestFixtures.SingleEnemyStage(stage, "shield");
        fixture.FirstWaveDelayTicks = 0;
        fixture.MaxDurationTicks = 3_000;
        fixture.DeploymentBudget = 300;
        fixture.Waves[0].Count = 4;
        fixture.Waves[0].SpawnIntervalTicks = 1;
        var placements = new List<Placement>();
        for (var y = 5; y <= 11; y++)
            placements.Add(new Placement { BlueprintId = "wall_wood", X = 12, Y = y });
        placements.Add(new Placement { BlueprintId = "bow_iron", X = 10, Y = 8 });
        var sim = new BattleSimulation(config, fixture, placements);

        int? firstAttackTick = null;
        BattleSnapshot? beforeMultiHit = null;
        BattleSnapshot? afterMultiHit = null;
        for (var guard = 0; guard < 240; guard++)
        {
            var before = sim.GetSnapshot();
            sim.Step();
            var after = sim.GetSnapshot();
            var defender = Assert.Single(after.Defenders, item => item.BlueprintId == "bow_iron");
            if (defender.LastAttackTick < 0)
                continue;
            if (firstAttackTick is null)
            {
                firstAttackTick = defender.LastAttackTick;
                continue;
            }
            if (defender.LastAttackTick > firstAttackTick.Value)
            {
                beforeMultiHit = before;
                afterMultiHit = after;
                break;
            }
        }

        Assert.NotNull(beforeMultiHit);
        Assert.NotNull(afterMultiHit);
        Assert.Equal(4, beforeMultiHit!.Enemies.Count);
        var beforeHp = beforeMultiHit.Enemies.ToDictionary(enemy => enemy.Id, enemy => enemy.Hp);
        var afterHp = afterMultiHit!.Enemies.ToDictionary(enemy => enemy.Id, enemy => enemy.Hp);
        var damages = beforeHp
            .Select(pair => pair.Value - afterHp[pair.Key])
            .Where(damage => damage > 0)
            .OrderByDescending(damage => damage)
            .ToArray();

        var shieldArmor = config.EnemiesById["shield"].Armor;
        var bed = config.Builds["bow_iron"];
        var expected = bed.PierceFalloffBp
            .Select(falloff => CombatMath.PhysicalDamage(
                bed.DamagePerHit, shieldArmor, bed.ArmorPenBp, falloff))
            .OrderByDescending(damage => damage)
            .ToArray();
        var debug = string.Join("; ", beforeHp.Select(pair =>
            $"id{pair.Key} hp{pair.Value}->{afterHp[pair.Key]}"));
        Assert.True(damages.Length == 3, $"Expected three pierce hits, got {damages.Length}: {debug}; before={string.Join(";", beforeMultiHit.Enemies.Select(e => $"{e.Id}@({e.X},{e.Y})"))} after={string.Join(";", afterMultiHit.Enemies.Select(e => $"{e.Id}@({e.X},{e.Y})"))}");
        Assert.Equal(expected, damages);
        Assert.Single(afterHp, pair => pair.Value == beforeHp[pair.Key]);
    }
}
