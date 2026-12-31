using System.Diagnostics;
using System.Text;
using TowerDefense.Sim.Core;

Console.OutputEncoding = Encoding.UTF8;

var scenario = "recommended";
var repeats = 1;
var stageId = "1-1";
var allStages = false;
var attackStageId = string.Empty;
var allAttackStages = false;
for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--scenario" && i + 1 < args.Length)
        scenario = args[++i];
    else if (args[i] == "--repeats" && i + 1 < args.Length)
        repeats = int.Parse(args[++i]);
    else if (args[i] == "--stage" && i + 1 < args.Length)
        stageId = args[++i];
    else if (args[i] == "--all-stages")
        allStages = true;
    else if (args[i] == "--attack-stage" && i + 1 < args.Length)
        attackStageId = args[++i];
    else if (args[i] == "--all-attack-stages")
        allAttackStages = true;
}

var root = RepoPaths.FindRoot();
var config = BalanceConfig.Load(Path.Combine(root, "config", "balance.v0.2.json"));
var stages = StageCatalog.LoadDirectory(Path.Combine(root, "config", "stages"), config);
var attackDirectory = Path.Combine(root, "config", "attack_stages");
var attackStages = Directory.Exists(attackDirectory)
    ? AttackStageCatalog.LoadDirectory(attackDirectory, config)
    : Array.Empty<AttackStageDef>();

if (allAttackStages || !string.IsNullOrEmpty(attackStageId))
{
    if (scenario != "recommended")
        throw new ArgumentException("Attack stage runs currently support only the recommended scenario.");
    var candidates = allAttackStages
        ? attackStages
        : new[] { attackStages.FirstOrDefault(stage => stage.Id == attackStageId)
            ?? throw new ArgumentException($"Unknown attack stage '{attackStageId}'. Available: {string.Join(", ", attackStages.Select(s => s.Id))}") };
    var failed = false;
    Console.WriteLine($"Attack stages: {candidates.Count}; attack budget total: see per-stage; repeats: {repeats}");
    foreach (var attack in candidates)
    {
        var battleStage = attack.BuildBattleStage(config, attack.RecommendedForce);
        var attackPlacements = battleStage.RecommendedDefense
            .Select(p => new Placement { BlueprintId = p.BlueprintId, X = p.X, Y = p.Y })
            .ToList();
        var run = RunBattle(config, battleStage, attackPlacements, repeats);
        var s = run.First;
        var won = s.BaseHp <= 0;
        Console.WriteLine(
            $"{attack.Id} | {attack.Name} | {(won ? "AttackSuccess" : "AttackFailed")} | " +
            $"core {s.BaseHp}/{s.BaseMaxHp} | {s.Tick / (double)config.TickRateHz:F2}s | " +
            $"attackers alive {s.AliveEnemies} | killed {s.EnemiesKilled}/{battleStage.Waves.Sum(w => w.Count)} | " +
            $"spent {attack.GetForceCost(config, attack.RecommendedForce)}/{attack.AttackBudget} | " +
            $"defenders lost {s.DefendersLost} | walls destroyed {s.WallsDestroyed} | " +
            $"entry {attack.EntryPoint} | hash {run.FirstHash:X16}" +
            (repeats > 1 ? $" | determinism {run.Mismatches == 0}" : string.Empty));
        if (!won || run.Mismatches != 0)
            failed = true;
    }
    return failed ? 1 : 0;
}

if (allStages)
{
    if (scenario != "recommended")
        throw new ArgumentException("--all-stages currently supports only the recommended scenario.");

    var failed = false;
    Console.WriteLine($"Ruleset: {config.RulesetId}; stages: {stages.Count}; repeats: {repeats}");
    foreach (var candidate in stages)
    {
        var stagePlacements = candidate.RecommendedDefense
            .Select(p => new Placement { BlueprintId = p.BlueprintId, X = p.X, Y = p.Y })
            .ToList();
        var run = RunBattle(config, candidate, stagePlacements, repeats);
        var s = run.First;
        Console.WriteLine(
            $"{candidate.Id} | {candidate.Name} | {s.Outcome} | base {s.BaseHp}/{s.BaseMaxHp} | " +
            $"{s.Tick / (double)config.TickRateHz:F2}s | kills {s.EnemiesKilled}/{candidate.Waves.Sum(w => w.Count)} | " +
            $"spent {s.DeploymentSpent}/{s.DeploymentBudget} | entries {string.Join(',', candidate.ActiveEntryPoints())} | " +
            $"hash {run.FirstHash:X16}" +
            (repeats > 1 ? $" | determinism {run.Mismatches == 0}" : string.Empty));
        if (run.First.Outcome != BattleOutcome.Victory || run.Mismatches != 0)
            failed = true;
    }
    return failed ? 1 : 0;
}

