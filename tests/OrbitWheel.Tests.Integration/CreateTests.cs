using System.Globalization;
using OrbitWheel.Core;
using OrbitWheel.Engines;
using Xunit.Abstractions;

namespace OrbitWheel.Tests.Integration;

/// <summary>Every Create wheel action, run through the job coordinator with the real engines.</summary>
[Collection("engines")]
public sealed class CreateTests(EngineFixture f, ITestOutputHelper output)
{
    private bool Need(params string[] engines)
    {
        foreach (var e in engines)
        {
            if (f.Has(e)) continue;
            output.WriteLine($"SKIPPED: {e} is not installed in {f.ToolsDir}");
            return false;
        }

        return true;
    }

    private string Identify(string path, string format = "%wx%h %m") =>
        f.Tool(BuiltInActions.Magick, "identify", "-format", format, path);

    private string Probe(string path, string entries) =>
        f.ToolExe(f.Ffprobe, "-v", "error", "-show_entries", entries, "-of", "csv=p=0", path);

    private double Seconds(string path) => double.Parse(Probe(path, "format=duration"), CultureInfo.InvariantCulture);

    private int Frames(string path) => Identify(path, "%n\n").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).First();

    // ---------- Video ----------

    [Fact]
    public async Task Gif_is_animated_and_sized_by_the_preset()
    {
        if (!Need(BuiltInActions.Ffmpeg, BuiltInActions.Magick)) return;
        var job = await f.RunAsync("create-gif", [f.Clip!], "320");
        EngineFixture.AssertSucceeded(job);
        Assert.EndsWith("phone clip.gif", job.OutputPath);
        Assert.StartsWith("320x240 GIF", Identify(job.OutputPath!));
        Assert.True(Frames(job.OutputPath!) > 10, "a 2 s clip at 12 fps should give about 24 frames");
    }

    [Fact]
    public async Task Sticker_is_an_animated_webp_within_512_px()
    {
        if (!Need(BuiltInActions.Ffmpeg, BuiltInActions.Magick)) return;
        var job = await f.RunAsync("create-sticker", [f.Clip!]);
        EngineFixture.AssertSucceeded(job);
        Assert.EndsWith("(sticker).webp", job.OutputPath);
        var first = Identify(job.OutputPath! + "[0]").Split(' ');
        Assert.Equal("WEBP", first[1]);
        var size = first[0].Split('x').Select(int.Parse).ToArray();
        Assert.True(size.Max() <= 512);
        Assert.True(Frames(job.OutputPath!) > 10);
    }

    [Fact]
    public async Task Boomerang_plays_two_seconds_forwards_and_back_three_times()
    {
        if (!Need(BuiltInActions.Ffmpeg)) return;
        var job = await f.RunAsync("create-boomerang", [f.Clip!]);
        EngineFixture.AssertSucceeded(job);
        Assert.InRange(Seconds(job.OutputPath!), 11.5, 12.5);
        Assert.Equal("video", Probe(job.OutputPath!, "stream=codec_type"));
    }

    [Fact]
    public async Task Contact_sheet_is_one_picture_of_a_frame_grid()
    {
        if (!Need(BuiltInActions.Ffmpeg, BuiltInActions.Magick)) return;
        var job = await f.RunAsync("create-contact-sheet", [f.LongClip!], "3");
        EngineFixture.AssertSucceeded(job);
        var parts = Identify(job.OutputPath!).Split(' ', 'x');
        Assert.Equal("PNG", parts[2]);
        // 3 tiles of 320 px plus padding and margins.
        Assert.InRange(int.Parse(parts[0]), 3 * 320, 3 * 320 + 60);
    }

    [Fact]
    public async Task Waveform_picture_from_audio_and_from_a_video_soundtrack()
    {
        if (!Need(BuiltInActions.Ffmpeg, BuiltInActions.Magick)) return;
        var audio = await f.RunAsync("create-waveform", [f.Tone!]);
        EngineFixture.AssertSucceeded(audio);
        Assert.Equal("1920x400 PNG", Identify(audio.OutputPath!));

        var video = await f.RunAsync("create-video-waveform", [f.Clip!]);
        EngineFixture.AssertSucceeded(video);
        Assert.Equal("1920x400 PNG", Identify(video.OutputPath!));
    }

    [Fact]
    public async Task Waveform_video_keeps_the_sound()
    {
        if (!Need(BuiltInActions.Ffmpeg)) return;
        var job = await f.RunAsync("create-wave-video", [f.Tone!]);
        EngineFixture.AssertSucceeded(job);
        var streams = Probe(job.OutputPath!, "stream=codec_type");
        Assert.Contains("video", streams);
        Assert.Contains("audio", streams);
        Assert.Equal("1280,720", Probe(job.OutputPath!, "stream=width,height").Split('\n')[0].Trim());
    }

    // ---------- Photos ----------

    [Fact]
    public async Task Slideshow_lasts_the_chosen_time_per_photo_in_1080p()
    {
        if (!Need(BuiltInActions.Ffmpeg)) return;
        var job = await f.RunAsync("create-slideshow", [f.Photo!, f.Jpeg!, f.Photo!], "2");
        EngineFixture.AssertSucceeded(job);
        Assert.InRange(Seconds(job.OutputPath!), 5.8, 6.3);
        Assert.Equal("1920,1080", Probe(job.OutputPath!, "stream=width,height").Trim());
    }

    [Fact]
    public async Task Collage_tiles_photos_in_a_square_grid()
    {
        if (!Need(BuiltInActions.Magick)) return;
        var job = await f.RunAsync("create-collage", [f.Photo!, f.Jpeg!, f.Photo!, f.Jpeg!]);
        EngineFixture.AssertSucceeded(job);
        Assert.Equal("1000x1000 JPEG", Identify(job.OutputPath!)); // 2 x (480 + 2 x 10)
    }

    [Fact]
    public async Task Black_and_white_is_grayscale_and_keeps_the_size()
    {
        if (!Need(BuiltInActions.Magick)) return;
        var job = await f.RunAsync("create-bw", [f.Jpeg!]);
        EngineFixture.AssertSucceeded(job);
        Assert.Equal("400x300 gray", Identify(job.OutputPath!, "%wx%h %[colorspace]").Replace("Gray", "gray"));
    }

    [Fact]
    public async Task Vintage_keeps_the_size()
    {
        if (!Need(BuiltInActions.Magick)) return;
        var job = await f.RunAsync("create-vintage", [f.Jpeg!]);
        EngineFixture.AssertSucceeded(job);
        Assert.Equal("400x300 JPEG", Identify(job.OutputPath!));
    }

    [Fact]
    public async Task Polaroid_is_a_transparent_png_larger_than_the_photo()
    {
        if (!Need(BuiltInActions.Magick)) return;
        var job = await f.RunAsync("create-polaroid", [f.Jpeg!]);
        EngineFixture.AssertSucceeded(job);
        var info = Identify(job.OutputPath!, "%w %h %m %[opaque]").Split(' ');
        Assert.Equal("PNG", info[2]);
        Assert.Equal("False", info[3], ignoreCase: true);
        Assert.True(int.Parse(info[0]) > 400 && int.Parse(info[1]) > 300);
    }

    // ---------- Crop and Background (the editors fill in these settings) ----------

    [Fact]
    public async Task Crop_keeps_exactly_the_chosen_pixels()
    {
        if (!Need(BuiltInActions.Magick)) return;
        var job = await f.RunAsync("image-crop", [f.Jpeg!], "40,30,200,100");
        EngineFixture.AssertSucceeded(job);
        Assert.EndsWith("camera (cropped).jpg", job.OutputPath);
        Assert.Equal("200x100 JPEG +0+0", Identify(job.OutputPath!, "%wx%h %m %X%Y"));
    }

    [Fact]
    public async Task Crop_of_a_heic_photo_saves_jpg()
    {
        if (!Need(BuiltInActions.Magick) || f.HeicSample is null) return;
        var heic = Path.Combine(f.Dir, "IMG_0051.heic");
        File.Copy(f.HeicSample, heic, overwrite: true);
        var job = await f.RunAsync("image-crop", [heic], "100,100,640,480");
        EngineFixture.AssertSucceeded(job);
        Assert.Equal("640x480 JPEG", Identify(job.OutputPath!));
    }

    [Fact]
    public async Task Background_matches_the_layout_and_is_opaque()
    {
        if (!Need(BuiltInActions.Magick, BuiltInActions.Compose)) return;
        var spec = new BackgroundSpec("ocean", 10, 4, 60, "1:1");
        var job = await f.RunAsync("create-background", [f.Jpeg!], spec.ToString());
        EngineFixture.AssertSucceeded(job);
        Assert.EndsWith("camera (background).png", job.OutputPath);
        var layout = spec.Layout(400, 300);
        Assert.Equal($"{layout.Width}x{layout.Height} PNG True", Identify(job.OutputPath!, "%wx%h %m %[opaque]"));
    }

    [Fact]
    public async Task Transparent_background_keeps_alpha_and_heic_works()
    {
        if (!Need(BuiltInActions.Magick, BuiltInActions.Compose) || f.HeicSample is null) return;
        var heic = Path.Combine(f.Dir, "IMG_0052.heic");
        File.Copy(f.HeicSample, heic, overwrite: true);
        var job = await f.RunAsync("create-background", [heic], "bg=none;pad=6;r=4;sh=40;ar=auto");
        EngineFixture.AssertSucceeded(job);
        Assert.EndsWith("IMG_0052 (background).png", job.OutputPath);
        var layout = BackgroundSpec.Parse("bg=none;pad=6;r=4;sh=40;ar=auto").Layout(1280, 854);
        Assert.Equal($"{layout.Width}x{layout.Height} False", Identify(job.OutputPath!, "%wx%h %[opaque]"));
        // A corner of the canvas is fully transparent; the middle of the picture is solid.
        Assert.Equal("0", Identify(job.OutputPath! + "[1x1+0+0]", "%[fx:round(a*255)]"));
        Assert.Equal("255", Identify(job.OutputPath! + $"[1x1+{layout.Width / 2}+{layout.Height / 2}]", "%[fx:round(a*255)]"));
    }

    [Fact]
    public async Task Background_refuses_tampered_settings_before_running_anything()
    {
        if (!Need(BuiltInActions.Magick, BuiltInActions.Compose)) return;
        var job = await f.RunAsync("create-background", [f.Jpeg!], "bg=none;pad=99");
        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal(OrbErrorCode.UnsupportedPair, job.Error!.Code);
    }

    [Fact]
    public async Task Palette_shows_the_chosen_number_of_colors_dark_to_light()
    {
        if (!Need(BuiltInActions.Magick)) return;
        var job = await f.RunAsync("create-palette", [f.Jpeg!], "4");
        EngineFixture.AssertSucceeded(job);
        Assert.Equal("832x282 PNG", Identify(job.OutputPath!)); // 4 swatches of 200 px plus a 16 px border
    }

    [Fact]
    public async Task Icon_set_has_every_size()
    {
        if (!Need(BuiltInActions.Magick)) return;
        var job = await f.RunAsync("create-icons", [f.Photo!]);
        EngineFixture.AssertSucceeded(job);
        Assert.True(Directory.Exists(job.OutputPath));
        var files = Directory.GetFiles(job.OutputPath!).Select(p => Path.GetFileName(p)).Order().ToArray();
        Assert.Equal(["app.ico", "apple-touch-icon.png", "favicon.ico", "icon-192.png", "icon-512.png"], files);
        Assert.Equal("256 128 64 48 32 16", Identify(Path.Combine(job.OutputPath!, "app.ico"), "%w ").Trim());
        Assert.Equal("512x512 PNG", Identify(Path.Combine(job.OutputPath!, "icon-512.png")));
    }

    [Fact]
    public async Task Heic_photo_effects_save_jpg()
    {
        if (!Need(BuiltInActions.Magick) || f.HeicSample is null) return;
        var heic = Path.Combine(f.Dir, "IMG_0050.heic");
        File.Copy(f.HeicSample, heic, overwrite: true);
        var job = await f.RunAsync("create-vintage", [heic]);
        EngineFixture.AssertSucceeded(job);
        Assert.Equal("1280x854 JPEG", Identify(job.OutputPath!));
    }
}
