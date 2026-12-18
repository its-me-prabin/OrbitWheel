namespace OrbitWheel.Core;

/// <summary>
/// Output naming rules (PRD: Output naming rules, FR-011):
/// format change keeps the name; same-format operations add the action in parentheses;
/// collisions add a counter; nothing is overwritten.
/// </summary>
public static class OutputNaming
{
    public static string FileName(string sourcePath, ActionDescriptor action)
    {
        var baseName = Path.GetFileNameWithoutExtension(sourcePath);
        var sourceExt = Path.GetExtension(sourcePath);
        var outExt = action.OutputExtension ?? ExtensionAliases.Writable(sourceExt);

        if (action.Suffix is not null)
        {
            return $"{baseName} ({action.Suffix}){outExt}";
        }

        if (ExtensionAliases.Same(outExt, sourceExt))
        {
            return $"{baseName} ({action.Label.ToLowerInvariant()}){outExt}";
        }

        return baseName + outExt;
    }

    /// <summary>Folder name for actions that produce several files (PDF split, Extract ZIP).</summary>
    public static string FolderName(string sourcePath, ActionDescriptor action)
    {
        var baseName = Path.GetFileNameWithoutExtension(sourcePath);
        return action.Suffix is null ? baseName : $"{baseName} ({action.Suffix})";
    }

    /// <summary>Name for a combined output: merge is named after the first file; a ZIP of several files after their folder.</summary>
    public static string CombinedFileName(IReadOnlyList<string> sources, ActionDescriptor action)
    {
        var first = sources[0];
        if (action.Id == "archive-zip")
        {
            if (sources.Count == 1)
            {
                return Path.GetFileNameWithoutExtension(first) + ".zip";
            }

            var folder = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(first))?.TrimEnd(Path.DirectorySeparatorChar));
            return (string.IsNullOrEmpty(folder) ? "Archive" : folder) + ".zip";
        }

        return FileName(first, action);
    }

    /// <summary>Returns a path in <paramref name="directory"/> that does not exist yet: "name.ext", "name (2).ext", …</summary>
    public static string Unique(string directory, string fileName, Func<string, bool>? exists = null)
    {
        exists ??= p => File.Exists(p) || Directory.Exists(p);
        var candidate = Path.Combine(directory, fileName);
        if (!exists(candidate))
        {
            return candidate;
        }

        var ext = Path.GetExtension(fileName);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        for (var i = 2; i < 10_000; i++)
        {
            candidate = Path.Combine(directory, $"{stem} ({i}){ext}");
            if (!exists(candidate))
            {
                return candidate;
            }
        }

        throw new IOException("Could not find a free output name.");
    }
}
