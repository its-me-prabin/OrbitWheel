namespace OrbitWheel.Core;

/// <summary>How an action maps files to jobs.</summary>
public enum ActionShape
{
    /// <summary>One job per input file, one output per job.</summary>
    PerFile,
    /// <summary>All inputs combine into one output (PDF merge, Add to ZIP).</summary>
    Combine,
    /// <summary>One job per input that produces a folder of outputs (PDF split, Extract ZIP).</summary>
    MultiOutput,
    /// <summary>Runs immediately in the shell with no engine and no output file (Copy path, Show in folder).</summary>
    Shell,
}

/// <summary>Editors that open after the drop, before the job runs.</summary>
public enum ActionEditor
{
    None,
    /// <summary>Choose the part of the picture to keep. Fills in a <see cref="CropSpec"/>.</summary>
    Crop,
    /// <summary>Put the picture on a background. Fills in a <see cref="BackgroundSpec"/>.</summary>
    Background,
}

/// <summary>A named option set for an action (FR-028). <see cref="Value"/> is interpreted by the engine adapter.</summary>
public sealed record Preset(string Id, string Label, string Value, string? InputPrompt = null)
{
    /// <summary>When set, the user is asked for a value (for example a page range) before the job runs.</summary>
    public bool NeedsInput => InputPrompt is not null;
}

/// <summary>
/// Declares one action in the registry (FR-008): what it accepts, what it produces,
/// which engine runs it, and its presets.
/// </summary>
public sealed record ActionDescriptor
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    /// <summary>Segoe Fluent / MDL2 glyph shown in the wheel sector.</summary>
    public string Glyph { get; init; } = "";
    public required WheelKind Wheel { get; init; }
    /// <summary>Accepted categories; empty means any file, including unknown types.</summary>
    public FileCategory[] Categories { get; init; } = [];
    /// <summary>Optional extension filter inside the categories (lower case, with dot).</summary>
    public string[]? InputExtensions { get; init; }
    /// <summary>Output extension; null keeps the input's extension.</summary>
    public string? OutputExtension { get; init; }
    /// <summary>For same-format operations: the word put in parentheses in the output name.</summary>
    public string? Suffix { get; init; }
    public required string EngineId { get; init; }
    public ActionShape Shape { get; init; } = ActionShape.PerFile;
    public Preset[] Presets { get; init; } = [];
    public int MinFiles { get; init; } = 1;
    /// <summary>Most files the action takes at once (an editor that works on one picture).</summary>
    public int MaxFiles { get; init; } = int.MaxValue;
    /// <summary>An editor that opens before the job runs and fills in the preset value (crop, background).</summary>
    public ActionEditor Editor { get; init; } = ActionEditor.None;
    public bool Destructive { get; init; }
    /// <summary>Short note shown when the conversion may lose fidelity (PRD: Format coverage policy).</summary>
    public string? FidelityNote { get; init; }

    public bool IsProcessing => Shape != ActionShape.Shell;

    public bool Accepts(FileIdentity file)
    {
        if (Categories.Length > 0 && !Categories.Contains(file.Category))
        {
            return false;
        }

        if (InputExtensions is { Length: > 0 } &&
            !InputExtensions.Contains(file.Extension.ToLowerInvariant()))
        {
            return false;
        }

        return true;
    }

    /// <summary>True when a conversion would produce the same format as the input (hidden from the wheel).</summary>
    public bool IsNoOpFor(FileIdentity file) =>
        Wheel == WheelKind.Conversion &&
        OutputExtension is not null &&
        ExtensionAliases.Same(OutputExtension, file.Extension);
}

public static class ExtensionAliases
{
    private static readonly Dictionary<string, string> Canonical = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpeg"] = ".jpg",
        [".tif"] = ".tiff",
        [".htm"] = ".html",
        [".markdown"] = ".md",
        [".heif"] = ".heic",
    };

    /// <summary>
    /// Formats the engines can read but not write. Same-format tools (resize, rotate, strip) save these
    /// as the extension given here instead.
    /// </summary>
    private static readonly Dictionary<string, string> ReadOnly = new(StringComparer.OrdinalIgnoreCase)
    {
        [".heic"] = ".jpg",
        [".heif"] = ".jpg",
    };

    /// <summary>The extension a same-format tool writes for a source with this extension.</summary>
    public static string Writable(string ext) => ReadOnly.TryGetValue(ext, out var w) ? w : ext;

    public static string Normalize(string ext) =>
        Canonical.TryGetValue(ext, out var c) ? c : ext.ToLowerInvariant();

    public static bool Same(string a, string b) => Normalize(a) == Normalize(b);
}
