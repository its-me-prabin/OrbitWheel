namespace OrbitWheel.Core;

/// <summary>Why the catalog offers no processing actions for a selection.</summary>
public enum CatalogNotice
{
    None,
    UntrustedFiles,
    MixedCategories,
    MissingFiles,
}

public sealed record CatalogResult(IReadOnlyList<ActionDescriptor> Actions, CatalogNotice Notice);

/// <summary>
/// The local, versioned action registry (PRD: Action catalog). Resolves a selection of files
/// to the actions that the files and the installed engines support.
/// </summary>
public sealed class ActionCatalog
{
    public const int MaxBatchFiles = 100;

    private readonly IReadOnlyList<ActionDescriptor> _actions;
    private readonly Func<string, bool> _engineAvailable;

    public ActionCatalog(IEnumerable<ActionDescriptor> actions, Func<string, bool> engineAvailable)
    {
        _actions = actions.ToList();
        _engineAvailable = engineAvailable;
    }

    public static ActionCatalog CreateDefault(Func<string, bool> engineAvailable) =>
        new(BuiltInActions.All, engineAvailable);

    public IReadOnlyList<ActionDescriptor> All => _actions;

    public ActionDescriptor? Find(string id) => _actions.FirstOrDefault(a => a.Id == id);

    public bool IsEngineAvailable(string engineId) => _engineAvailable(engineId);

    /// <summary>Actions for one wheel, filtered by file compatibility, engine availability and hidden actions.</summary>
    public CatalogResult Resolve(IReadOnlyList<FileIdentity> files, WheelKind wheel, ISet<string>? hidden = null)
    {
        var all = ResolveAll(files, hidden);
        return all with { Actions = all.Actions.Where(a => a.Wheel == wheel).ToList() };
    }

    /// <summary>Every compatible action across all wheels (used by the keyboard action list).</summary>
    public CatalogResult ResolveAll(IReadOnlyList<FileIdentity> files, ISet<string>? hidden = null)
    {
        if (files.Count == 0)
        {
            return new([], CatalogNotice.MissingFiles);
        }

        var notice = CatalogNotice.None;
        var processingAllowed = true;

        if (files.Any(f => f.Category != FileCategory.Unknown && !f.SignatureMatches))
        {
            notice = CatalogNotice.UntrustedFiles;
            processingAllowed = false;
        }

        var categories = files.Select(f => f.Category).Distinct().ToList();
        var single = categories.Count == 1 ? categories[0] : (FileCategory?)null;
        if (single is null && notice == CatalogNotice.None)
        {
            notice = CatalogNotice.MixedCategories;
        }

        var result = new List<ActionDescriptor>();
        foreach (var action in _actions)
        {
            if (hidden is not null && hidden.Contains(action.Id)) continue;
            if (files.Count < action.MinFiles || files.Count > action.MaxFiles) continue;

            if (action.IsProcessing)
            {
                if (!processingAllowed) continue;
                if (!_engineAvailable(action.EngineId)) continue;
                if (files.Count > MaxBatchFiles) continue;
            }

            if (action.Categories.Length > 0)
            {
                // Category-specific actions need a single-category selection.
                if (single is null) continue;
                if (!files.All(action.Accepts)) continue;
                // Hide "convert to PNG" when every file is already PNG.
                if (files.All(action.IsNoOpFor)) continue;
            }

            result.Add(action);
        }

        return new(result, notice);
    }
}
