using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using OrbitWheel.Core;

namespace OrbitWheel.Infrastructure;

public enum EngineSource
{
    BuiltIn,
    Settings,
    Bundled,
    System,
}

public enum EngineStatus
{
    Ready,
    Missing,
    Disabled,
}

public sealed record EngineInfo(
    string Id,
    string DisplayName,
    string? ExecutablePath,
    EngineSource Source,
    EngineStatus Status,
    string Reason)
{
    public bool IsReady => Status == EngineStatus.Ready;
}

/// <summary>
/// Finds each engine (FR-016): an explicit path from Settings first, then the bundled tools folder,
/// then a system install. Bundled binaries are checked against tools\manifest.json (FR-033).
/// </summary>
public sealed class EngineLocator
{
    private sealed record Candidate(string Id, string Name, string[] BundledRelative, string[] SystemPatterns, string[] PathNames);

    private static readonly Candidate[] Candidates =
    [
        new(BuiltInActions.Magick, "ImageMagick",
            [@"imagemagick\magick.exe"],
            [@"%ProgramFiles%\ImageMagick-*\magick.exe"],
            ["magick.exe"]),
        new(BuiltInActions.Ffmpeg, "FFmpeg",
            [@"ffmpeg\bin\ffmpeg.exe", @"ffmpeg\ffmpeg.exe"],
            [@"%ProgramFiles%\ffmpeg\bin\ffmpeg.exe", @"%LOCALAPPDATA%\Microsoft\WinGet\Links\ffmpeg.exe"],
            ["ffmpeg.exe"]),
        new(BuiltInActions.Soffice, "LibreOffice",
            [@"libreoffice\program\soffice.com", @"libreoffice\program\soffice.exe"],
            [@"%ProgramFiles%\LibreOffice\program\soffice.com", @"%ProgramFiles%\LibreOffice\program\soffice.exe"],
            ["soffice.com", "soffice.exe"]),
        new(BuiltInActions.Pandoc, "Pandoc",
            [@"pandoc\pandoc.exe"],
            [@"%LOCALAPPDATA%\Pandoc\pandoc.exe", @"%ProgramFiles%\Pandoc\pandoc.exe"],
            ["pandoc.exe"]),
        new(BuiltInActions.Qpdf, "QPDF",
            [@"qpdf\bin\qpdf.exe", @"qpdf\qpdf.exe"],
            [@"%ProgramFiles%\qpdf*\bin\qpdf.exe"],
            ["qpdf.exe"]),
    ];

    private readonly Func<OrbitSettings> _settings;
    private readonly string _toolsDir;
    private readonly ConcurrentDictionary<string, (long Size, DateTime Written, string Hash)> _hashCache = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string>? _manifest;
    private IReadOnlyDictionary<string, EngineInfo> _engines = new Dictionary<string, EngineInfo>();

    public EngineLocator(Func<OrbitSettings> settings, string? toolsDir = null)
    {
        _settings = settings;
        _toolsDir = toolsDir ?? AppPaths.ToolsDirectory;
        Refresh();
    }

    public IReadOnlyDictionary<string, EngineInfo> Engines => _engines;

    public bool IsAvailable(string engineId) =>
        engineId is BuiltInActions.Shell ||
        (_engines.TryGetValue(engineId, out var e) && e.IsReady);

    public void Refresh()
    {
        _manifest = LoadManifest();
        var result = new Dictionary<string, EngineInfo>(StringComparer.OrdinalIgnoreCase)
        {
            [BuiltInActions.Zip] = new(BuiltInActions.Zip, "ZIP (.NET)", null, EngineSource.BuiltIn, EngineStatus.Ready, "Built in"),
            [BuiltInActions.PdfRender] = LocateAppRenderer(BuiltInActions.PdfRender, "Windows PDF renderer", "Built into Windows"),
            [BuiltInActions.Compose] = LocateAppRenderer(BuiltInActions.Compose, "Orbit Wheel picture composer", "Built in"),
        };

        foreach (var c in Candidates)
        {
            result[c.Id] = Locate(c);
        }

        _engines = result;
    }

    /// <summary>Returns the executable path for a ready engine, re-verifying bundled binaries before each launch.</summary>
    public string Resolve(string engineId)
    {
        if (!_engines.TryGetValue(engineId, out var info) || info.ExecutablePath is null)
        {
            throw new OrbException(OrbErrorCode.EngineMissing, engineId);
        }

        if (info.Status == EngineStatus.Disabled)
        {
            throw new OrbException(OrbErrorCode.EngineIntegrityFailed, info.Reason);
        }

        if (info.Source == EngineSource.Bundled && _manifest is not null && !VerifyBundled(info.ExecutablePath, out var reason))
        {
            throw new OrbException(OrbErrorCode.EngineIntegrityFailed, reason);
        }

        return info.ExecutablePath;
    }

