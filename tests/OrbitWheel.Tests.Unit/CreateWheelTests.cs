using OrbitWheel.Core;
using OrbitWheel.Engines;

namespace OrbitWheel.Tests.Unit;

/// <summary>The Create wheel: which actions appear, how results are named, and the engine arguments.</summary>
public sealed class CreateWheelTests : IDisposable
{
    private readonly TestFiles _files = new();

    private static ActionDescriptor Find(string id) => BuiltInActions.All.Single(a => a.Id == id);

    private static readonly HashSet<string> AllEncoders = ["h264_mf", "libwebp_anim", "libmp3lame", "libvpx-vp9", "libopus"];

    public void Dispose() => _files.Dispose();

    private List<string> CreateWheel(params (string Name, byte[] Content)[] files)
    {
        var ids = files.Select(f => FileClassifier.Identify(_files.Write(f.Name, f.Content))).ToList();
        return ActionCatalog.CreateDefault(_ => true).Resolve(ids, WheelKind.Create).Actions.Select(a => a.Id).ToList();
    }

    [Fact]
    public void Tapping_cycles_through_four_wheels_and_back()
    {
        var order = new List<WheelKind> { WheelKind.Conversion };
        for (var i = 0; i < 4; i++) order.Add(order[^1].Next());
        Assert.Equal([WheelKind.Conversion, WheelKind.FileTools, WheelKind.Create, WheelKind.Actions, WheelKind.Conversion], order);
        Assert.Equal("Create", WheelKind.Create.DisplayName());
    }

    [Fact]
    public void A_photo_gets_effects_palette_and_icons()
    {
        Assert.Equal(["create-bw", "create-vintage", "create-polaroid", "create-background", "create-palette", "create-icons"],
            CreateWheel(("photo.jpg", TestFiles.Jpeg)));
    }

    [Fact]
    public void Two_photos_add_collage_and_slideshow_and_fit_on_one_page()
    {
        var actions = CreateWheel(("a.jpg", TestFiles.Jpeg), ("b.png", TestFiles.Png));
        Assert.Equal(["create-collage", "create-slideshow", "create-bw", "create-vintage", "create-polaroid", "create-background", "create-palette", "create-icons"], actions);
        Assert.True(actions.Count <= 8);
    }

    [Fact]
    public void A_video_gets_gif_sticker_boomerang_contact_sheet_and_waveform()
    {
        Assert.Equal(["create-gif", "create-sticker", "create-boomerang", "create-contact-sheet", "create-video-waveform"],
            CreateWheel(("clip.mp4", TestFiles.Mp4)));
    }

    [Fact]
    public void Slideshow_is_not_offered_for_heic_because_ffmpeg_cannot_read_it()
    {
        byte[] heic = [0, 0, 0, 0x18, 0x66, 0x74, 0x79, 0x70, 0x68, 0x65, 0x69, 0x63, 0, 0, 0, 0];
        var actions = CreateWheel(("a.heic", heic), ("b.jpg", TestFiles.Jpeg));
        Assert.Contains("create-collage", actions);
        Assert.DoesNotContain("create-slideshow", actions);
    }

    [Theory]
    [InlineData(@"C:\v\clip.mp4", "create-gif", "clip.gif")]
    [InlineData(@"C:\v\clip.mp4", "create-sticker", "clip (sticker).webp")]
    [InlineData(@"C:\v\clip.mp4", "create-boomerang", "clip (boomerang).mp4")]
    [InlineData(@"C:\v\clip.mp4", "create-contact-sheet", "clip (contact sheet).png")]
    [InlineData(@"C:\p\photo.jpg", "create-bw", "photo (black and white).jpg")]
    [InlineData(@"C:\p\IMG_1.heic", "create-vintage", "IMG_1 (vintage).jpg")]
    [InlineData(@"C:\p\photo.jpg", "create-polaroid", "photo (polaroid).png")]
    [InlineData(@"C:\p\shot.png", "create-background", "shot (background).png")]
    [InlineData(@"C:\p\photo.jpg", "create-palette", "photo (palette).png")]
    [InlineData(@"C:\a\song.mp3", "create-wave-video", "song (waveform video).mp4")]
    public void Create_results_are_named_after_the_file(string source, string action, string expected)
    {
        Assert.Equal(expected, OutputNaming.FileName(source, Find(action)));
    }

    [Fact]
    public void Icon_set_goes_into_a_folder_and_collage_is_named_after_the_first_photo()
    {
        Assert.Equal("logo (icons)", OutputNaming.FolderName(@"C:\p\logo.png", Find("create-icons")));
        Assert.Equal("a (collage).jpg", OutputNaming.CombinedFileName([@"C:\p\a.jpg", @"C:\p\b.jpg"], Find("create-collage")));
    }

