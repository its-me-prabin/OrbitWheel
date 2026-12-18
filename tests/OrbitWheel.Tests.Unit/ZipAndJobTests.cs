using System.IO.Compression;
using OrbitWheel.Core;
using OrbitWheel.Engines;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.Tests.Unit;

public class ZipAndJobTests
{
    [Fact]
    public void Extract_rejects_path_traversal_and_writes_nothing_outside()
    {
        // AC-010
        using var t = new TestFiles();
        var zipPath = Path.Combine(t.Dir, "evil.zip");
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(zip.CreateEntry("ok.txt").Open())) w.Write("fine");
            using (var w = new StreamWriter(zip.CreateEntry("../escaped.txt").Open())) w.Write("bad");
        }

        var dest = Path.Combine(t.Dir, "out");
        var ex = Assert.Throws<OrbException>(() => ZipAdapter.SafeExtract(zipPath, dest, new ArchiveLimits(), null, CancellationToken.None));
        Assert.Equal(OrbErrorCode.UnsafeArchiveEntry, ex.Error.Code);
        Assert.False(File.Exists(Path.Combine(t.Dir, "escaped.txt")));
        Assert.False(File.Exists(Path.Combine(dest, "ok.txt")));
    }

    [Fact]
    public void Extract_stops_at_the_expanded_size_limit()
    {
        using var t = new TestFiles();
        var zipPath = Path.Combine(t.Dir, "bomb.zip");
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        using (var s = zip.CreateEntry("zeros.bin", CompressionLevel.SmallestSize).Open())
        {
            s.Write(new byte[8 * 1024 * 1024]);
        }

        var limits = new ArchiveLimits(MaxTotalBytes: 1024 * 1024);
        var ex = Assert.Throws<OrbException>(() => ZipAdapter.SafeExtract(zipPath, Path.Combine(t.Dir, "out"), limits, null, CancellationToken.None));
        Assert.Equal(OrbErrorCode.ArchiveLimitExceeded, ex.Error.Code);
    }

    [Fact]
    public async Task Zip_job_writes_atomically_beside_the_source_and_keeps_the_source()
    {
        using var t = new TestFiles();
        var a = t.WriteText("a.txt", "alpha");
        var b = t.WriteText("b.txt", "beta");
        File.WriteAllText(Path.Combine(t.Dir, Path.GetFileName(t.Dir) + ".zip"), "existing"); // force a collision
        var before = File.ReadAllText(a);

        var settings = new OrbitSettings();
        var coordinator = new JobCoordinator([new ZipAdapter()], () => settings);
        var action = BuiltInActions.All.Single(x => x.Id == "archive-zip");
        var job = coordinator.Submit(action, [a, b], null).Single();

        await WaitAsync(job);
        Assert.Equal(JobStatus.Succeeded, job.Status);
        Assert.EndsWith(" (2).zip", job.OutputPath);
        Assert.Equal(before, File.ReadAllText(a));
        Assert.Empty(Directory.GetFiles(t.Dir, ".orbit-tmp-*"));
        using var zip = ZipFile.OpenRead(job.OutputPath!);
        Assert.Equal(2, zip.Entries.Count);
    }

    [Fact]
    public async Task Spoofed_file_fails_with_type_mismatch_and_no_output()
    {
        using var t = new TestFiles();
        var fake = t.Write("fake.zip", TestFiles.Png);
        var settings = new OrbitSettings();
        var coordinator = new JobCoordinator([new ZipAdapter()], () => settings);
        var action = BuiltInActions.All.Single(x => x.Id == "archive-extract");
        var job = coordinator.Submit(action, [fake], null).Single();

        await WaitAsync(job);
        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal(OrbErrorCode.TypeMismatch, job.Error!.Code);
        Assert.Single(Directory.GetFileSystemEntries(t.Dir));
    }

    [Fact]
    public async Task Missing_engine_fails_with_engine_missing()
    {
        using var t = new TestFiles();
        var png = t.Write("a.png", TestFiles.Png);
        var settings = new OrbitSettings();
        var locator = new EngineLocator(() => settings, toolsDir: Path.Combine(t.Dir, "no-tools"));
        var coordinator = new JobCoordinator([new MagickAdapter(locator.Resolve)], () => settings);
        var job = coordinator.Submit(BuiltInActions.All.Single(x => x.Id == "image-webp"), [png], null).Single();

        await WaitAsync(job);
        if (locator.IsAvailable(BuiltInActions.Magick)) return; // ImageMagick is installed on this machine
        Assert.Equal(OrbErrorCode.EngineMissing, job.Error!.Code);
    }

    [Fact]
    public void Redaction_hides_paths()
    {
        var text = PathRedactor.Redact(@"Failed on C:\Users\Jane Doe\Secret plan.docx today", [@"C:\Users\Jane Doe\Secret plan.docx"]);
        Assert.DoesNotContain("Jane", text);
        Assert.Contains("<path>.docx", text);
        Assert.DoesNotContain("Jane", PathRedactor.Redact(@"error opening D:\Private\Jane\x.png"));
    }

    private static async Task WaitAsync(Job job)
    {
        for (var i = 0; i < 200 && !job.IsFinished; i++) await Task.Delay(50);
        Assert.True(job.IsFinished, "Job did not finish in time");
    }
}
