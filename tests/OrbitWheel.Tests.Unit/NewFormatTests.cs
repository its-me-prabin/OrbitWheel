using OrbitWheel.Core;
using OrbitWheel.Engines;

namespace OrbitWheel.Tests.Unit;

/// <summary>HEIC photos, PowerPoint files and PDF conversion.</summary>
public sealed class NewFormatTests : IDisposable
{
    // ISO-BMFF "ftyp" boxes with the brands real files use.
    private static readonly byte[] Heic = [0, 0, 0, 0x18, 0x66, 0x74, 0x79, 0x70, 0x68, 0x65, 0x69, 0x63, 0, 0, 0, 0];
    private static readonly byte[] HeifMif1 = [0, 0, 0, 0x18, 0x66, 0x74, 0x79, 0x70, 0x6D, 0x69, 0x66, 0x31, 0, 0, 0, 0];

    private readonly TestFiles _files = new();

    private static ActionDescriptor Find(string id) => BuiltInActions.All.Single(a => a.Id == id);

    public void Dispose() => _files.Dispose();

    [Fact]
    public void Heic_and_heif_photos_are_trusted_images()
    {
        var heic = FileClassifier.Identify(_files.Write("IMG_0001.HEIC", Heic));
        Assert.Equal(FileCategory.Image, heic.Category);
        Assert.True(heic.IsTrusted);

        var heif = FileClassifier.Identify(_files.Write("photo.heif", HeifMif1));
        Assert.True(heif.IsTrusted);
    }

    [Fact]
    public void A_video_renamed_to_heic_and_a_heic_renamed_to_mp4_are_rejected()
    {
        Assert.False(FileClassifier.Identify(_files.Write("fake.heic", TestFiles.Mp4)).IsTrusted);
        Assert.False(FileClassifier.Identify(_files.Write("fake.mp4", Heic)).IsTrusted);
    }

    [Fact]
    public void Heic_converts_to_every_image_format_but_compress_is_not_offered()
    {
        var heic = FileClassifier.Identify(_files.Write("IMG_0001.heic", Heic));
        var convert = BuiltInActions.All.Where(a => a.Wheel == WheelKind.Conversion && a.Accepts(heic) && !a.IsNoOpFor(heic)).Select(a => a.Id).ToList();
        Assert.Equal(["image-png", "image-jpg", "image-webp", "image-gif", "image-bmp", "image-tiff"], convert);
        Assert.False(Find("image-compress").Accepts(heic));
    }

    [Fact]
    public void Same_format_tools_on_heic_save_jpg_because_heic_cannot_be_written()
    {
        Assert.Equal("IMG_0001 (rotated).jpg", OutputNaming.FileName(@"C:\p\IMG_0001.heic", Find("image-rotate")));
        Assert.Equal("IMG_0001 (resized).jpg", OutputNaming.FileName(@"C:\p\IMG_0001.HEIF", Find("image-resize")));
        Assert.Equal("IMG_0001.png", OutputNaming.FileName(@"C:\p\IMG_0001.heic", Find("image-png")));
        Assert.Equal("photo (rotated).png", OutputNaming.FileName(@"C:\p\photo.png", Find("image-rotate")));
    }

    [Fact]
    public void Heic_keeps_only_the_first_image_of_a_burst()
    {
        var args = MagickAdapter.BuildArguments(Find("image-jpg"), @"C:\p\IMG.heic", @"C:\p\IMG.jpg", null);
        Assert.Contains(@"C:\p\IMG.heic[0]", args);
    }

    [Theory]
    [InlineData("deck.pptx", TestFilesKind.Zip)]
    [InlineData("deck.odp", TestFilesKind.Zip)]
    [InlineData("deck.ppt", TestFilesKind.Ole)]
    public void Presentations_are_recognized(string name, TestFilesKind kind)
    {
        byte[] content = kind == TestFilesKind.Zip ? TestFiles.Zip : [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
        var id = FileClassifier.Identify(_files.Write(name, content));
        Assert.Equal(FileCategory.Presentation, id.Category);
        Assert.True(id.IsTrusted);
    }

    [Fact]
    public void Pptx_offers_pdf_and_odp_and_hides_pptx()
    {
        var pptx = FileClassifier.Identify(_files.Write("deck.pptx", TestFiles.Zip));
        var convert = BuiltInActions.All.Where(a => a.Wheel == WheelKind.Conversion && a.Accepts(pptx) && !a.IsNoOpFor(pptx)).Select(a => a.Id).ToList();
        Assert.Equal(["slides-pdf", "slides-odp"], convert);
    }

    [Theory]
    [InlineData("slides-pdf", "pdf")]
    [InlineData("slides-pptx", "pptx:Impress MS PowerPoint 2007 XML")]
    [InlineData("slides-odp", "odp")]
    public void Presentation_filters(string action, string filter)
    {
        var args = SofficeAdapter.BuildArguments(Find(action), @"C:\a.ppt", @"C:\out", @"C:\profile");
        Assert.Equal(filter, args[args.ToList().IndexOf("--convert-to") + 1]);
        Assert.DoesNotContain("--infilter=writer_pdf_import", args);
    }

    [Fact]
    public void Pdf_offers_images_and_word()
    {
        var pdf = FileClassifier.Identify(_files.Write("report.pdf", TestFiles.Pdf));
        var convert = BuiltInActions.All.Where(a => a.Wheel == WheelKind.Conversion && a.Accepts(pdf)).Select(a => a.Id).ToList();
        Assert.Equal(["pdf-png", "pdf-jpg", "pdf-docx"], convert);
        Assert.Equal(ActionShape.MultiOutput, Find("pdf-png").Shape);
        Assert.Equal("report (PNG pages)", OutputNaming.FolderName(@"C:\p\report.pdf", Find("pdf-png")));
    }

    [Fact]
    public void Pdf_to_word_uses_writer_pdf_import()
    {
        var args = SofficeAdapter.BuildArguments(Find("pdf-docx"), @"C:\a.pdf", @"C:\out", @"C:\profile");
        var import = args.ToList().IndexOf("--infilter=writer_pdf_import");
        Assert.True(import >= 0 && import < args.ToList().IndexOf("--convert-to"));
    }

    [Theory]
    [InlineData("pdf-png", "300", "png", "300")]
    [InlineData("pdf-jpg", null, "jpg", "150")]
    [InlineData("pdf-png", "9999", "png", "150")]
    [InlineData("pdf-png", "-5", "png", "150")]
    [InlineData("pdf-png", "150 --evil", "png", "150")]
    public void Pdf_render_arguments_are_fixed_and_dpi_is_bounded(string action, string? preset, string format, string dpi)
    {
        var args = PdfRenderAdapter.BuildArguments(Find(action), @"C:\a b.pdf", @"C:\out", preset);
        Assert.Equal(["--render-pdf", @"C:\a b.pdf", @"C:\out", format, dpi], args);
    }
}

public enum TestFilesKind
{
    Zip,
    Ole,
}
