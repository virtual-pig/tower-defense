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
            .OrderBy(stage => stage.Id, StringComparer.Ordinal)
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
