using OrbitWheel.Core;

namespace OrbitWheel.Tests.Unit;

public class OutputNamingTests
{
    private static ActionDescriptor Find(string id) => BuiltInActions.All.Single(a => a.Id == id);

    [Fact]
    public void Format_change_keeps_the_name() =>
        Assert.Equal("photo.webp", OutputNaming.FileName(@"C:\x\photo.png", Find("image-webp")));

    [Fact]
    public void Same_format_operation_adds_the_action_in_parentheses() =>
        Assert.Equal("photo (resized).png", OutputNaming.FileName(@"C:\x\photo.png", Find("image-resize")));

    [Fact]
    public void Video_compress_writes_mp4_with_suffix() =>
        Assert.Equal("clip (compressed).mp4", OutputNaming.FileName(@"C:\x\clip.mov", Find("video-compress")));

    [Fact]
    public void Merge_is_named_after_the_first_file() =>
        Assert.Equal("report (merged).pdf", OutputNaming.CombinedFileName([@"C:\x\report.pdf", @"C:\x\annex.pdf"], Find("pdf-merge")));

    [Fact]
    public void Zip_of_one_file_uses_its_name_and_of_many_the_folder_name()
    {
        Assert.Equal("photo.zip", OutputNaming.CombinedFileName([@"C:\Trip\photo.png"], Find("archive-zip")));
        Assert.Equal("Trip.zip", OutputNaming.CombinedFileName([@"C:\Trip\a.png", @"C:\Trip\b.png"], Find("archive-zip")));
    }

    [Fact]
    public void Split_uses_a_folder_named_for_the_action() =>
        Assert.Equal("report (split)", OutputNaming.FolderName(@"C:\x\report.pdf", Find("pdf-split")));

    [Fact]
    public void Collisions_get_a_counter_and_never_reuse_a_name()
    {
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"C:\x\photo.webp", @"C:\x\photo (2).webp" };
        Assert.Equal(@"C:\x\photo (3).webp", OutputNaming.Unique(@"C:\x", "photo.webp", taken.Contains));
        Assert.Equal(@"C:\x\new.webp", OutputNaming.Unique(@"C:\x", "new.webp", taken.Contains));
    }
}