    public static async Task<string?> GetVersionAsync(EngineInfo engine)
    {
        if (engine.ExecutablePath is null) return null;
        var arg = engine.Id switch
        {
            BuiltInActions.Ffmpeg => "-version",
            BuiltInActions.Magick => "-version",
            _ => "--version",
        };

        try
        {
            using var p = Process.Start(new ProcessStartInfo(engine.ExecutablePath, [arg])
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (p is null) return null;
            var text = await p.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)).ConfigureAwait(false);
            try { p.Kill(true); } catch (InvalidOperationException) { }
            return text?.Trim();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or TimeoutException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Renderers built into Orbit Wheel itself, run as separate processes with the usual job limits so a
    /// damaged file can't take down the app: PDF pages ("OrbitWheel.exe --render-pdf", using Windows'
    /// renderer) and Background ("OrbitWheel.exe --compose-background").
    /// </summary>
    private EngineInfo LocateAppRenderer(string id, string name, string note)
    {
        if (_settings().EnginePaths.TryGetValue(id, out var configured) && File.Exists(configured))
        {
            return new(id, name, configured, EngineSource.Settings, EngineStatus.Ready, "Set in Settings");
        }

        var exe = Path.Combine(AppPaths.AppDirectory, "OrbitWheel.exe");
        return File.Exists(exe)
            ? new(id, name, exe, EngineSource.BuiltIn, EngineStatus.Ready, note)
            : new(id, name, null, EngineSource.BuiltIn, EngineStatus.Missing, "OrbitWheel.exe not found");
    }

    private EngineInfo Locate(Candidate c)
    {
        var settings = _settings();
        if (settings.EnginePaths.TryGetValue(c.Id, out var configured) && !string.IsNullOrWhiteSpace(configured))
        {
            return File.Exists(configured)
                ? new(c.Id, c.Name, configured, EngineSource.Settings, EngineStatus.Ready, "Set in Settings")
                : new(c.Id, c.Name, null, EngineSource.Settings, EngineStatus.Missing, "The path set in Settings does not exist");
        }

        foreach (var rel in c.BundledRelative)
        {
            var full = Path.Combine(_toolsDir, rel);
            if (!File.Exists(full)) continue;

            if (_manifest is null)
            {
                return new(c.Id, c.Name, full, EngineSource.Bundled, EngineStatus.Ready, "Bundled (unverified: no tools\\manifest.json)");
            }

            return VerifyBundled(full, out var reason)
                ? new(c.Id, c.Name, full, EngineSource.Bundled, EngineStatus.Ready, "Bundled, hash verified")
                : new(c.Id, c.Name, full, EngineSource.Bundled, EngineStatus.Disabled, reason);
        }

        foreach (var pattern in c.SystemPatterns)
        {
            var found = ExpandPattern(Environment.ExpandEnvironmentVariables(pattern));
            if (found is not null)
            {
                return new(c.Id, c.Name, found, EngineSource.System, EngineStatus.Ready, "System install");
            }
        }

        foreach (var name in c.PathNames)
        {
            var onPath = FindOnPath(name);
            if (onPath is not null)
            {
                return new(c.Id, c.Name, onPath, EngineSource.System, EngineStatus.Ready, "Found on PATH");
            }
        }

        return new(c.Id, c.Name, null, EngineSource.Bundled, EngineStatus.Missing, "Not installed");
    }

    private bool VerifyBundled(string fullPath, out string reason)
    {
        var rel = Path.GetRelativePath(_toolsDir, fullPath).Replace('\\', '/');
        if (_manifest is null || !_manifest.TryGetValue(rel, out var expected))
        {
            reason = $"{rel} is not listed in tools\\manifest.json";
            return false;
        }

        var actual = HashOf(fullPath);
        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
        {
            reason = $"{rel} does not match its SHA-256 in tools\\manifest.json";
            return false;
        }

        reason = "";
        return true;
    }

    private string HashOf(string path)
    {
        var info = new FileInfo(path);
        if (_hashCache.TryGetValue(path, out var cached) && cached.Size == info.Length && cached.Written == info.LastWriteTimeUtc)
        {
            return cached.Hash;
        }

        using var stream = File.OpenRead(path);
        var hash = Convert.ToHexString(SHA256.HashData(stream));
        _hashCache[path] = (info.Length, info.LastWriteTimeUtc, hash);
        return hash;
    }

    private Dictionary<string, string>? LoadManifest()
    {
        var file = Path.Combine(_toolsDir, "manifest.json");
        if (!File.Exists(file)) return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var files = doc.RootElement.GetProperty("files");
            return files.EnumerateObject().ToDictionary(p => p.Name.Replace('\\', '/'), p => p.Value.GetString() ?? "", StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Warn($"tools\\manifest.json is invalid: {ex.Message}");
            return new Dictionary<string, string>();
        }
    }

    private static string? ExpandPattern(string pattern)
    {
        if (!pattern.Contains('*'))
        {
            return File.Exists(pattern) ? pattern : null;
        }

        // Supports one wildcard directory segment, for example C:\Program Files\ImageMagick-*\magick.exe
        var parts = pattern.Split('\\');
        var idx = Array.FindIndex(parts, p => p.Contains('*'));
        var root = string.Join('\\', parts[..idx]);
        if (!Directory.Exists(root)) return null;
        var rest = string.Join('\\', parts[(idx + 1)..]);
        foreach (var dir in Directory.EnumerateDirectories(root, parts[idx]).OrderDescending())
        {
            var candidate = Path.Combine(dir, rest);
            if (File.Exists(candidate)) return candidate;
        }

        return null;
    }

    private static string? FindOnPath(string exe)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim('"'), exe);
                if (Path.IsPathFullyQualified(candidate) && File.Exists(candidate)) return candidate;
            }
            catch (ArgumentException)
            {
            }
        }

        return null;
    }
}
