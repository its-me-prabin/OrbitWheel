using OrbitWheel.Core;
using OrbitWheel.Engines;

namespace OrbitWheel.Tests.Unit;

public class AdapterArgumentTests
{
    private static ActionDescriptor Find(string id) => BuiltInActions.All.Single(a => a.Id == id);

    private const string Nasty = @"C:\in\a & b; ""quoted"" %PATH% -rf.png";

    [Fact]
    public void Paths_with_shell_metacharacters_stay_single_arguments()
    {
        // AC-012: arguments are passed as a list, so a file name can't inject options or commands.
        var args = MagickAdapter.BuildArguments(Find("image-webp"), Nasty, @"C:\out\x.webp", null);
        Assert.Contains(Nasty, args);
        Assert.Equal(@"C:\out\x.webp", args[^1]);
    }

    [Fact]
    public void Magick_resize_rejects_option_like_geometry()
    {
        var ex = Assert.Throws<OrbException>(() => MagickAdapter.BuildArguments(Find("image-resize"), @"C:\a.png", @"C:\b.png", "-write evil"));
        Assert.Equal(OrbErrorCode.UnsupportedPair, ex.Error.Code);
        Assert.Contains("50%", MagickAdapter.BuildArguments(Find("image-resize"), @"C:\a.png", @"C:\b.png", "50%"));
    }

    [Fact]
    public void Magick_flattens_transparency_for_jpg()
    {
        var args = MagickAdapter.BuildArguments(Find("image-jpg"), @"C:\a.png", @"C:\b.jpg", null);
        Assert.Contains("remove", args);
    }

    [Fact]
    public void Ffmpeg_prefers_media_foundation_h264()
    {
        var encoders = new HashSet<string> { "h264_mf", "libx264", "aac" };
        var args = FfmpegAdapter.BuildArguments(Find("video-mp4"), @"C:\a.mov", @"C:\b.mp4", null, encoders);
        Assert.Contains("h264_mf", args);
        Assert.DoesNotContain("libx264", args);
        Assert.Contains("-n", args); // never overwrite
    }

    [Fact]
    public void Ffmpeg_without_h264_encoder_fails_with_clear_error()
    {
        var ex = Assert.Throws<OrbException>(() => FfmpegAdapter.BuildArguments(Find("video-mp4"), @"C:\a.mov", @"C:\b.mp4", null, new HashSet<string>()));
        Assert.Equal(OrbErrorCode.EngineFailed, ex.Error.Code);
    }

    [Fact]
    public void Pandoc_runs_sandboxed_and_ends_options_before_input()
    {
        var args = PandocAdapter.BuildArguments(@"C:\a.md", @"C:\b.html");
        Assert.Equal("--sandbox", args[0]);
        Assert.Equal("--", args[^2]);
        Assert.Equal(@"C:\a.md", args[^1]);
    }

    [Theory]
    [InlineData("1-3,5", true)]
    [InlineData("2-z", true)]
    [InlineData("1", true)]
    [InlineData("1;del", false)]
    [InlineData("--empty", false)]
    public void Qpdf_page_ranges_are_validated(string range, bool ok)
    {
        var action = Find("pdf-extract");
        if (ok)
        {
            Assert.Contains(range, QpdfAdapter.BuildArguments(action, [@"C:\a.pdf"], @"C:\b.pdf", null, range));
        }
        else
        {
            Assert.Throws<OrbException>(() => QpdfAdapter.BuildArguments(action, [@"C:\a.pdf"], @"C:\b.pdf", null, range));
        }
    }

    [Fact]
    public void Soffice_uses_a_private_profile()
    {
        var args = SofficeAdapter.BuildArguments(Find("doc-pdf"), @"C:\a.docx", @"C:\out", @"C:\profile");
        Assert.Contains(args, a => a.StartsWith("-env:UserInstallation=file:///", StringComparison.Ordinal));
        Assert.Contains("--headless", args);
    }
}
