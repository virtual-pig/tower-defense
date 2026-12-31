using TowerDefense.Sim.Core;

namespace TowerDefense.Sim.Tests;

public sealed class CampaignTests
{
    [Fact]
    public void CatalogLoadsTenOrderedStages()
    {
        var (_, stages) = TestFixtures.LoadCampaign();

        Assert.Equal(
            new[] { "1-1", "1-2", "1-3", "1-4", "1-5", "1-6", "1-7", "1-8", "1-9", "1-10" },
            stages.Select(stage => stage.Id).ToArray());
        Assert.Equal("bottom", stages.Single(stage => stage.Id == "1-3").EntryPoint);
        Assert.Equal("left", stages.Single(stage => stage.Id == "1-4").EntryPoint);
    }

    [Fact]
    public void EveryRecommendedDefenseWinsWithinItsBudget()
    {
        var (config, stages) = TestFixtures.LoadCampaign();

        foreach (var stage in stages)
        {
            var placements = TestFixtures.Recommended(stage);
            var sim = new BattleSimulation(config, stage, placements);
            sim.RunToCompletion();
            var snapshot = sim.GetSnapshot();

            Assert.True(
                snapshot.Outcome == BattleOutcome.Victory,
                $"{stage.Id} recommended defense did not win (base {snapshot.BaseHp}, wave {snapshot.WavesStarted}/{snapshot.TotalWaves}).");
            Assert.True(snapshot.BaseHp >= 800, $"{stage.Id} reference defense dropped below 3-star base HP: {snapshot.BaseHp}.");
            Assert.True(snapshot.DeploymentSpent <= stage.DeploymentBudget, $"{stage.Id} overspent its deployment budget.");
            Assert.Equal(stage.Waves.Count, snapshot.WavesStarted);
            Assert.InRange(stage.Waves.Count, 5, 10);
            Assert.Equal(stage.Waves.Sum(w => w.Count), snapshot.EnemiesKilled);
        }
    }

    [Fact]
    public void LaterStagesIntroduceTheFirstBatchEnemyRoster()
    {
        var (_, stages) = TestFixtures.LoadCampaign();
        var laterWaves = stages
            .Where(stage => stage.Id != "1-1")
            .SelectMany(stage => stage.Waves)
            .ToList();

        Assert.Contains("shield", laterWaves.Select(w => w.EnemyId));
        Assert.Contains("torch", laterWaves.Select(w => w.EnemyId));
        Assert.Contains("engineer", laterWaves.Select(w => w.EnemyId));
        Assert.Contains(stages.Single(s => s.Id == "1-2").Waves, w => w.EnemyId == "shield");
        Assert.Contains(stages.Single(s => s.Id == "1-3").Waves, w => w.EnemyId == "torch");
        Assert.Contains(stages.Single(s => s.Id == "1-4").Waves, w => w.EnemyId == "engineer");
    }

    [Fact]
    public void IronTierStagesEachIntroduceTheirNewDefense()
    {
        var (_, stages) = TestFixtures.LoadCampaign();
        var stage16 = stages.Single(stage => stage.Id == "1-6");
        var stage17 = stages.Single(stage => stage.Id == "1-7");
        var stage18 = stages.Single(stage => stage.Id == "1-8");
        var stage19 = stages.Single(stage => stage.Id == "1-9");

        Assert.DoesNotContain(stage16.RecommendedDefense, p => p.BlueprintId == "wall_iron");
        Assert.Contains(stage17.RecommendedDefense, p => p.BlueprintId == "wall_iron");
        Assert.DoesNotContain(stage17.RecommendedDefense, p => p.BlueprintId == "spear_iron");
        Assert.Contains(stage18.RecommendedDefense, p => p.BlueprintId == "spear_iron");
        Assert.DoesNotContain(stage18.RecommendedDefense, p => p.BlueprintId == "bow_iron");
        Assert.Contains(stage19.RecommendedDefense, p => p.BlueprintId == "bow_iron");
        Assert.Equal(new[] { "wall_iron" }, stage16.UnlockRewards);
        Assert.Equal(new[] { "spear_iron" }, stage17.UnlockRewards);
        Assert.Equal(new[] { "bow_iron" }, stage18.UnlockRewards);
        Assert.Empty(stage19.UnlockRewards);
    }

