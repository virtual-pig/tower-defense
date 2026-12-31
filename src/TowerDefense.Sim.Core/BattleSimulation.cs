namespace TowerDefense.Sim.Core;

public enum BattleOutcome
{
    Ongoing,
    Victory,
    Defeat,
}

public sealed record DefenderSnapshot(
    int Id,
    string BlueprintId,
    BuildKind Kind,
    int X,
    int Y,
    int Hp,
    int MaxHp,
    int Armor,
    int FireMultiplierBp,
    int DamagePerHit,
    int AttackIntervalTicks,
    int ArmorPenBp,
    int RangeMilliCells,
    int MinRangeMilliCells,
    bool Alive,
    int NextAttackTick,
    int LastAttackTick,
    int? TargetEnemyId,
    bool HasGarrisonBonus,
    bool BlocksMovement);

public sealed record EnemySnapshot(
    int Id,
    string EnemyId,
    int WaveIndex,
    int X,
    int Y,
    double VisualX,
    double VisualY,
    int Hp,
    int MaxHp,
    bool IsMoving,
    int NextAttackTick,
    int LastAttackTick,
    int? TargetDefenderId,
    bool AttackingBase,
    bool Alive,
    int SlamChargeTicks = 0);

public sealed record BattleSnapshot(
    int Tick,
    BattleOutcome Outcome,
    int BaseHp,
    int BaseMaxHp,
    int DeploymentBudget,
    int DeploymentSpent,
    int WavesStarted,
    int TotalWaves,
    int AliveEnemies,
    int EnemiesKilled,
    int WallsDestroyed,
    int DefendersLost,
    int DamageBySpears,
    int DamageByArchers,
    IReadOnlyList<DefenderSnapshot> Defenders,
    IReadOnlyList<EnemySnapshot> Enemies,
    ulong StateHash);

/// <summary>
/// Minimal synchronous simulation for the 1-1 prototype:
/// center-city grid, four-neighbor movement, BFS detour / wall-attack fallback,
/// walls, spears, archers, raiders and a five-wave wave manager.
/// </summary>
public sealed class BattleSimulation
{
    private sealed class Defender
    {
        public int Id;
        public BuildDef Def = null!;
        public GridPos Cell;
        public int Hp;
        public int NextAttackTick;
        public int LastAttackTick = -9999;
        public int? TargetEnemyId;
        public bool Alive => Hp > 0;
        public bool IsStructure => Def.Kind is BuildKind.Wall or BuildKind.Archer;
    }

    private sealed class Enemy
    {
        public int Id;
        public EnemyDef Def = null!;
        public int WaveIndex;
        public int Hp;
        public bool Alive = true;
        public GridPos Cell;
        public int NextAttackTick;
        public int LastAttackTick = -9999;
        public bool IsMoving;
        public GridPos MoveTarget;
        public int MoveProgress;
        public GridPos[]? Path;
        public int PathIndex;
        public bool PreferHorizontal;
        public bool AttackingBase;
        public int? TargetDefenderId;
        public int NextSlamTick = -1;
        public int SeenTopologyVersion;
        public int StepPerTick;
    }

    private readonly BalanceConfig _config;
    private readonly StageDef _stage;
    private readonly GameMap _map;
    private readonly BuildDef[] _builds = Array.Empty<BuildDef>();
    private readonly EnemyDef[] _enemyDefs = Array.Empty<EnemyDef>();
    private readonly int _detourRatioBp;
    private readonly int _tickRate;
    private readonly Defender[] _defenders;
    private readonly Defender?[,] _occupancy;
    private readonly List<Enemy> _enemies = new();
    private readonly int[] _spawnedPerWave;
    private readonly int[] _waveStartTick;
    private readonly int[] _waveNextSpawnTick;

    private int _tick;
    private BattleOutcome _outcome = BattleOutcome.Ongoing;
    private int _baseHp;
    private int _topologyVersion;
    private int _wavesStarted;
    private int _nextEnemyId;
    private int _deploymentSpent;
    private int _enemiesKilled;
    private int _wallsDestroyed;
    private int _defendersLost;
    private int _damageBySpears;
    private int _damageByArchers;

    public BattleSimulation(BalanceConfig config, StageDef stage, IEnumerable<Placement>? placements = null)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _stage = stage ?? throw new ArgumentNullException(nameof(stage));
        if (config.Builds.Count == 0 || config.EnemiesById.Count == 0)
            config.PrepareAndValidate();
        stage.Validate(config);

        _tickRate = config.TickRateHz;
        _detourRatioBp = config.Routing.DetourRatioBp;
        _map = new GameMap(config);
        _builds = config.BuildList.ToArray();
        _enemyDefs = config.Enemies.ToArray();
        _spawnedPerWave = new int[stage.Waves.Count];
        _waveStartTick = new int[stage.Waves.Count];
        _waveNextSpawnTick = new int[stage.Waves.Count];

        _occupancy = new Defender?[_map.Width, _map.Height];
        var input = placements?.ToList() ?? new List<Placement>();
        // Canonical ordering: the same layout produces the same entity IDs and hash
        // regardless of the order in which the player placed the units.
        var canonical = input
            .OrderBy(p => p.Y)
            .ThenBy(p => p.X)
            .ToList();

