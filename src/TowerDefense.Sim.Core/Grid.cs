namespace TowerDefense.Sim.Core;

public readonly record struct GridPos(int X, int Y)
{
    public int ManhattanDistanceTo(GridPos other) => Math.Abs(X - other.X) + Math.Abs(Y - other.Y);
}

public sealed class GameMap
{
    private static readonly (int Dx, int Dy)[] NeighborDirections =
    {
        (0, -1), // up
        (-1, 0), // left
        (0, 1),  // down
        (1, 0),  // right
    };

    private readonly HashSet<GridPos> _baseCells = new();
    private readonly GridPos[] _baseAdjacentCells;
    private readonly Dictionary<string, GridPos> _entryPoints = new(StringComparer.Ordinal);

    public GameMap(BalanceConfig config)
    {
        Width = config.Grid.Columns;
        Height = config.Grid.Rows;
        BaseXMin = config.Grid.Base.XMin;
        BaseXMax = config.Grid.Base.XMax;
        BaseYMin = config.Grid.Base.YMin;
        BaseYMax = config.Grid.Base.YMax;
        BorderBuildable = config.Grid.BorderBuildable;

        if (Width <= 0 || Height <= 0 || BaseXMin > BaseXMax || BaseYMin > BaseYMax)
            throw new InvalidOperationException("Invalid grid or base rectangle.");
        if (BaseXMin < 0 || BaseYMin < 0 || BaseXMax >= Width || BaseYMax >= Height)
            throw new InvalidOperationException("Base rectangle must be inside the grid.");

        for (var y = BaseYMin; y <= BaseYMax; y++)
            for (var x = BaseXMin; x <= BaseXMax; x++)
                _baseCells.Add(new GridPos(x, y));

        var adjacent = new List<GridPos>();
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var p = new GridPos(x, y);
                if (IsBaseCell(p))
                    continue;
                if (NeighborDirections.Any(d => _baseCells.Contains(new GridPos(x + d.Dx, y + d.Dy))))
                    adjacent.Add(p);
            }
        _baseAdjacentCells = adjacent.OrderBy(p => p.Y).ThenBy(p => p.X).ToArray();

        foreach (var pair in config.Grid.EntryPoints)
        {
            var pos = new GridPos(pair.Value.X, pair.Value.Y);
            if (!Contains(pos))
                throw new InvalidOperationException($"Entry point '{pair.Key}' is outside the grid.");
            _entryPoints[pair.Key] = pos;
        }
    }

    public int Width { get; }
    public int Height { get; }
    public int BaseXMin { get; }
    public int BaseXMax { get; }
    public int BaseYMin { get; }
    public int BaseYMax { get; }
    public bool BorderBuildable { get; }
    public IReadOnlyDictionary<string, GridPos> EntryPoints => _entryPoints;
    public IReadOnlyList<GridPos> BaseAdjacentCells => _baseAdjacentCells;

    public bool Contains(GridPos p) => p.X >= 0 && p.Y >= 0 && p.X < Width && p.Y < Height;

    public bool IsBaseCell(GridPos p) =>
        p.X >= BaseXMin && p.X <= BaseXMax && p.Y >= BaseYMin && p.Y <= BaseYMax;

    public bool IsBorderCell(GridPos p) =>
        Contains(p) && (p.X == 0 || p.Y == 0 || p.X == Width - 1 || p.Y == Height - 1);

    public bool IsBaseAdjacent(GridPos p)
    {
        if (!Contains(p) || IsBaseCell(p))
            return false;
        foreach (var d in NeighborDirections)
        {
            if (IsBaseCell(new GridPos(p.X + d.Dx, p.Y + d.Dy)))
                return true;
        }
        return false;
    }

    public bool IsBuildable(GridPos p)
    {
        if (!Contains(p) || IsBaseCell(p))
            return false;
        if (!BorderBuildable && IsBorderCell(p))
            return false;
        return true;
    }

    public GridPos GetEntryPoint(string name)
    {
        if (!_entryPoints.TryGetValue(name, out var point))
            throw new InvalidOperationException($"Unknown entry point '{name}'.");
        return point;
    }

    public static IReadOnlyList<(int Dx, int Dy)> Neighbors => NeighborDirections;
}