    [Fact]
    public void CompleteDefenseStageUsesEveryDefenderAndEveryAttacker()
    {
        var (_, stages) = TestFixtures.LoadCampaign();
        var stage110 = stages.Single(stage => stage.Id == "1-10");
        var usedBlueprints = stage110.RecommendedDefense.Select(p => p.BlueprintId).Distinct().ToArray();
        var usedAttackers = stage110.Waves.Select(w => w.EnemyId).Distinct().ToArray();

        Assert.Equal(9, usedBlueprints.Length);
        Assert.Contains("wall_wood", usedBlueprints);
        Assert.Contains("wall_stone", usedBlueprints);
        Assert.Contains("wall_iron", usedBlueprints);
        Assert.Contains("spear_wood", usedBlueprints);
        Assert.Contains("spear_stone", usedBlueprints);
        Assert.Contains("spear_iron", usedBlueprints);
        Assert.Contains("bow_wood", usedBlueprints);
        Assert.Contains("bow_stone", usedBlueprints);
        Assert.Contains("bow_iron", usedBlueprints);
        Assert.Equal(8, usedAttackers.Length);
        Assert.Contains("raider", usedAttackers);
        Assert.Contains("shield", usedAttackers);
        Assert.Contains("torch", usedAttackers);
        Assert.Contains("engineer", usedAttackers);
        Assert.Contains("catapult", usedAttackers);
        Assert.Contains("ram", usedAttackers);
        Assert.Contains("standard_bearer", usedAttackers);
        Assert.Contains("boss_vanguard", usedAttackers);
        Assert.Empty(stage110.UnlockRewards);
    }

    [Fact]
    public void TwoSidedStagesUseBothDeclaredEntrances()
    {
        var (_, stages) = TestFixtures.LoadCampaign();
        var stage15 = stages.Single(stage => stage.Id == "1-5");
        var stage16 = stages.Single(stage => stage.Id == "1-6");

        Assert.Equal(new[] { "right", "top" }, stage15.ActiveEntryPoints());
        Assert.Equal(new[] { "left", "bottom" }, stage16.ActiveEntryPoints());
        Assert.Equal(new[] { "right", "top" }, stage15.Waves.Select(stage15.GetEffectiveEntryPoint).Distinct().ToArray());
        Assert.Equal(new[] { "left", "bottom" }, stage16.Waves.Select(stage16.GetEffectiveEntryPoint).Distinct().ToArray());
    }

    [Fact]
    public void WaveEntryPointOverrideControlsSpawnCell()
    {
        var (config, stage) = TestFixtures.Load();
        var topWaveStage = TestFixtures.SingleEnemyStage(stage, "raider", "top");
        topWaveStage.Validate(config);
        var sim = new BattleSimulation(config, topWaveStage, Array.Empty<Placement>());

        while (sim.GetSnapshot().Enemies.Count == 0 && sim.CurrentTick < 100)
            sim.Step();

        var enemy = Assert.Single(sim.GetSnapshot().Enemies);
        Assert.Equal("top", topWaveStage.GetEffectiveEntryPoint(0));
        Assert.Equal(8, enemy.X);
        Assert.Equal(0, enemy.Y);
    }

    [Theory]
    [InlineData("torch")]
    [InlineData("engineer")]
    public void FireAndSiegeUnitsPreferAReachableWallOverANearbySpearman(string enemyId)
    {
        var (config, stage) = TestFixtures.Load();
        var fixture = TestFixtures.SingleEnemyStage(stage, enemyId);
        var placements = new[]
        {
            new Placement { BlueprintId = "wall_wood", X = 12, Y = 8 },
            new Placement { BlueprintId = "spear_wood", X = 14, Y = 7 },
        };
        var sim = new BattleSimulation(config, fixture, placements);
        var sawWallTarget = false;
        var sawSpearTarget = false;

        while (sim.Outcome == BattleOutcome.Ongoing && sim.CurrentTick < 800 && !sawWallTarget)
        {
            sim.Step();
            var snapshot = sim.GetSnapshot();
            var kinds = snapshot.Defenders.ToDictionary(d => d.Id, d => d.Kind);
            foreach (var enemy in snapshot.Enemies)
            {
                if (enemy.TargetDefenderId is not int id || !kinds.TryGetValue(id, out var kind))
                    continue;
                if (kind == BuildKind.Wall)
                    sawWallTarget = true;
                else if (kind == BuildKind.Spear)
                    sawSpearTarget = true;
            }
        }

        Assert.True(sawWallTarget, $"{enemyId} should acquire the wall as its primary target.");
        Assert.False(sawSpearTarget, $"{enemyId} should not chase the nearby spearman while a primary wall is available.");
    }
}
