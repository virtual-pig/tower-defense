using TowerDefense.Sim.Core;

namespace TowerDefense.Sim.Tests;

public sealed class AttackStageTests
{
    [Fact]
    public void AttackCatalogLoadsThreeOneDirectionStages()
    {
        var (_, stages) = TestFixtures.LoadAttackCampaign();

        Assert.Equal(new[] { "A-1", "A-2", "A-3" }, stages.Select(stage => stage.Id).ToArray());
        Assert.Equal(new[] { "right", "left", "bottom" }, stages.Select(stage => stage.EntryPoint).ToArray());
        Assert.All(stages, stage => Assert.NotEmpty(stage.TownDefense));
        Assert.All(stages, stage => Assert.NotEmpty(stage.AllowedAttackers));
    }

    [Fact]
    public void EveryRecommendedAttackForceDestroysTheTownCoreWithinBudget()
    {
        var (config, stages) = TestFixtures.LoadAttackCampaign();

        foreach (var attack in stages)
        {
            var cost = attack.GetForceCost(config, attack.RecommendedForce);
            Assert.True(cost <= attack.AttackBudget, $"{attack.Id} recommended force overspends: {cost}/{attack.AttackBudget}.");
            Assert.All(attack.AllowedAttackers, id => Assert.Contains(id, attack.RecommendedForce.Keys));

            var battleStage = attack.BuildBattleStage(config, attack.RecommendedForce);
            battleStage.Validate(config);
            var placements = battleStage.RecommendedDefense
                .Select(p => new Placement { BlueprintId = p.BlueprintId, X = p.X, Y = p.Y })
                .ToList();
            var sim = new BattleSimulation(config, battleStage, placements);
            sim.RunToCompletion();
            var snapshot = sim.GetSnapshot();

            Assert.True(
                snapshot.BaseHp <= 0,
                $"{attack.Id} recommended attack force did not break the core (core {snapshot.BaseHp}, tick {snapshot.Tick}).");
            Assert.All(battleStage.Waves, wave => Assert.Equal(attack.EntryPoint, wave.EntryPoint));
            Assert.Equal(attack.AllowedAttackers.Count, battleStage.Waves.Count);
        }
    }

    [Fact]
    public void AttackWaveOrderFollowsAllowedAttackersNotDictionaryInsertionOrder()
    {
        var (config, stages) = TestFixtures.LoadAttackCampaign();
        var attack = stages.Single(stage => stage.Id == "A-3");

        var forward = attack.AllowedAttackers.ToDictionary(id => id, id => attack.RecommendedForce[id]);
        var reversed = attack.AllowedAttackers
            .AsEnumerable()
            .Reverse()
            .ToDictionary(id => id, id => attack.RecommendedForce[id]);

        var first = attack.BuildBattleStage(config, forward);
        var second = attack.BuildBattleStage(config, reversed);

        Assert.Equal(
            first.Waves.Select(wave => (wave.EnemyId, wave.Count, wave.SpawnIntervalTicks, wave.EntryPoint)),
            second.Waves.Select(wave => (wave.EnemyId, wave.Count, wave.SpawnIntervalTicks, wave.EntryPoint)));
        Assert.Equal(
            new[]
            {
                "raider", "shield", "torch", "engineer", "catapult", "ram",
                "boss_vanguard", "standard_bearer",
            },
            first.Waves.Select(wave => wave.EnemyId).ToArray());
    }
}
