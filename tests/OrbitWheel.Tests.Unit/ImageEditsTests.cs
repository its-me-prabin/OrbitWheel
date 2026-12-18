using OrbitWheel.Core;
using OrbitWheel.Engines;

namespace OrbitWheel.Tests.Unit;

/// <summary>Crop and Background: settings, editor geometry, layout and engine arguments.</summary>
public sealed class ImageEditsTests : IDisposable
{
    private readonly TestFiles _files = new();

    public void Dispose() => _files.Dispose();

    private static ActionDescriptor Find(string id) => BuiltInActions.All.Single(a => a.Id == id);

    private static void Inside(PixelRect r, double w, double h)
    {
        Assert.True(r.X >= -1e-9 && r.Y >= -1e-9, $"{r} starts outside");
        Assert.True(r.Right <= w + 1e-9 && r.Bottom <= h + 1e-9, $"{r} ends outside {w}x{h}");
    }

    // ---------- Crop settings ----------

    [Fact]
    public void Crop_round_trips_through_its_text_form()
    {
        var crop = new CropSpec(10, 20, 300, 200);
        Assert.Equal("10,20,300,200", crop.ToString());
        Assert.Equal(crop, CropSpec.Parse("10,20,300,200"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("10,20,300")]
    [InlineData("10,20,0,200")]
    [InlineData("-1,20,300,200")]
    [InlineData("10,20,300,200;del")]
    [InlineData("10,20,300x200,1")]
    [InlineData("1 0,20,300,200")]
    public void Crop_refuses_anything_but_four_whole_numbers(string? value)
    {
        var ex = Assert.Throws<OrbException>(() => CropSpec.Parse(value));
        Assert.Equal(OrbErrorCode.UnsupportedPair, ex.Error.Code);
    }

    [Fact]
    public void Crop_rounds_into_the_picture()
    {
        Assert.Equal(new CropSpec(0, 0, 100, 50), CropSpec.From(new PixelRect(-3, -0.4, 140, 70), 100, 50));
        Assert.Equal(new CropSpec(10, 5, 30, 21), CropSpec.From(new PixelRect(10.4, 4.6, 29.6, 20.5), 100, 50));
    }

    [Fact]
    public void Crop_reaches_imagemagick_after_the_photo_is_turned_upright()
    {
        var args = MagickAdapter.BuildArguments(Find("image-crop"), @"C:\p\IMG_1.heic", @"C:\p\out.jpg", "10,20,300,200").ToList();
        Assert.True(args.IndexOf("-auto-orient") < args.IndexOf("-crop"));
        Assert.Equal("300x200+10+20", args[args.IndexOf("-crop") + 1]);
        Assert.Contains("+repage", args);
        Assert.Contains(@"C:\p\IMG_1.heic[0]", args);
        Assert.Throws<OrbException>(() => MagickAdapter.BuildArguments(Find("image-crop"), @"C:\p\a.jpg", @"C:\p\out.jpg", "0,0,10"));
    }

    // ---------- Crop geometry ----------

    [Theory]
    [InlineData(1.0, 4000, 3000, 3000, 3000)]
    [InlineData(16 / 9.0, 4000, 3000, 4000, 2250)]
    [InlineData(9 / 16.0, 4000, 3000, 1687.5, 3000)]
    public void A_shape_fills_as_much_of_the_picture_as_it_can(double ratio, double w, double h, double ew, double eh)
    {
        var r = CropMath.Fit(ratio, w, h, w / 2, h / 2);
        Assert.Equal(ew, r.Width, 3);
        Assert.Equal(eh, r.Height, 3);
        Inside(r, w, h);
    }

    [Fact]
    public void A_shape_stays_near_where_the_frame_was_but_inside()
    {
        var r = CropMath.Fit(1, 4000, 3000, 3900, 100);
        Assert.Equal(1000, r.X, 3);
        Assert.Equal(0, r.Y, 3);
    }

    [Fact]
    public void Moving_the_frame_stops_at_the_edges()
    {
        var start = new PixelRect(100, 100, 200, 100);
        Assert.Equal(new PixelRect(800, 0, 200, 100), CropMath.Drag(start, CropHandle.Move, 5000, -5000, null, 1000, 500));
    }

    [Fact]
    public void Free_corner_drag_moves_only_that_corner_and_keeps_a_minimum_size()
    {
        var start = new PixelRect(100, 100, 200, 100);
        Assert.Equal(new PixelRect(100, 100, 250, 140), CropMath.Drag(start, CropHandle.SE, 50, 40, null, 1000, 500));
        var tiny = CropMath.Drag(start, CropHandle.NW, 1000, 1000, null, 1000, 500);
        Assert.Equal(16, tiny.Width, 3);
        Assert.Equal(16, tiny.Height, 3);
        Assert.Equal(300, tiny.Right, 3);
    }

    [Theory]
    [InlineData(CropHandle.SE, 120, 10)]
    [InlineData(CropHandle.NW, -60, -300)]
    [InlineData(CropHandle.NE, 900, 900)]
    [InlineData(CropHandle.E, 80, 0)]
    [InlineData(CropHandle.W, -2000, 0)]
    [InlineData(CropHandle.N, 0, -45)]
    [InlineData(CropHandle.S, 0, 5000)]
    public void Locked_shape_holds_its_ratio_and_stays_inside(CropHandle handle, double dx, double dy)
    {
        var start = new PixelRect(300, 150, 160, 90);
        var r = CropMath.Drag(start, handle, dx, dy, 16 / 9.0, 1000, 500);
        Assert.Equal(16 / 9.0, r.Width / r.Height, 6);
        Inside(r, 1000, 500);
        Assert.True(r.Width >= 16 && r.Height >= 9);
    }

    [Fact]
    public void Locked_corner_drag_keeps_the_opposite_corner_fixed()
    {
        var start = new PixelRect(300, 150, 160, 90);
        var r = CropMath.Drag(start, CropHandle.SE, 160, 0, 16 / 9.0, 1000, 500);
        Assert.Equal((300.0, 150.0), (r.X, r.Y));
        Assert.Equal(320, r.Width, 6);
    }

    [Fact]
    public void Typed_size_resizes_around_the_middle_inside_the_picture()
    {
        var r = CropMath.Resize(new PixelRect(900, 400, 100, 100), 300, 200, 1000, 500);
        Assert.Equal(new PixelRect(700, 300, 300, 200), r);
    }

    // ---------- Background settings ----------

    [Fact]
    public void Background_round_trips_and_fills_gaps_with_defaults()
    {
        var spec = new BackgroundSpec("ocean", 12, 5, 70, "1:1");
        Assert.Equal("bg=ocean;pad=12;r=5;sh=70;ar=1:1", spec.ToString());
        Assert.Equal(spec, BackgroundSpec.Parse(spec.ToString()));
        Assert.Equal(BackgroundSpec.Default with { Background = "white" }, BackgroundSpec.Parse("bg=white"));
        Assert.Equal(BackgroundSpec.Default, BackgroundSpec.Parse(null));
    }

    [Theory]
    [InlineData("bg=rainbow")]
    [InlineData("pad=26")]
    [InlineData("r=-1")]
    [InlineData("sh=101")]
    [InlineData("ar=2:1")]
    [InlineData("pad")]
    [InlineData("font=evil")]
    [InlineData("pad=1e3")]
    public void Background_refuses_unknown_or_out_of_range_settings(string value)
    {
        var ex = Assert.Throws<OrbException>(() => BackgroundSpec.Parse(value));
        Assert.Equal(OrbErrorCode.UnsupportedPair, ex.Error.Code);
    }

    [Fact]
    public void Every_style_is_drawable()
    {
        Assert.Equal(BackgroundSpec.Styles.Count, BackgroundSpec.Styles.Select(s => s.Id).Distinct().Count());
        foreach (var s in BackgroundSpec.Styles)
        {
            var colors = s.Kind switch { BackgroundKind.Gradient => 2, BackgroundKind.Solid => 1, _ => 0 };
            Assert.True(s.Colors.Length >= colors, s.Id);
            Assert.All(s.Colors, c => Assert.Matches("^#[0-9A-F]{6}$", c));
        }
    }

    [Fact]
    public void Padding_is_a_share_of_the_longer_side_and_the_picture_is_centered()
    {
        var l = new BackgroundSpec("white", 10, 0, 0, "auto").Layout(1000, 500);
        Assert.Equal((1200, 700), (l.Width, l.Height));
        Assert.Equal((100.0, 100.0, 1000.0, 500.0), (l.ImageX, l.ImageY, l.ImageWidth, l.ImageHeight));
    }

    [Theory]
    [InlineData("1:1", 1200, 1200)]
    [InlineData("16:9", 1244, 700)]
    [InlineData("4:5", 1200, 1500)]
    [InlineData("9:16", 1200, 2133)]
    public void A_shape_adds_room_rather_than_cutting_the_picture(string ratio, int w, int h)
    {
        var l = new BackgroundSpec("white", 10, 0, 0, ratio).Layout(1000, 500);
        Assert.Equal((w, h), (l.Width, l.Height));
        Assert.Equal(1000, l.ImageWidth, 3);
        Assert.True(l.ImageX >= 100 - 1e-9 && l.ImageY >= 100 - 1e-9);
    }

    [Fact]
    public void Layout_is_the_same_picture_at_any_scale()
    {
        var spec = new BackgroundSpec("blur", 8, 4, 40, "4:5");
        var big = spec.Layout(4000, 3000);
        var small = spec.Layout(800, 600);
        Assert.Equal(big.Width / (double)big.Height, small.Width / (double)small.Height, 2);
        Assert.Equal(big.CornerRadius / big.ImageWidth, small.CornerRadius / small.ImageWidth, 6);
        Assert.Equal(big.ShadowBlur / big.ImageWidth, small.ShadowBlur / small.ImageWidth, 6);
    }

    [Fact]
    public void Huge_results_are_scaled_down_to_the_limit()
    {
        var l = new BackgroundSpec("white", 25, 0, 0, "auto").Layout(8000, 6000);
        Assert.Equal(BackgroundSpec.MaxOutputSide, l.Width);
        Assert.True(l.ImageWidth < 8000);
        Assert.Equal(l.ImageWidth / 8000, l.ImageHeight / 6000, 6);
    }

    [Fact]
    public void Background_runs_magick_first_then_the_composer()
    {
        var spec = BackgroundSpec.Parse("bg=night;pad=5");
        Assert.Equal(["--compose-background", spec.ToString(), @"C:\w\in.png", @"C:\o\out.png"], ComposeAdapter.BuildArguments(spec, @"C:\w\in.png", @"C:\o\out.png"));
        var upright = MagickAdapter.UprightPngArguments(@"C:\p\IMG_1.heic", @"C:\w\in.png", 900).ToList();
        Assert.Contains(@"C:\p\IMG_1.heic[0]", upright);
        Assert.Contains("-auto-orient", upright);
        Assert.Equal("png32:C:\\w\\in.png", upright[^1]);
        Assert.Equal("900x900>", upright[upright.IndexOf("-resize") + 1]);
        Assert.Equal("-limit", upright[0]);
    }

    [Theory]
    [InlineData("4032 3024", 4032, 3024)]
    [InlineData(" 10 20 ", 10, 20)]
    public void Picture_size_is_read_from_imagemagick(string line, int w, int h)
    {
        Assert.Equal((w, h), MagickAdapter.ParseSize(line));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0 10")]
    [InlineData("big")]
    public void A_missing_size_is_an_engine_failure(string? line)
    {
        Assert.Throws<OrbException>(() => MagickAdapter.ParseSize(line));
    }

    // ---------- Wheel ----------

    [Fact]
    public void Crop_is_offered_for_one_picture_only()
    {
        var catalog = ActionCatalog.CreateDefault(_ => true);
        var one = new[] { FileClassifier.Identify(_files.Write("a.jpg", TestFiles.Jpeg)) };
        var two = new[] { one[0], FileClassifier.Identify(_files.Write("b.png", TestFiles.Png)) };
        Assert.Contains("image-crop", catalog.Resolve(one, WheelKind.FileTools).Actions.Select(a => a.Id));
        Assert.DoesNotContain("image-crop", catalog.Resolve(two, WheelKind.FileTools).Actions.Select(a => a.Id));
        Assert.Contains("create-background", catalog.Resolve(two, WheelKind.Create).Actions.Select(a => a.Id));
    }

    [Fact]
    public void Editors_are_declared_and_results_are_named()
    {
        Assert.Equal(ActionEditor.Crop, Find("image-crop").Editor);
        Assert.Equal(ActionEditor.Background, Find("create-background").Editor);
        Assert.Equal(BuiltInActions.Compose, Find("create-background").EngineId);
        Assert.Equal("IMG_1 (cropped).jpg", OutputNaming.FileName(@"C:\p\IMG_1.heic", Find("image-crop")));
        Assert.Equal("shot (cropped).png", OutputNaming.FileName(@"C:\p\shot.png", Find("image-crop")));
    }
}
