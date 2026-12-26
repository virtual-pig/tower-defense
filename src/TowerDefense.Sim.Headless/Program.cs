using System.Diagnostics;
using System.Text;
using TowerDefense.Sim.Core;

Console.OutputEncoding = Encoding.UTF8;

var scenario = "recommended";
var repeats = 1;
for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--scenario" && i + 1 < args.Length)
        scenario = args[++i];
    else if (args[i] == "--repeats" && i + 1 < args.Length)
        repeats = int.Parse(args[++i]);
}

var root = RepoPaths.FindRoot();
var config = BalanceConfig.Load(Path.Combine(root, "config", "balance.v0.2.json"));
var stage = StageDef.Load(Path.Combine(root, "config", "stages", "1-1.v0.2.json"));
stage.Validate(config);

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

var sw = Stopwatch.StartNew();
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
sw.Stop();

if (first is null)
    throw new InvalidOperationException("No simulation was run.");

Console.WriteLine($"Outcome: {first.Outcome}");
Console.WriteLine($"Base HP: {first.BaseHp}/{first.BaseMaxHp}");
Console.WriteLine($"Ticks: {first.Tick} ({first.Tick / (double)config.TickRateHz:F2}s)");
Console.WriteLine($"Waves started: {first.WavesStarted}/{first.TotalWaves}");
Console.WriteLine($"Enemies killed: {first.EnemiesKilled}; alive: {first.AliveEnemies}");
Console.WriteLine($"Deployment spent: {first.DeploymentSpent}/{first.DeploymentBudget}");
Console.WriteLine($"Walls destroyed: {first.WallsDestroyed}; defenders lost: {first.DefendersLost}");
Console.WriteLine($"Damage: spears={first.DamageBySpears}; archers={first.DamageByArchers}");
Console.WriteLine($"Final hash: {firstHash:X16}");
if (repeats > 1)
{
    Console.WriteLine($"Determinism: {(mismatches == 0 ? "PASS" : "FAIL")} ({repeats - mismatches}/{repeats} identical), total {sw.ElapsedMilliseconds}ms, avg {sw.Elapsed.TotalMilliseconds / repeats:F2}ms/run");
}
return mismatches == 0 ? 0 : 1;