var stage = stages.FirstOrDefault(s => s.Id == stageId)
    ?? throw new ArgumentException($"Unknown stage '{stageId}'. Available: {string.Join(", ", stages.Select(s => s.Id))}");

List<Placement> placements = scenario switch
{
    "empty" => new List<Placement>(),
    "recommended" => stage.RecommendedDefense
        .Select(p => new Placement { BlueprintId = p.BlueprintId, X = p.X, Y = p.Y })
        .ToList(),
    "shortwall" => new List<Placement>
    {
        new() { BlueprintId = "wall_wood", X = 12, Y = 7 },
        new() { BlueprintId = "wall_wood", X = 12, Y = 8 },
        new() { BlueprintId = "wall_wood", X = 12, Y = 9 },
        new() { BlueprintId = "spear_wood", X = 11, Y = 7 },
        new() { BlueprintId = "bow_wood", X = 10, Y = 7 },
        new() { BlueprintId = "bow_wood", X = 10, Y = 9 },
    },
    _ => throw new ArgumentException($"Unknown scenario '{scenario}'. Use recommended, shortwall or empty."),
};

Console.WriteLine($"Ruleset: {config.RulesetId}");
Console.WriteLine($"Stage: {stage.Id} - {stage.Name}");
Console.WriteLine($"Scenario: {scenario}; placements: {placements.Count}; repeats: {repeats}");

var result = RunBattle(config, stage, placements, repeats);
var first = result.First;
var firstHash = result.FirstHash;
var mismatches = result.Mismatches;

Console.WriteLine($"Outcome: {first.Outcome}");
Console.WriteLine($"Base HP: {first.BaseHp}/{first.BaseMaxHp}");
Console.WriteLine($"Ticks: {first.Tick} ({first.Tick / (double)config.TickRateHz:F2}s)");
Console.WriteLine($"Waves started: {first.WavesStarted}/{first.TotalWaves}");
Console.WriteLine($"Entries: {string.Join(", ", stage.ActiveEntryPoints())}");
Console.WriteLine($"Enemies killed: {first.EnemiesKilled}; alive: {first.AliveEnemies}");
Console.WriteLine($"Deployment spent: {first.DeploymentSpent}/{first.DeploymentBudget}");
Console.WriteLine($"Walls destroyed: {first.WallsDestroyed}; defenders lost: {first.DefendersLost}");
Console.WriteLine($"Damage: spears={first.DamageBySpears}; archers={first.DamageByArchers}");
Console.WriteLine($"Final hash: {firstHash:X16}");
if (repeats > 1)
{
    Console.WriteLine($"Determinism: {(mismatches == 0 ? "PASS" : "FAIL")} ({repeats - mismatches}/{repeats} identical), total {result.ElapsedMs}ms, avg {result.ElapsedMs / (double)repeats:F2}ms/run");
}
return mismatches == 0 ? 0 : 1;

static (BattleSnapshot First, ulong FirstHash, int Mismatches, long ElapsedMs) RunBattle(
    BalanceConfig config,
    StageDef stage,
    List<Placement> placements,
    int repeats)
{
    if (repeats <= 0)
        throw new ArgumentOutOfRangeException(nameof(repeats));

    var stopwatch = Stopwatch.StartNew();
    BattleSnapshot? first = null;
    ulong? firstHash = null;
    var mismatches = 0;
    for (var run = 0; run < repeats; run++)
    {
        var sim = new BattleSimulation(config, stage, placements);
        sim.RunToCompletion();
        var snapshot = sim.GetSnapshot();
        first ??= snapshot;
        if (firstHash is null)
            firstHash = snapshot.StateHash;
        else if (firstHash != snapshot.StateHash)
            mismatches++;
    }
    stopwatch.Stop();

    if (first is null || firstHash is null)
        throw new InvalidOperationException("No simulation was run.");
    return (first, firstHash.Value, mismatches, stopwatch.ElapsedMilliseconds);
}