    [Theory]
    [InlineData("320", "scale=320:-2")]
    [InlineData(null, "scale=480:-2")]
    [InlineData("99999", "scale=480:-2")]
    [InlineData("480,evil", "scale=480:-2")]
    public void Gif_reads_only_the_first_30_seconds_and_bounds_the_width(string? preset, string scale)
    {
        var args = FfmpegAdapter.BuildArguments(Find("create-gif"), [@"C:\v\clip.mp4"], @"C:\v\out.gif", preset, AllEncoders, null).ToList();
        var t = args.IndexOf("-t");
        Assert.True(t >= 0 && args[t + 1] == "30" && t < args.IndexOf("-i"));
        Assert.Contains(args, a => a.StartsWith("fps=12," + scale, StringComparison.Ordinal) && a.Contains("palettegen") && a.Contains("paletteuse"));
        Assert.Equal(@"C:\v\out.gif", args[^1]);
    }

    [Fact]
    public void Sticker_needs_the_animated_webp_encoder()
    {
        var args = FfmpegAdapter.BuildArguments(Find("create-sticker"), [@"C:\v\clip.mp4"], @"C:\v\out.webp", null, AllEncoders, null);
        Assert.Contains("libwebp_anim", args);
        var ex = Assert.Throws<OrbException>(() => FfmpegAdapter.BuildArguments(Find("create-sticker"), [@"C:\v\clip.mp4"], @"C:\v\out.webp", null, new HashSet<string> { "h264_mf" }, null));
        Assert.Equal(OrbErrorCode.EngineFailed, ex.Error.Code);
    }

    [Theory]
    [InlineData(160.0, "4", "fps=1/10,scale=320:-2,tile=4x4")]
    [InlineData(90.0, "3", "fps=1/10,scale=320:-2,tile=3x3")]
    [InlineData(null, "4", "fps=1/3.75,scale=320:-2,tile=4x4")]
    public void Contact_sheet_spreads_frames_over_the_whole_video(double? seconds, string preset, string expected)
    {
        var args = FfmpegAdapter.BuildArguments(Find("create-contact-sheet"), [@"C:\v\clip.mp4"], @"C:\v\out.png", preset, AllEncoders, seconds);
        Assert.Contains(args, a => a.StartsWith(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Slideshow_takes_every_photo_as_an_input_and_concatenates_them()
    {
        string[] photos = [@"C:\p\1.jpg", @"C:\p\2.png", @"C:\p\3.webp"];
        var args = FfmpegAdapter.BuildArguments(Find("create-slideshow"), photos, @"C:\p\out.mp4", "2", AllEncoders, null).ToList();
        Assert.Equal(3, args.Count(a => a == "-i"));
        Assert.All(photos, p => Assert.Contains(p, args));
        var graph = args[args.IndexOf("-filter_complex") + 1];
        Assert.Contains("concat=n=3:v=1:a=0", graph);
        Assert.Contains("d=60:", graph); // 2 s at 30 fps
        Assert.Contains("h264_mf", args);
    }

    [Fact]
    public void Collage_grid_is_as_square_as_possible()
    {
        var five = MagickAdapter.CollageArguments(["a.jpg", "b.jpg", "c.jpg", "d.jpg", "e.jpg"], "out.jpg");
        Assert.Equal("montage", five[0]);
        Assert.Contains("3x", five);
        Assert.Contains("a.jpg[0]", five);
        Assert.Contains("2x", MagickAdapter.CollageArguments(["a.jpg", "b.jpg"], "out.jpg"));
    }

    [Fact]
    public void Palette_labels_each_swatch_with_its_hex_code()
    {
        var args = MagickAdapter.PaletteSwatchArguments(["#112233", "#AABBCC"], "out.png");
        Assert.Equal(2, args.Count(a => a == "-annotate"));
        Assert.Contains("#112233", args);
        Assert.Equal("out.png", args[^1]);
    }

    [Fact]
    public void Icons_are_padded_not_cropped_and_ico_files_hold_several_sizes()
    {
        var ico = MagickAdapter.IconArguments("logo.png", "app.ico", 256, "256,128,64,48,32,16");
        Assert.Contains("icon:auto-resize=256,128,64,48,32,16", ico);
        Assert.Contains("none", ico);
        Assert.Contains("-extent", ico);
        Assert.Equal(5, MagickAdapter.IconSetFiles.Length);
    }

    [Fact]
    public void Photo_effects_keep_the_security_limits()
    {
        foreach (var id in new[] { "create-bw", "create-vintage", "create-polaroid" })
        {
            var args = MagickAdapter.BuildArguments(Find(id), @"C:\p\a.jpg", @"C:\p\out.png", null);
            Assert.Equal("-limit", args[0]);
            Assert.Contains("area", args);
            Assert.Equal(@"C:\p\out.png", args[^1]);
        }
    }
}
