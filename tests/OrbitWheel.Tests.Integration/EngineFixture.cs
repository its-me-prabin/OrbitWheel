using System.Diagnostics;
using OrbitWheel.Core;
using OrbitWheel.Engines;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.Tests.Integration;

/// <summary>
/// Real engines from the repository's tools folder (packaging\Get-Engines.ps1) plus fixtures generated
/// with them in a temp folder. Tests for an engine that isn't present return early.
/// </summary>
public sealed class EngineFixture : IDisposable
{
    public EngineFixture()
    {
        ToolsDir = FindRepoTools();
        Settings = new OrbitSettings { MaxParallelJobs = 4 };

        // The PDF renderer is OrbitWheel.exe itself (--render-pdf); use the app built alongside the tests.
        AppExe = FindAppExe();
        if (AppExe is not null)
        {
            Settings.EnginePaths[BuiltInActions.PdfRender] = AppExe;
            Settings.EnginePaths[BuiltInActions.Compose] = AppExe;
        }
        var heic = Path.Combine(ToolsDir, "samples", "example.heic");
        HeicSample = File.Exists(heic) ? heic : null;
        Engines = new EngineLocator(() => Settings, ToolsDir);
        Jobs = JobCoordinator.CreateDefault(Engines, () => Settings, stats: null);
        Dir = Directory.CreateTempSubdirectory("orbit-it-").FullName;

        if (Has(BuiltInActions.Magick))
        {
            Photo = Path.Combine(Dir, "Holiday photo.png");
            Tool(BuiltInActions.Magick, "-size", "320x240", "gradient:red-blue", Photo);
            Animated = Path.Combine(Dir, "spinner.gif");
            Tool(BuiltInActions.Magick, "-size", "64x64", "-delay", "20", "xc:red", "xc:blue", Animated);
            Jpeg = Path.Combine(Dir, "camera.jpg");
            Tool(BuiltInActions.Magick, "-size", "400x300", "plasma:", "-set", "comment", "secret", Jpeg);
        }

        if (Has(BuiltInActions.Ffmpeg))
        {
            Clip = Path.Combine(Dir, "phone clip.mov");
            Tool(BuiltInActions.Ffmpeg, "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "testsrc=duration=2:size=320x240:rate=25",
                "-f", "lavfi", "-i", "sine=frequency=440:duration=2", "-c:v", "mpeg4", "-c:a", "aac", "-shortest", Clip);
            LongClip = Path.Combine(Dir, "long clip.mp4");
            Tool(BuiltInActions.Ffmpeg, "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "testsrc=duration=30:size=640x480:rate=30",
                "-c:v", "mpeg4", "-q:v", "5", LongClip);
            Tone = Path.Combine(Dir, "tone.wav");
            Tool(BuiltInActions.Ffmpeg, "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "sine=frequency=440:duration=2", Tone);
        }

        Text = Path.Combine(Dir, "Contract.txt");
        File.WriteAllText(Text, "Contract\n\nThe parties agree to convert files offline.\n");
        Markdown = Path.Combine(Dir, "notes.md");
        File.WriteAllText(Markdown, "# Notes\n\n- one\n- two\n\n| a | b |\n|---|---|\n| 1 | 2 |\n");
        Csv = Path.Combine(Dir, "budget.csv");
        File.WriteAllText(Csv, "item,amount\nrent,1200\nfood,300\n");
    }

    public string ToolsDir { get; }
    public string? AppExe { get; }

    /// <summary>tools\samples\example.heic (libheif's example photo); HEIC tests return early without it.</summary>
    public string? HeicSample { get; }
    public OrbitSettings Settings { get; }
    public EngineLocator Engines { get; }
    public JobCoordinator Jobs { get; }
    public string Dir { get; }
    public string? Photo { get; }
    public string? Animated { get; }
    public string? Jpeg { get; }
    public string? Clip { get; }
    public string? LongClip { get; }
    public string? Tone { get; }
    public string Text { get; }
    public string Markdown { get; }
    public string Csv { get; }

    public bool Has(string engine) => Engines.IsAvailable(engine);

    public static ActionDescriptor Action(string id) => BuiltInActions.All.Single(a => a.Id == id);

    public async Task<Job> RunAsync(string actionId, string[] inputs, string? preset = null, int timeoutSeconds = 180)
    {
        var job = Jobs.Submit(Action(actionId), inputs, preset).Single();
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (!job.IsFinished && DateTime.UtcNow < deadline) await Task.Delay(100);
        Assert.True(job.IsFinished, $"{actionId} did not finish in {timeoutSeconds}s");
        return job;
    }

    public static void AssertSucceeded(Job job)
    {
        Assert.True(job.Status == JobStatus.Succeeded,
            $"{job.Action.Id} {job.Status}: {job.Error?.CodeText} {job.Error?.Message} {job.Error?.Details}");
        Assert.True(File.Exists(job.OutputPath) || Directory.Exists(job.OutputPath), "output missing");
    }

    /// <summary>Runs an engine executable directly (fixture creation and output inspection).</summary>
    public string Tool(string engine, params string[] args) => ToolExe(Engines.Resolve(engine), args);

    public string ToolExe(string exe, params string[] args)
    {
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(120_000)) p.Kill(true);
        if (p.ExitCode != 0) throw new InvalidOperationException($"{Path.GetFileName(exe)} failed: {stderr.Result}");
        return stdout.Result.Trim();
    }

    public string Ffprobe => Path.Combine(Path.GetDirectoryName(Engines.Resolve(BuiltInActions.Ffmpeg))!, "ffprobe.exe");

    public void Dispose()
    {
        try
        {
            Directory.Delete(Dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static string? FindAppExe()
    {
        var repo = Path.GetDirectoryName(FindRepoTools())!;
        var bin = Path.Combine(repo, "src", "OrbitWheel.App", "bin");
        return Directory.Exists(bin)
            ? Directory.EnumerateFiles(bin, "OrbitWheel.exe", SearchOption.AllDirectories)
                .Where(p => p.Contains("windows10.0", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault()
            : null;
    }

    private static string FindRepoTools()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "OrbitWheel.sln"))) return Path.Combine(dir.FullName, "tools");
        }

        return Path.Combine(AppContext.BaseDirectory, "tools");
    }
}

[CollectionDefinition("engines")]
public sealed class EngineCollection : ICollectionFixture<EngineFixture>;
