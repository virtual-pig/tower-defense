using TowerDefense.Sim.Core;

namespace TowerDefense.Sim.Tests;

public sealed class AttackerMechanicsTests
{
    [Fact]
    public void CatapultSplashesAdjacentStructuresButNotSpearmen()
    {
        var (config, stage) = TestFixtures.Load();
        var fixture = TestFixtures.SingleEnemyStage(stage, "catapult");
        fixture.FirstWaveDelayTicks = 0;
        fixture.DeploymentBudget = 300;
        var placements = new List<Placement>();
        for (var y = 6; y <= 10; y++)
            placements.Add(new Placement { BlueprintId = "wall_wood", X = 12, Y = y });
        placements.Add(new Placement { BlueprintId = "spear_wood", X = 11, Y = 8 });

        var sim = new BattleSimulation(config, fixture, placements);
        sim.Step();
        var snapshot = sim.GetSnapshot();
        var tower = config.EnemiesById["catapult"];
        var wall = config.Builds["wall_wood"];
        var primary = CombatMath.PhysicalDamage(tower.DamagePerHit, wall.Armor, tower.ArmorPenBp);
        var splash = CombatMath.PhysicalDamage(
            tower.DamagePerHit, wall.Armor, tower.ArmorPenBp, tower.SplashRatioBp);

        var target = snapshot.Defenders.Single(d => d.X == 12 && d.Y == 8);
        var upper = snapshot.Defenders.Single(d => d.X == 12 && d.Y == 7);
        var lower = snapshot.Defenders.Single(d => d.X == 12 && d.Y == 9);
        var spear = snapshot.Defenders.Single(d => d.X == 11 && d.Y == 8);
        Assert.Equal(wall.MaxHp - primary, target.Hp);
        Assert.Equal(wall.MaxHp - splash, upper.Hp);
        Assert.Equal(wall.MaxHp - splash, lower.Hp);
        Assert.Equal(config.Builds["spear_wood"].MaxHp, spear.Hp);
    }

    [Fact]
    public void StandardBearerBufffitsNearbyAlliesDamage()
    {
        var (config, stage) = TestFixtures.Load();
        var bearer = config.EnemiesById["standard_bearer"];
        bearer.DamagePerHit = 0;
        var fixture = TestFixtures.SingleEnemyStage(stage, "standard_bearer");
        fixture.FirstWaveDelayTicks = 0;
        fixture.WaveTrigger.NextWaveMaxDelayTicks = 0;
        fixture.DeploymentBudget = 300;
        fixture.Waves.Add(new WaveDef
        {
            Wave = 2, EnemyId = "shield", Count = 1, SpawnIntervalTicks = 10, EntryPoint = "right",
        });
        var placements = new List<Placement>();
        for (var y = 6; y <= 10; y++)
            placements.Add(new Placement { BlueprintId = "wall_wood", X = 12, Y = y });

        var sim = new BattleSimulation(config, fixture, placements);
        var wall = config.Builds["wall_wood"];
        var shield = config.EnemiesById["shield"];
        var buffedBase = (int)((long)shield.DamagePerHit * 11_500 / 10_000);
        var expected = CombatMath.PhysicalDamage(
            buffedBase, wall.Armor, shield.ArmorPenBp, shield.StructureDamageMultiplierBp);
        var unbuffed = CombatMath.PhysicalDamage(
            shield.DamagePerHit, wall.Armor, shield.ArmorPenBp, shield.StructureDamageMultiplierBp);

        var damage = 0;
        for (var i = 0; i < 1_000; i++)
        {
            var before = sim.GetSnapshot();
            sim.Step();
            var after = sim.GetSnapshot();
            var previous = before.Defenders.SingleOrDefault(d => d.X == 12 && d.Y == 8);
            var current = after.Defenders.SingleOrDefault(d => d.X == 12 && d.Y == 8);
            if (previous is not null && current is not null && current.Hp < previous.Hp)
            {
                damage = previous.Hp - current.Hp;
                break;
            }
        }

        Assert.True(damage > 0, "The shield should have damaged the wall.");
        Assert.NotEqual(unbuffed, expected);
        Assert.Equal(expected, damage);
    }

    [Fact]
    public void BossSlamHasTelegraphAndSplashesSpearmenBehindTheWall()
    {
        var (config, stage) = TestFixtures.Load();
        var fixture = TestFixtures.SingleEnemyStage(stage, "boss_vanguard");
        fixture.FirstWaveDelayTicks = 0;
        fixture.DeploymentBudget = 1_200;
        var placements = new List<Placement>();
        for (var y = 6; y <= 10; y++)
            placements.Add(new Placement { BlueprintId = "wall_iron", X = 12, Y = y });
        placements.Add(new Placement { BlueprintId = "spear_wood", X = 11, Y = 8 });

        var sim = new BattleSimulation(config, fixture, placements);
        var maxSpearHp = config.Builds["spear_wood"].MaxHp;
        var sawTelegraph = false;
        var firstSpearDamage = 0;
        for (var i = 0; i < 900; i++)
        {
            sim.Step();
            var snapshot = sim.GetSnapshot();
            if (snapshot.Enemies.Any(enemy => enemy.SlamChargeTicks > 0))
                sawTelegraph = true;
            var spear = snapshot.Defenders.SingleOrDefault(d => d.X == 11 && d.Y == 8);
            if (spear is not null && spear.Hp < maxSpearHp)
            {
                firstSpearDamage = maxSpearHp - spear.Hp;
                break;
            }
        }

        var boss = config.EnemiesById["boss_vanguard"];
        var slam = boss.Slam!;
        var slamWallDamage = CombatMath.PhysicalDamage(
            boss.DamagePerHit, config.Builds["wall_iron"].Armor, boss.ArmorPenBp, slam.WallDamageMultiplierBp);
        var splashMultiplier = (int)((long)slam.WallDamageMultiplierBp * slam.SpearBehindWallSplashBp / 10_000);
        var expectedSplash = CombatMath.PhysicalDamage(
            boss.DamagePerHit,
            config.Builds["spear_wood"].Armor + config.Builds["spear_wood"].GarrisonArmorBonus,
            boss.ArmorPenBp,
            splashMultiplier);

        Assert.True(sawTelegraph, "The boss should show a slam telegraph before impact.");
        Assert.Equal(expectedSplash, firstSpearDamage);
        Assert.True(slamWallDamage > CombatMath.PhysicalDamage(
            boss.DamagePerHit, config.Builds["wall_iron"].Armor, boss.ArmorPenBp));
    }
}