public sealed record OpenPathResult(
    bool Found,
    IReadOnlyList<GridPos> Steps,
    int Length,
    int DirectDistance,
    bool WithinTolerance);

public static class GridPathfinder
{
    /// <summary>
    /// Generic four-neighbor BFS. Returns the steps after <paramref name="start"/> up to and
    /// including the first goal cell, or null when no goal is reachable.
    /// </summary>
    public static IReadOnlyList<GridPos>? FindPath(
        GameMap map,
        GridPos start,
        Func<GridPos, bool> isBlocked,
        Func<GridPos, bool> isGoal)
    {
        if (!map.Contains(start))
            throw new ArgumentOutOfRangeException(nameof(start), "Start cell is outside the map.");
        if (isBlocked(start))
            return null;
        if (isGoal(start))
            return Array.Empty<GridPos>();

        var queue = new Queue<GridPos>();
        var cameFrom = new Dictionary<GridPos, GridPos> { [start] = start };
        queue.Enqueue(start);
        GridPos? found = null;

        while (queue.Count > 0 && found is null)
        {
            var current = queue.Dequeue();
            foreach (var (dx, dy) in GameMap.Neighbors)
            {
                var next = new GridPos(current.X + dx, current.Y + dy);
                if (!map.Contains(next) || cameFrom.ContainsKey(next) || isBlocked(next))
                    continue;
                cameFrom[next] = current;
                if (isGoal(next))
                {
                    found = next;
                    break;
                }
                queue.Enqueue(next);
            }
        }

        if (found is null)
            return null;

        var steps = new List<GridPos>();
        var cursor = found.Value;
        while (cursor != start)
        {
            steps.Add(cursor);
            cursor = cameFrom[cursor];
        }
        steps.Reverse();
        return steps;
    }

    public static OpenPathResult FindOpenPath(
        GameMap map,
        GridPos start,
        Func<GridPos, bool> isBlocked,
        int detourRatioBp)
    {
        if (!map.Contains(start))
            throw new ArgumentOutOfRangeException(nameof(start), "Start cell is outside the map.");

        var directDistance = map.BaseAdjacentCells.Min(goal => start.ManhattanDistanceTo(goal));
        var queue = new Queue<GridPos>();
        var cameFrom = new Dictionary<GridPos, GridPos> { [start] = start };
        queue.Enqueue(start);
        GridPos? goal = null;

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (map.IsBaseAdjacent(current) && !isBlocked(current))
            {
                goal = current;
                break;
            }

            foreach (var (dx, dy) in GameMap.Neighbors)
            {
                var next = new GridPos(current.X + dx, current.Y + dy);
                if (!map.Contains(next) || cameFrom.ContainsKey(next) || isBlocked(next))
                    continue;
                cameFrom[next] = current;
                queue.Enqueue(next);
            }
        }

        if (goal is null)
            return new OpenPathResult(false, Array.Empty<GridPos>(), 0, directDistance, false);

        var steps = new List<GridPos>();
        var cursor = goal.Value;
        while (cursor != start)
        {
            steps.Add(cursor);
            cursor = cameFrom[cursor];
        }
        steps.Reverse();
        var withinTolerance = (long)steps.Count * SimConstants.BasisPoints
            <= (long)directDistance * detourRatioBp;
        return new OpenPathResult(true, steps, steps.Count, directDistance, withinTolerance);
    }

    public static GridPos NearestBaseAdjacentCell(GameMap map, GridPos from)
    {
        var best = map.BaseAdjacentCells[0];
        var bestDistance = from.ManhattanDistanceTo(best);
        for (var i = 1; i < map.BaseAdjacentCells.Count; i++)
        {
            var candidate = map.BaseAdjacentCells[i];
            var distance = from.ManhattanDistanceTo(candidate);
            if (distance < bestDistance)
            {
                best = candidate;
                bestDistance = distance;
            }
        }
        return best;
    }
}
