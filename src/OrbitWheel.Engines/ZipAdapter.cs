using System.IO.Compression;
using OrbitWheel.Core;

namespace OrbitWheel.Engines;

/// <summary>Limits applied when extracting archives (PRD: Threat model, archive bomb).</summary>
public sealed record ArchiveLimits(int MaxEntries = 10_000, long MaxTotalBytes = 10L * 1024 * 1024 * 1024, double MaxCompressionRatio = 200);

/// <summary>ZIP create and safe extract, in-process with System.IO.Compression (no external engine).</summary>
public sealed class ZipAdapter : IEngineAdapter
{
    public string EngineId => BuiltInActions.Zip;

    public ArchiveLimits Limits { get; init; } = new();

    public Task RunAsync(EngineJob job, IProgress<double> progress, CancellationToken ct) =>
        Task.Run(() =>
        {
            if (job.Action.Id == "archive-zip")
            {
                Create(job.Inputs, job.TempOutputFile!, progress, ct);
            }
            else
            {
                SafeExtract(job.Inputs[0], job.TempOutputDirectory!, Limits, progress, ct);
            }
        }, ct);

    public static void Create(IReadOnlyList<string> inputs, string output, IProgress<double>? progress, CancellationToken ct)
    {
        var entries = new List<(string Source, string EntryName)>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var input in inputs)
        {
            if (Directory.Exists(input))
            {
                var root = Path.GetFileName(input.TrimEnd(Path.DirectorySeparatorChar));
                foreach (var file in Directory.EnumerateFiles(input, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                {
                    entries.Add((file, Unique(used, $"{root}/{Path.GetRelativePath(input, file).Replace('\\', '/')}")));
                }
            }
            else
            {
                entries.Add((input, Unique(used, Path.GetFileName(input))));
            }
        }

        using var zip = ZipFile.Open(output, ZipArchiveMode.Create);
        for (var i = 0; i < entries.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            zip.CreateEntryFromFile(entries[i].Source, entries[i].EntryName, CompressionLevel.Optimal);
            progress?.Report((i + 1.0) / entries.Count);
        }
    }

    /// <summary>
    /// Extracts with path-traversal, entry-count, total-size and compression-ratio checks.
    /// Sizes are enforced on bytes actually written, not only on the headers' claims.
    /// </summary>
    public static void SafeExtract(string archive, string destination, ArchiveLimits limits, IProgress<double>? progress, CancellationToken ct)
    {
        var root = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(root);

        using var zip = ZipFile.OpenRead(archive);
        if (zip.Entries.Count > limits.MaxEntries)
        {
            throw new OrbException(OrbErrorCode.ArchiveLimitExceeded, $"{zip.Entries.Count} entries");
        }

        // Validate every path before writing anything.
        foreach (var entry in zip.Entries)
        {
            var target = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase) || Path.IsPathRooted(entry.FullName))
            {
                throw new OrbException(OrbErrorCode.UnsafeArchiveEntry, entry.FullName);
            }
        }

        var archiveSize = Math.Max(1, new FileInfo(archive).Length);
        var maxBytes = Math.Min(limits.MaxTotalBytes, (long)(archiveSize * limits.MaxCompressionRatio) + 64L * 1024 * 1024);
        long written = 0;
        var buffer = new byte[81920];

        for (var i = 0; i < zip.Entries.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var entry = zip.Entries[i];
            var target = Path.GetFullPath(Path.Combine(root, entry.FullName));

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(target);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using (var input = entry.Open())
            using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
            {
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    written += read;
                    if (written > maxBytes)
                    {
                        throw new OrbException(OrbErrorCode.ArchiveLimitExceeded, "Expanded size limit reached");
                    }

                    output.Write(buffer, 0, read);
                }
            }

            progress?.Report((i + 1.0) / zip.Entries.Count);
        }
    }

    private static string Unique(HashSet<string> used, string name)
    {
        if (used.Add(name)) return name;
        var ext = Path.GetExtension(name);
        var stem = name[..^ext.Length];
        for (var i = 2; ; i++)
        {
            var candidate = $"{stem} ({i}){ext}";
            if (used.Add(candidate)) return candidate;
        }
    }
}