        var defenders = new List<Defender>();
        var seenCells = new HashSet<GridPos>();
        var spent = 0;
        foreach (var placement in canonical)
        {
            var build = GetBuildDef(placement.BlueprintId);
            var cell = new GridPos(placement.X, placement.Y);
            if (!_map.IsBuildable(cell))
                throw new InvalidOperationException($"Cell ({cell.X},{cell.Y}) is not buildable.");
            if (!seenCells.Add(cell))
                throw new InvalidOperationException($"Cell ({cell.X},{cell.Y}) already contains a defender.");
            spent += build.DeploymentCost;
            if (spent > stage.DeploymentBudget)
                throw new InvalidOperationException(
                    $"Deployment budget exceeded: {spent} > {stage.DeploymentBudget}.");

            var defender = new Defender
            {
                Id = defenders.Count + 1,
                Def = build,
                Cell = cell,
                Hp = build.MaxHp,
            };
            defenders.Add(defender);
            _occupancy[cell.X, cell.Y] = defender;
        }

        _defenders = defenders.ToArray();
        _deploymentSpent = spent;
        _baseHp = config.Core.MaxHp;
    }

    public BalanceConfig Config => _config;
    public StageDef Stage => _stage;
    public GameMap Map => _map;
    public int CurrentTick => _tick;
    public BattleOutcome Outcome => _outcome;
    public int BaseHp => _baseHp;
    public int DeploymentSpent => _deploymentSpent;
    public int DeploymentBudget => _stage.DeploymentBudget;

    public void Step()
    {
        if (_outcome != BattleOutcome.Ongoing)
            return;

        UpdateWaves();
        UpdateDefenders();
        UpdateEnemies();
        CheckOutcome();
        _tick++;
    }

    public void RunToCompletion(int safetyTickLimit = 1_000_000)
    {
        var limit = Math.Min(safetyTickLimit, _stage.MaxDurationTicks + 10_000);
        while (_outcome == BattleOutcome.Ongoing && _tick < limit)
            Step();
    }

    public BattleSnapshot GetSnapshot()
    {
        var defenders = _defenders
            .Where(d => d.Alive)
            .Select(d => new DefenderSnapshot(
                d.Id,
                d.Def.Id,
                d.Def.Kind,
                d.Cell.X,
                d.Cell.Y,
                d.Hp,
                d.Def.MaxHp,
                d.Def.Armor,
                d.Def.FireMultiplierBp,
                d.Def.DamagePerHit,
                d.Def.AttackIntervalTicks,
                d.Def.ArmorPenBp,
                d.Def.RangeMilliCells,
                d.Def.MinRangeMilliCells,
                d.Alive,
                d.NextAttackTick,
                d.LastAttackTick,
                d.TargetEnemyId,
                d.Def.Kind == BuildKind.Spear && HasAdjacentIntactWall(d),
                d.Def.BlocksMovement))
            .ToArray();

        var enemies = _enemies
            .Where(e => e.Alive)
            .Select(e =>
            {
                var visualX = e.Cell.X + (e.IsMoving ? (e.MoveTarget.X - e.Cell.X) * (e.MoveProgress / 1000.0) : 0);
                var visualY = e.Cell.Y + (e.IsMoving ? (e.MoveTarget.Y - e.Cell.Y) * (e.MoveProgress / 1000.0) : 0);
                return new EnemySnapshot(
                    e.Id,
                    e.Def.Id,
                    e.WaveIndex,
                    e.Cell.X,
                    e.Cell.Y,
                    visualX,
                    visualY,
                    e.Hp,
                    e.Def.MaxHp,
                    e.IsMoving,
                    e.NextAttackTick,
                    e.LastAttackTick,
                    e.TargetDefenderId,
                    e.AttackingBase,
                    e.Alive,
                    GetSlamChargeTicks(e));
            })
            .ToArray();

        return new BattleSnapshot(
            _tick,
            _outcome,
            Math.Max(0, _baseHp),
            _config.Core.MaxHp,
            _stage.DeploymentBudget,
            _deploymentSpent,
            _wavesStarted,
            _stage.Waves.Count,
            _enemies.Count(e => e.Alive),
            _enemiesKilled,
            _wallsDestroyed,
            _defendersLost,
            _damageBySpears,
            _damageByArchers,
            defenders,
            enemies,
            ComputeStateHash());
    }

    public IReadOnlyList<Placement> RecommendedDefense => _stage.RecommendedDefense;

    // ------------------------------------------------------------------
    // Wave manager
    // ------------------------------------------------------------------
    private void UpdateWaves()
    {
        var waves = _stage.Waves;
        if (waves.Count == 0)
            return;

        if (_wavesStarted == 0)
        {
            if (_tick >= _stage.FirstWaveDelayTicks)
                StartWave(0);
        }
        else if (_wavesStarted < waves.Count)
        {
            var previousIndex = _wavesStarted - 1;
            var previous = waves[previousIndex];
            if (_spawnedPerWave[previousIndex] >= previous.Count)
            {
                var aliveInPreviousWave = _enemies.Count(e => e.Alive && e.WaveIndex == previousIndex);
                var ratioReached = (long)aliveInPreviousWave * SimConstants.BasisPoints
                    <= (long)previous.Count * _stage.WaveTrigger.NextWaveAliveRatioBp;
                var delayReached = _tick - _waveStartTick[previousIndex] >= _stage.WaveTrigger.NextWaveMaxDelayTicks;
                if (ratioReached || delayReached)
                    StartWave(_wavesStarted);
            }
        }

        for (var i = 0; i < _wavesStarted; i++)
        {
            var wave = waves[i];
            if (_spawnedPerWave[i] >= wave.Count || _tick < _waveNextSpawnTick[i])
                continue;
            var enemyDef = GetEnemyDef(wave.EnemyId);
            var entryPoint = _map.GetEntryPoint(_stage.GetEffectiveEntryPoint(i));
            var enemy = new Enemy
            {
                Id = ++_nextEnemyId,
                Def = enemyDef,
                WaveIndex = i,
                Hp = enemyDef.MaxHp,
                Cell = entryPoint,
                MoveTarget = entryPoint,
                PreferHorizontal = entryPoint.X is 0 || entryPoint.X == _map.Width - 1,
                SeenTopologyVersion = _topologyVersion,
                StepPerTick = Math.Max(1, enemyDef.MoveSpeedMilliCellsPerSec / _tickRate),
            };
            _enemies.Add(enemy);
            _spawnedPerWave[i]++;
            _waveNextSpawnTick[i] = _tick + wave.SpawnIntervalTicks;
        }
    }

    private void StartWave(int index)
    {
        _wavesStarted = index + 1;
        _waveStartTick[index] = _tick;
        _waveNextSpawnTick[index] = _tick;
        _spawnedPerWave[index] = 0;
    }

    // ------------------------------------------------------------------
    // Defenders
    // ------------------------------------------------------------------
    private void UpdateDefenders()
    {
        foreach (var defender in _defenders)
        {
            if (!defender.Alive || !defender.Def.CanAttack)
                continue;
            if (_tick < defender.NextAttackTick)
                continue;

            var target = FindDefenderTarget(defender);
            defender.TargetEnemyId = target?.Id;
            if (target is null)
                continue;

            var targets = defender.Def.PierceCount > 1
                ? FindPiercingTargets(defender, target)
                : new List<Enemy> { target };
            for (var i = 0; i < targets.Count; i++)
            {
                var hit = targets[i];
                var falloff = defender.Def.PierceFalloffBp.Length > i
                    ? defender.Def.PierceFalloffBp[i]
                    : SimConstants.BasisPoints;
                // Strong/bed crossbows get their bonus only against actual
                // siege engines.  Engineers keep the "siege" role tag but are
                // deliberately not marked "siege_engine".
                var siegeMultiplier = defender.Def.Kind == BuildKind.Archer && IsSiegeEngine(hit)
                    ? defender.Def.SiegeDamageMultiplierBp
                    : SimConstants.BasisPoints;
                var combinedMultiplier = (int)((long)falloff * siegeMultiplier / SimConstants.BasisPoints);
                var damage = CombatMath.PhysicalDamage(
                    defender.Def.DamagePerHit,
                    hit.Def.Armor,
                    defender.Def.ArmorPenBp,
                    combinedMultiplier);
                ApplyDamageToEnemy(hit, damage, defender.Def.Kind);
            }
            defender.LastAttackTick = _tick;
            defender.NextAttackTick = _tick + defender.Def.AttackIntervalTicks;
        }
    }

    private static bool IsSiegeEngine(Enemy enemy) =>
        enemy.Def.Tags.Contains("siege_engine");

    /// <summary>
    /// Returns the primary target followed by up to PierceCount-1 additional
    /// living enemies on the 0.6-cell-wide forward ray.  Targets are ordered by
    /// distance from the defender, then entity id, matching the damage falloff
    /// order of the bed crossbow.
    /// </summary>
    private List<Enemy> FindPiercingTargets(Defender defender, Enemy primary)
    {
        var result = new List<Enemy> { primary };
        var extra = new List<Enemy>();
        foreach (var enemy in _enemies)
        {
            if (!enemy.Alive || enemy.Id == primary.Id)
                continue;
            if (!IsInDefenderRange(defender, enemy))
                continue;
            if (!IsOnPiercingLine(defender.Cell, primary.Cell, enemy.Cell))
                continue;
            extra.Add(enemy);
        }
        extra.Sort((a, b) =>
        {
            var distance = DistanceSquaredMilli(defender.Cell, a.Cell)
                .CompareTo(DistanceSquaredMilli(defender.Cell, b.Cell));
            return distance != 0 ? distance : a.Id.CompareTo(b.Id);
        });
        var allowed = Math.Clamp(defender.Def.PierceCount, 1, Math.Max(1, defender.Def.PierceFalloffBp.Length));
        result.AddRange(extra.Take(allowed - 1));
        return result;
    }

    private static bool IsOnPiercingLine(GridPos origin, GridPos primary, GridPos candidate)
    {
        long dx = primary.X - origin.X;
        long dy = primary.Y - origin.Y;
        long cx = candidate.X - origin.X;
        long cy = candidate.Y - origin.Y;
        if (dx == 0 && dy == 0)
            return false;
        // Only enemies in front of the defender can be on the piercing ray.
        if (dx * cx + dy * cy <= 0)
            return false;
        var cross = dx * cy - dy * cx;
        var halfWidth = (long)SimConstants.LinePierceHalfWidthMilliCells;
        // Perpendicular distance in cells = |cross| / sqrt(dx^2 + dy^2).
        // Compare its square to the squared 0.3-cell half-width without floats.
        return cross * cross * 1_000_000L
            <= halfWidth * halfWidth * (dx * dx + dy * dy);
    }

    private Enemy? FindDefenderTarget(Defender defender)
    {
        if (!defender.Def.CanAttack)
            return null;

        if (defender.TargetEnemyId is int currentId)
        {
            var current = _enemies.FirstOrDefault(e => e.Id == currentId && e.Alive);
            if (current is not null && IsInDefenderRange(defender, current))
                return current;
        }

        Enemy? best = null;
        long bestDistanceSquared = long.MaxValue;
        foreach (var enemy in _enemies)
        {
            if (!enemy.Alive || !IsInDefenderRange(defender, enemy))
                continue;
            var distanceSquared = DistanceSquaredMilli(defender.Cell, enemy.Cell);
            if (distanceSquared < bestDistanceSquared)
            {
                best = enemy;
                bestDistanceSquared = distanceSquared;
            }
        }
        return best;
    }

    private bool IsInDefenderRange(Defender defender, Enemy enemy)
    {
        var distanceSquared = DistanceSquaredMilli(defender.Cell, enemy.Cell);
        var range = defender.Def.RangeMilliCells;
        var minRange = defender.Def.MinRangeMilliCells;
        return distanceSquared <= (long)range * range
            && distanceSquared >= (long)minRange * minRange;
    }

    private static long DistanceSquaredMilli(GridPos a, GridPos b)
    {
        long dx = (long)(a.X - b.X) * SimConstants.MilliCellsPerCell;
        long dy = (long)(a.Y - b.Y) * SimConstants.MilliCellsPerCell;
        return dx * dx + dy * dy;
    }

    private void ApplyDamageToEnemy(Enemy enemy, int damage, BuildKind sourceKind)
    {
        if (!enemy.Alive || damage <= 0)
            return;
        var applied = Math.Min(damage, enemy.Hp);
        enemy.Hp -= applied;
        if (sourceKind == BuildKind.Spear)
            _damageBySpears += applied;
        else if (sourceKind == BuildKind.Archer)
            _damageByArchers += applied;
        if (enemy.Hp <= 0)
        {
            enemy.Hp = 0;
            enemy.Alive = false;
            _enemiesKilled++;
        }
    }

    // ------------------------------------------------------------------
    // Enemies
    // ------------------------------------------------------------------
    private void UpdateEnemies()
    {
        for (var i = 0; i < _enemies.Count; i++)
        {
            var enemy = _enemies[i];
            if (!enemy.Alive)
                continue;
            UpdateSlamState(enemy);
            UpdateEnemy(enemy);
        }
    }

    private void UpdateEnemy(Enemy enemy)
    {
        if (enemy.IsMoving)
        {
            enemy.MoveProgress += GetMovementStep(enemy);
            if (enemy.MoveProgress >= SimConstants.MilliCellsPerCell)
            {
                enemy.Cell = enemy.MoveTarget;
                enemy.IsMoving = false;
                enemy.MoveProgress = 0;
                if (enemy.SeenTopologyVersion != _topologyVersion)
                    ClearEnemyOrders(enemy);
            }
            return;
        }

        if (enemy.SeenTopologyVersion != _topologyVersion)
            ClearEnemyOrders(enemy);

        // Priority 1: a living, reachable defender that was already acquired.
        if (enemy.TargetDefenderId is int defenderId)
        {
            var defender = GetLivingDefender(defenderId);
            if (defender is not null && CanBePrimaryTarget(enemy, defender))
            {
                if (IsEnemyInAttackRange(enemy, defender))
                {
                    enemy.Path = null;
                    enemy.PathIndex = 0;
                    enemy.AttackingBase = false;
                    TryAttackDefender(enemy, defender);
                    return;
                }

                if (enemy.Path is not null && enemy.PathIndex < enemy.Path.Length)
                {
                    var next = enemy.Path[enemy.PathIndex];
                    if (!IsCellBlockedForPath(next))
                    {
                        enemy.PathIndex++;
                        enemy.AttackingBase = false;
                        StartMove(enemy, next);
                        return;
                    }
                    enemy.Path = null;
                    enemy.PathIndex = 0;
                }

                var rechase = FindPathToAttackPosition(
                    enemy.Cell,
                    defender.Cell,
                    enemy.Def.RangeMilliCells,
                    enemy.Def.MinRangeMilliCells);
                if (rechase is { Count: > 0 })
                {
                    enemy.Path = rechase.ToArray();
                    enemy.PathIndex = 0;
                    var next = enemy.Path[enemy.PathIndex++];
                    enemy.AttackingBase = false;
                    StartMove(enemy, next);
                    return;
                }
                if (rechase is { Count: 0 } && IsEnemyInAttackRange(enemy, defender))
                {
                    TryAttackDefender(enemy, defender);
                    return;
                }
            }
            enemy.TargetDefenderId = null;
            enemy.Path = null;
            enemy.PathIndex = 0;
        }

        // Priority 2: a living primary target within aggro range that can
        // actually be reached. For ordinary raiders this is the original
        // reachable-spearman/archer check; for fire and siege units the
        // configured primaryTargets (walls/emplacements) are used instead.
        if (TryFindDefenderChase(enemy, out var targetDefender, out var chasePath))
        {
            enemy.TargetDefenderId = targetDefender.Id;
            enemy.AttackingBase = false;
            enemy.PathIndex = 0;
            if (chasePath.Length == 0)
            {
                enemy.Path = null;
                TryAttackDefender(enemy, targetDefender);
                return;
            }
            enemy.Path = chasePath;
            var firstStep = enemy.Path[enemy.PathIndex++];
            StartMove(enemy, firstStep);
            return;
        }

        // No reachable defender in range. Base adjacency wins over taking a gap.
        if (_map.IsBaseAdjacent(enemy.Cell))
        {
            enemy.AttackingBase = true;
            enemy.TargetDefenderId = null;
            enemy.Path = null;
            enemy.PathIndex = 0;
            TryAttackBase(enemy);
            return;
        }

        // Priority 3: follow an already chosen gap/base path.
        if (enemy.Path is not null)
        {
            if (enemy.PathIndex < enemy.Path.Length)
            {
                var next = enemy.Path[enemy.PathIndex];
                if (!IsCellBlockedForPath(next))
                {
                    enemy.PathIndex++;
                    enemy.AttackingBase = false;
                    StartMove(enemy, next);
                    return;
                }
            }
            enemy.Path = null;
            enemy.PathIndex = 0;
        }

        // Priority 4: choose a passable gap / breach path that is not too long.
        var openPath = GridPathfinder.FindOpenPath(
            _map,
            enemy.Cell,
            IsCellBlockedForPath,
            _detourRatioBp);
        if (openPath.Found && openPath.WithinTolerance && openPath.Steps.Count > 0)
        {
            enemy.Path = openPath.Steps.ToArray();
            enemy.PathIndex = 0;
            enemy.TargetDefenderId = null;
            enemy.AttackingBase = false;
            var next = enemy.Path[enemy.PathIndex++];
            StartMove(enemy, next);
            return;
        }

        // Priority 5: no worthwhile gap exists. Walk straight toward the base and
        // attack the blocking wall (or a defender if it is the blocker).
        enemy.Path = null;
        enemy.PathIndex = 0;
        enemy.TargetDefenderId = null;
        enemy.AttackingBase = false;
        var goal = GridPathfinder.NearestBaseAdjacentCell(_map, enemy.Cell);
        var nextCell = ChooseFallbackStep(enemy, goal, out var blocker);
        if (blocker is not null)
        {
            if (blocker.Def.Kind != BuildKind.Wall)
                enemy.TargetDefenderId = blocker.Id;
            TryAttackDefender(enemy, blocker);
            return;
        }
        if (nextCell is GridPos step)
        {
            enemy.AttackingBase = false;
            StartMove(enemy, step);
        }
    }

    private bool CanBePrimaryTarget(Enemy enemy, Defender defender)
    {
        if (enemy.Def.PrimaryTargets.Length == 0)
            return defender.Def.Kind is BuildKind.Spear or BuildKind.Archer;

        return defender.Def.Kind switch
        {
            BuildKind.Wall => enemy.Def.PrimaryTargets.Contains("wall"),
            BuildKind.Archer => enemy.Def.PrimaryTargets.Contains("emplacement"),
            _ => false,
        };
    }

    /// <summary>
    /// Finds the best reachable target for this enemy.  Enemies without
    /// primaryTargets keep the original "reachable spearman/archer" behaviour.
    /// Fire and siege units can instead prefer walls and emplacements as
    /// configured and never chase spearmen as primary targets.
    /// </summary>
    private bool TryFindDefenderChase(Enemy enemy, out Defender target, out GridPos[] path)
    {
        target = null!;
        path = Array.Empty<GridPos>();
        Defender? best = null;
        GridPos[]? bestPath = null;
        var bestPathLength = int.MaxValue;
        var bestDistanceSquared = long.MaxValue;
        var aggroSquared = (long)enemy.Def.AggroRangeMilliCells * enemy.Def.AggroRangeMilliCells;

        foreach (var defender in _defenders)
        {
            if (!defender.Alive || !CanBePrimaryTarget(enemy, defender))
                continue;
            var distanceSquared = DistanceSquaredMilli(enemy.Cell, defender.Cell);
            if (distanceSquared > aggroSquared)
                continue;

            GridPos[] candidatePath;
            if (IsEnemyInAttackRange(enemy, defender))
            {
                candidatePath = Array.Empty<GridPos>();
            }
            else
            {
                var found = FindPathToAttackPosition(
                    enemy.Cell,
                    defender.Cell,
                    enemy.Def.RangeMilliCells,
                    enemy.Def.MinRangeMilliCells);
                if (found is null)
                    continue;
                // Chasing a defender behind walls still obeys the "don't take a
                // far detour" rule. Without this, an enemy next to a wall could
                // walk around a long wall line just to reach a spear behind it.
                var directDistance = enemy.Cell.ManhattanDistanceTo(defender.Cell);
                if ((long)found.Count * SimConstants.BasisPoints
                    > (long)directDistance * _detourRatioBp)
                    continue;
                candidatePath = found.ToArray();
            }

            var candidateLength = candidatePath.Length;
            var better = candidateLength < bestPathLength
                || (candidateLength == bestPathLength && distanceSquared < bestDistanceSquared)
                || (candidateLength == bestPathLength && distanceSquared == bestDistanceSquared
                    && (best is null || defender.Id < best.Id));
            if (!better)
                continue;

            best = defender;
            bestPath = candidatePath;
            bestPathLength = candidateLength;
            bestDistanceSquared = distanceSquared;
        }

        if (best is null)
            return false;
        target = best;
        path = bestPath ?? Array.Empty<GridPos>();
        return true;
    }

    private bool IsEnemyInAttackRange(Enemy enemy, Defender defender)
    {
        var distanceSquared = DistanceSquaredMilli(enemy.Cell, defender.Cell);
        return distanceSquared <= (long)enemy.Def.RangeMilliCells * enemy.Def.RangeMilliCells
            && distanceSquared >= (long)enemy.Def.MinRangeMilliCells * enemy.Def.MinRangeMilliCells;
    }

    private IReadOnlyList<GridPos>? FindPathToAttackPosition(
        GridPos start,
        GridPos targetCell,
        int rangeMilliCells,
        int minRangeMilliCells)
    {
        var rangeSquared = (long)rangeMilliCells * rangeMilliCells;
        var minRangeSquared = (long)minRangeMilliCells * minRangeMilliCells;
        return GridPathfinder.FindPath(
            _map,
            start,
            IsCellBlockedForPath,
            cell =>
            {
                var distanceSquared = DistanceSquaredMilli(cell, targetCell);
                return distanceSquared <= rangeSquared && distanceSquared >= minRangeSquared;
            });
    }

    private GridPos? ChooseFallbackStep(Enemy enemy, GridPos goal, out Defender? blocker)
    {
        blocker = null;
        var dx = Math.Sign(goal.X - enemy.Cell.X);
        var dy = Math.Sign(goal.Y - enemy.Cell.Y);
        var candidates = new List<(int Dx, int Dy)>(2);
        if (enemy.PreferHorizontal)
        {
            if (dx != 0) candidates.Add((dx, 0));
            if (dy != 0) candidates.Add((0, dy));
        }
        else
        {
            if (dy != 0) candidates.Add((0, dy));
            if (dx != 0) candidates.Add((dx, 0));
        }

        foreach (var (stepX, stepY) in candidates)
        {
            var next = new GridPos(enemy.Cell.X + stepX, enemy.Cell.Y + stepY);
            if (!_map.Contains(next) || _map.IsBaseCell(next))
                continue;
            var occupant = _occupancy[next.X, next.Y];
            if (occupant is not null)
            {
                blocker = occupant;
                return null;
            }
            return next;
        }
        return null;
    }

    private void StartMove(Enemy enemy, GridPos target)
    {
        enemy.IsMoving = true;
        enemy.MoveTarget = target;
        enemy.MoveProgress = 0;
    }

    private void ClearEnemyOrders(Enemy enemy)
    {
        enemy.Path = null;
        enemy.PathIndex = 0;
        enemy.TargetDefenderId = null;
        enemy.AttackingBase = false;
        enemy.SeenTopologyVersion = _topologyVersion;
    }

    private bool IsCellBlockedForPath(GridPos cell)
    {
        if (!_map.Contains(cell) || _map.IsBaseCell(cell))
            return true;
        return _occupancy[cell.X, cell.Y] is not null;
    }

    private Defender? GetLivingDefender(int id)
    {
        if (id < 1 || id > _defenders.Length)
            return null;
        var defender = _defenders[id - 1];
        return defender.Alive ? defender : null;
    }

    private bool HasAdjacentIntactWall(Defender defender)
    {
        if (defender.Def.Kind != BuildKind.Spear)
            return false;
        foreach (var (dx, dy) in GameMap.Neighbors)
        {
            var neighbor = new GridPos(defender.Cell.X + dx, defender.Cell.Y + dy);
            if (!_map.Contains(neighbor))
                continue;
            var occupant = _occupancy[neighbor.X, neighbor.Y];
            if (occupant is { Alive: true } && occupant.Def.Kind == BuildKind.Wall)
                return true;
        }
        return false;
    }

    private void TryAttackDefender(Enemy enemy, Defender defender)
    {
        if (_tick < enemy.NextAttackTick)
            return;

        var baseDamage = GetAuraAdjustedDamage(enemy);
        var armor = defender.Def.Armor;
        if (defender.Def.Kind == BuildKind.Spear && HasAdjacentIntactWall(defender))
            armor += defender.Def.GarrisonArmorBonus;

        var structureMultiplier = defender.IsStructure ? enemy.Def.StructureDamageMultiplierBp : SimConstants.BasisPoints;
        int damage;
        if (enemy.Def.DamageType == "fire")
        {
            var raw = (int)((long)baseDamage * structureMultiplier / SimConstants.BasisPoints);
            var fireMultiplier = defender.Def.Kind == BuildKind.Wall ? defender.Def.FireMultiplierBp : SimConstants.BasisPoints;
            damage = CombatMath.FireDamage(raw, fireMultiplier);
        }
        else
        {
            damage = CombatMath.PhysicalDamage(
                baseDamage,
                armor,
                enemy.Def.ArmorPenBp,
                structureMultiplier);
        }

        DamageDefender(defender, damage);
        enemy.LastAttackTick = _tick;
        enemy.NextAttackTick = _tick + enemy.Def.AttackIntervalTicks;
        ApplySplashDamage(enemy, defender, baseDamage);
    }

    private void DamageDefender(Defender defender, int damage)
    {
        if (!defender.Alive || damage <= 0)
            return;
        defender.Hp -= damage;
        if (defender.Hp > 0)
            return;

        defender.Hp = 0;
        _occupancy[defender.Cell.X, defender.Cell.Y] = null;
        _topologyVersion++;
        defender.TargetEnemyId = null;
        _defendersLost++;
        if (defender.Def.Kind == BuildKind.Wall)
            _wallsDestroyed++;
    }

    private int GetAuraAdjustedDamage(Enemy enemy)
    {
        var bonus = GetAuraBonusBp(enemy, speed: false);
        if (bonus <= 0)
            return enemy.Def.DamagePerHit;
        return (int)((long)enemy.Def.DamagePerHit * (SimConstants.BasisPoints + bonus) / SimConstants.BasisPoints);
    }

    private int GetAuraBonusBp(Enemy enemy, bool speed)
    {
        var additive = 0;
        var strongestNonStacking = 0;
        foreach (var provider in _enemies)
        {
            if (!provider.Alive || provider.Id == enemy.Id || provider.Def.Aura is not { } aura)
                continue;
            var radiusSquared = (long)aura.RadiusMilliCells * aura.RadiusMilliCells;
            if (DistanceSquaredMilli(provider.Cell, enemy.Cell) > radiusSquared)
                continue;
            var bonus = speed ? aura.SpeedBonusBp : aura.DamageBonusBp;
            if (aura.Stacks)
                additive += bonus;
            else
                strongestNonStacking = Math.Max(strongestNonStacking, bonus);
        }
        return additive + strongestNonStacking;
    }

    private int GetMovementStep(Enemy enemy)
    {
        var bonus = GetAuraBonusBp(enemy, speed: true);
        if (bonus <= 0)
            return enemy.StepPerTick;
        var boosted = (int)((long)enemy.Def.MoveSpeedMilliCellsPerSec
            * (SimConstants.BasisPoints + bonus)
            / ((long)_tickRate * SimConstants.BasisPoints));
        return Math.Max(1, boosted);
    }

    private void ApplySplashDamage(Enemy enemy, Defender primary, int baseDamage)
    {
        if (enemy.Def.SplashRadiusMilliCells <= 0
            || enemy.Def.SplashRatioBp <= 0
            || enemy.Def.SplashTargets.Length == 0)
            return;

        var radiusSquared = (long)enemy.Def.SplashRadiusMilliCells * enemy.Def.SplashRadiusMilliCells;
        foreach (var defender in _defenders)
        {
            if (!defender.Alive || defender.Id == primary.Id)
                continue;
            if (!MatchesSplashTarget(defender.Def.Kind, enemy.Def.SplashTargets))
                continue;
            if (DistanceSquaredMilli(primary.Cell, defender.Cell) > radiusSquared)
                continue;

            var armor = defender.Def.Armor;
            if (defender.Def.Kind == BuildKind.Spear && HasAdjacentIntactWall(defender))
                armor += defender.Def.GarrisonArmorBonus;
            var structureMultiplier = defender.IsStructure
                ? enemy.Def.StructureDamageMultiplierBp
                : SimConstants.BasisPoints;
            var combinedMultiplier = (int)((long)structureMultiplier * enemy.Def.SplashRatioBp / SimConstants.BasisPoints);
            int damage;
            if (enemy.Def.DamageType == "fire")
            {
                var raw = (int)((long)baseDamage * combinedMultiplier / SimConstants.BasisPoints);
                var fireMultiplier = defender.Def.Kind == BuildKind.Wall
                    ? defender.Def.FireMultiplierBp
                    : SimConstants.BasisPoints;
                damage = CombatMath.FireDamage(raw, fireMultiplier);
            }
            else
            {
                damage = CombatMath.PhysicalDamage(
                    baseDamage, armor, enemy.Def.ArmorPenBp, combinedMultiplier);
            }
            DamageDefender(defender, damage);
        }
    }

    private static bool MatchesSplashTarget(BuildKind kind, string[] targets) => kind switch
    {
        BuildKind.Wall => targets.Contains("wall"),
        BuildKind.Archer => targets.Contains("emplacement"),
        _ => false,
    };

    private void UpdateSlamState(Enemy enemy)
    {
        if (enemy.Def.Slam is not { } slam)
            return;
        Defender? target = enemy.TargetDefenderId is int defenderId
            ? GetLivingDefender(defenderId)
            : null;
        var engagedWithWall = target is not null
            && target.Def.Kind == BuildKind.Wall
            && IsEnemyInAttackRange(enemy, target);
        if (!engagedWithWall)
        {
            enemy.NextSlamTick = -1;
            return;
        }
        if (enemy.NextSlamTick < 0)
        {
            enemy.NextSlamTick = _tick + slam.IntervalTicks;
            return;
        }
        if (_tick < enemy.NextSlamTick)
            return;

        var baseDamage = GetAuraAdjustedDamage(enemy);
        var slamDamage = CombatMath.PhysicalDamage(
            baseDamage,
            target!.Def.Armor,
            enemy.Def.ArmorPenBp,
            slam.WallDamageMultiplierBp);
        var spearVictims = new List<Defender>();
        foreach (var defender in _defenders)
        {
            if (!defender.Alive || defender.Def.Kind != BuildKind.Spear)
                continue;
            if (Math.Abs(defender.Cell.X - target.Cell.X) + Math.Abs(defender.Cell.Y - target.Cell.Y) != 1)
                continue;
            spearVictims.Add(defender);
        }

        DamageDefender(target, slamDamage);
        var splashMultiplier = (int)((long)slam.WallDamageMultiplierBp
            * slam.SpearBehindWallSplashBp / SimConstants.BasisPoints);
        foreach (var spear in spearVictims)
        {
            if (!spear.Alive)
                continue;
            var armor = spear.Def.Armor
                + (HasAdjacentIntactWall(spear) ? spear.Def.GarrisonArmorBonus : 0);
            var splashDamage = CombatMath.PhysicalDamage(
                baseDamage,
                armor,
                enemy.Def.ArmorPenBp,
                splashMultiplier);
            DamageDefender(spear, splashDamage);
        }
        enemy.NextSlamTick = _tick + slam.IntervalTicks;
    }

    private int GetSlamChargeTicks(Enemy enemy)
    {
        if (enemy.Def.Slam is not { } slam || enemy.NextSlamTick < 0)
            return 0;
        var remaining = enemy.NextSlamTick - _tick;
        return remaining > 0 && remaining <= slam.TelegraphTicks ? remaining : 0;
    }

    private void TryAttackBase(Enemy enemy)
    {
        if (_tick < enemy.NextAttackTick)
            return;

        var baseDamage = GetAuraAdjustedDamage(enemy);
        int damage;
        if (enemy.Def.DamageType == "fire")
        {
            var raw = (int)((long)baseDamage * enemy.Def.StructureDamageMultiplierBp / SimConstants.BasisPoints);
            damage = CombatMath.FireDamage(raw, _config.Core.FireMultiplierBp);
        }
        else
        {
            damage = CombatMath.PhysicalDamage(
                baseDamage,
                _config.Core.Armor,
                enemy.Def.ArmorPenBp,
                enemy.Def.StructureDamageMultiplierBp);
        }

        _baseHp = Math.Max(0, _baseHp - damage);
        enemy.LastAttackTick = _tick;
        enemy.NextAttackTick = _tick + enemy.Def.AttackIntervalTicks;
    }

    // ------------------------------------------------------------------
    // Outcome and state hash
    // ------------------------------------------------------------------
    private void CheckOutcome()
    {
        if (_baseHp <= 0)
        {
            _outcome = BattleOutcome.Defeat;
            return;
        }

        if (_wavesStarted == _stage.Waves.Count)
        {
            var allSpawned = true;
            for (var i = 0; i < _stage.Waves.Count; i++)
            {
                if (_spawnedPerWave[i] < _stage.Waves[i].Count)
                {
                    allSpawned = false;
                    break;
                }
            }
            if (allSpawned && _enemies.All(e => !e.Alive))
            {
                _outcome = BattleOutcome.Victory;
                return;
            }
        }

        if (_tick >= _stage.MaxDurationTicks)
            _outcome = BattleOutcome.Defeat;
    }

    private ulong ComputeStateHash()
    {
        var hash = new Fnv1a64();
        hash.Add(_tick);
        hash.Add((int)_outcome);
        hash.Add(_baseHp);
        hash.Add(_topologyVersion);
        hash.Add(_wavesStarted);
        hash.Add(_nextEnemyId);
        hash.Add(_deploymentSpent);
        hash.Add(_enemiesKilled);
        hash.Add(_wallsDestroyed);
        hash.Add(_defendersLost);
        hash.Add(_damageBySpears);
        hash.Add(_damageByArchers);
        for (var i = 0; i < _spawnedPerWave.Length; i++)
        {
            hash.Add(_spawnedPerWave[i]);
            hash.Add(_waveStartTick[i]);
            hash.Add(_waveNextSpawnTick[i]);
        }

        foreach (var defender in _defenders)
        {
            hash.Add(defender.Id);
            hash.Add(defender.Cell.X);
            hash.Add(defender.Cell.Y);
            hash.Add(defender.Hp);
            hash.Add(defender.NextAttackTick);
            hash.Add(defender.LastAttackTick);
            hash.Add(defender.TargetEnemyId ?? -1);
        }

        foreach (var enemy in _enemies)
        {
            hash.Add(enemy.Id);
            hash.Add(enemy.WaveIndex);
            hash.Add(enemy.Cell.X);
            hash.Add(enemy.Cell.Y);
            hash.Add(enemy.Hp);
            hash.Add(enemy.Alive ? 1 : 0);
            hash.Add(enemy.IsMoving ? 1 : 0);
            hash.Add(enemy.MoveTarget.X);
            hash.Add(enemy.MoveTarget.Y);
            hash.Add(enemy.MoveProgress);
            hash.Add(enemy.NextAttackTick);
            hash.Add(enemy.LastAttackTick);
            if (enemy.Def.Slam is not null)
                hash.Add(enemy.NextSlamTick);
            hash.Add(enemy.AttackingBase ? 1 : 0);
            hash.Add(enemy.TargetDefenderId ?? -1);
            hash.Add(enemy.PathIndex);
            hash.Add(enemy.Path?.Length ?? 0);
            if (enemy.Path is not null)
            {
                foreach (var step in enemy.Path)
                {
                    hash.Add(step.X);
                    hash.Add(step.Y);
                }
            }
        }
        return hash.Value;
    }

    private BuildDef GetBuildDef(string id) =>
        _config.Builds.TryGetValue(id, out var def)
            ? def
            : throw new InvalidOperationException($"Unknown blueprint id '{id}'.");

    private EnemyDef GetEnemyDef(string id) =>
        _config.EnemiesById.TryGetValue(id, out var def)
            ? def
            : throw new InvalidOperationException($"Unknown enemy id '{id}'.");

    private struct Fnv1a64
    {
        private const ulong Offset = 14695981039346656037UL;
        private const ulong Prime = 1099511628211UL;
        private ulong _value;
        public ulong Value => _value == 0 ? Offset : _value;

        public void Add(long value)
        {
            var v = (ulong)value;
            if (_value == 0) _value = Offset;
            for (var i = 0; i < 8; i++)
            {
                _value ^= (byte)(v >> (i * 8));
                _value *= Prime;
            }
        }

        public void Add(int value) => Add((long)value);
    }
}
