namespace TowerDefense.Sim.Core;

/// <summary>
/// Loads and validates the ordered stage list without hard-coding stage IDs in
/// the UI, tests or headless runner.  Stage files are plain *.json next to one
/// another and are sorted by their declared id.
/// </summary>
public static class StageCatalog
{
    public static IReadOnlyList<StageDef> LoadDirectory(string directory, BalanceConfig config)
    {
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException($"Stage directory not found: {directory}");

        var stages = Directory
            .GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
            .Select(StageDef.Load)
            .OrderBy(stage => stage.Id, NaturalIdComparer.Instance)
            .ToList();

        if (stages.Count == 0)
            throw new InvalidOperationException($"No stage files found in {directory}.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var stage in stages)
        {
            if (string.IsNullOrWhiteSpace(stage.Id))
                throw new InvalidOperationException("Stage id is required.");
            if (!ids.Add(stage.Id))
                throw new InvalidOperationException($"Duplicate stage id: {stage.Id}");
            stage.Validate(config);
        }
        return stages;
    }
}

/// <summary>
/// Orders ids such as "1-2" before "1-10" while keeping letter prefixes (for
/// example attack ids "A-1", "A-2") deterministic.  Numeric runs compare by
/// value; everything else compares ordinal.
/// </summary>
public sealed class NaturalIdComparer : IComparer<string>
{
    public static readonly NaturalIdComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
            return 0;
        if (x is null)
            return -1;
        if (y is null)
            return 1;
        var i = 0;
        var j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsDigit(x[i]) && char.IsDigit(y[j]))
            {
                var startX = i;
                var startY = j;
                while (i < x.Length && char.IsDigit(x[i]))
                    i++;
                while (j < y.Length && char.IsDigit(y[j]))
                    j++;
                var spanX = x.AsSpan(startX, i - startX).TrimStart('0');
                var spanY = y.AsSpan(startY, j - startY).TrimStart('0');
                var lengthCompare = spanX.Length.CompareTo(spanY.Length);
                if (lengthCompare != 0)
                    return lengthCompare;
                var valueCompare = spanX.CompareTo(spanY, StringComparison.Ordinal);
                if (valueCompare != 0)
                    return valueCompare;
                continue;
            }

            var charCompare = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
            if (charCompare != 0)
                return charCompare;
            i++;
            j++;
        }
        return (x.Length - i).CompareTo(y.Length - j);
    }
}
