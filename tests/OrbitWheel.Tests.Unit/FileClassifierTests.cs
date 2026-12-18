using OrbitWheel.Core;

namespace OrbitWheel.Tests.Unit;

public class FileClassifierTests
{
    [Fact]
    public void Png_with_png_signature_is_trusted_image()
    {
        using var t = new TestFiles();
        var id = FileClassifier.Identify(t.Write("a.png", TestFiles.Png));
        Assert.Equal(FileCategory.Image, id.Category);
        Assert.True(id.IsTrusted);
    }

    [Fact]
    public void Zip_renamed_to_png_is_untrusted()
    {
        // AC-018: a ZIP renamed to .png must never reach an image engine.
        using var t = new TestFiles();
        var id = FileClassifier.Identify(t.Write("evil.png", TestFiles.Zip));
        Assert.Equal(FileCategory.Image, id.Category);
        Assert.False(id.SignatureMatches);
        Assert.Equal("zip", id.DetectedFormat);
    }

    [Fact]
    public void Png_renamed_to_jpg_is_untrusted()
    {
        using var t = new TestFiles();
        var id = FileClassifier.Identify(t.Write("photo.jpg", TestFiles.Png));
        Assert.False(id.SignatureMatches);
    }

    [Theory]
    [InlineData("notes.md", "# Title\nText")]
    [InlineData("data.csv", "a,b\n1,2\n")]
    [InlineData("page.html", "<html><body>Hi</body></html>")]
    public void Text_formats_are_trusted_when_they_contain_text(string name, string content)
    {
        using var t = new TestFiles();
        Assert.True(FileClassifier.Identify(t.WriteText(name, content)).IsTrusted);
    }

    [Fact]
    public void Binary_content_in_a_text_extension_is_untrusted()
    {
        using var t = new TestFiles();
        Assert.False(FileClassifier.Identify(t.Write("fake.txt", [0x4D, 0x5A, 0x90, 0x00])).SignatureMatches);
    }

    [Fact]
    public void Docx_must_be_a_zip_container()
    {
        using var t = new TestFiles();
        Assert.True(FileClassifier.Identify(t.Write("a.docx", TestFiles.Zip)).IsTrusted);
        Assert.False(FileClassifier.Identify(t.Write("b.docx", TestFiles.Pdf)).SignatureMatches);
    }

    [Fact]
    public void Unknown_extension_is_unknown_category()
    {
        using var t = new TestFiles();
        var id = FileClassifier.Identify(t.WriteText("a.xyz", "hello"));
        Assert.Equal(FileCategory.Unknown, id.Category);
        Assert.False(id.IsTrusted);
    }

    [Fact]
    public void Empty_output_is_not_valid()
    {
        using var t = new TestFiles();
        Assert.False(FileClassifier.OutputLooksValid(t.Write("out.png", [])));
        Assert.True(FileClassifier.OutputLooksValid(t.Write("ok.png", TestFiles.Png)));
        Assert.False(FileClassifier.OutputLooksValid(t.Write("bad.pdf", TestFiles.Png)));
    }
}
