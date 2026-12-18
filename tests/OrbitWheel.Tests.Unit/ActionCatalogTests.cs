using OrbitWheel.Core;

namespace OrbitWheel.Tests.Unit;

public class ActionCatalogTests
{
    private static FileIdentity Id(string path, FileCategory cat, bool trusted = true) =>
        new(path, Path.GetExtension(path), cat, trusted, null);

    private static ActionCatalog AllEngines() => ActionCatalog.CreateDefault(_ => true);

    [Fact]
    public void Png_conversion_wheel_hides_png_and_shows_other_image_formats()
    {
        var actions = AllEngines().Resolve([Id("a.png", FileCategory.Image)], WheelKind.Conversion).Actions.Select(a => a.Id).ToList();
        Assert.DoesNotContain("image-png", actions);
        Assert.Contains("image-webp", actions);
        Assert.Contains("image-jpg", actions);
        Assert.All(actions, id => Assert.StartsWith("image-", id));
    }

    [Fact]
    public void Untrusted_files_get_only_shell_actions()
    {
        var result = AllEngines().ResolveAll([Id("a.png", FileCategory.Image, trusted: false)]);
        Assert.Equal(CatalogNotice.UntrustedFiles, result.Notice);
        Assert.All(result.Actions, a => Assert.False(a.IsProcessing));
    }

    [Fact]
    public void Mixed_categories_get_only_actions_for_any_file()
    {
        var result = AllEngines().ResolveAll([Id("a.png", FileCategory.Image), Id("b.pdf", FileCategory.Pdf)]);
        Assert.Equal(CatalogNotice.MixedCategories, result.Notice);
        Assert.All(result.Actions, a => Assert.Empty(a.Categories));
        Assert.Contains(result.Actions, a => a.Id == "archive-zip");
    }

    [Fact]
    public void Merge_needs_two_pdfs()
    {
        var one = AllEngines().Resolve([Id("a.pdf", FileCategory.Pdf)], WheelKind.FileTools).Actions;
        var two = AllEngines().Resolve([Id("a.pdf", FileCategory.Pdf), Id("b.pdf", FileCategory.Pdf)], WheelKind.FileTools).Actions;
        Assert.DoesNotContain(one, a => a.Id == "pdf-merge");
        Assert.Contains(two, a => a.Id == "pdf-merge");
    }

    [Fact]
    public void Missing_engine_hides_its_actions_but_keeps_others()
    {
        // AC-020: removing the Office engine disables office actions only.
        var catalog = ActionCatalog.CreateDefault(engine => engine != BuiltInActions.Soffice);
        var doc = catalog.ResolveAll([Id("a.docx", FileCategory.Document)]).Actions;
        Assert.DoesNotContain(doc, a => a.EngineId == BuiltInActions.Soffice);
        Assert.Contains(doc, a => a.Id == "doc-md");
    }

    [Fact]
    public void Markdown_routes_to_pandoc_and_docx_to_libreoffice()
    {
        var md = AllEngines().Resolve([Id("a.md", FileCategory.Document)], WheelKind.Conversion).Actions;
        Assert.All(md, a => Assert.Equal(BuiltInActions.Pandoc, a.EngineId));
        Assert.DoesNotContain(md, a => a.OutputExtension == ".pdf");

        var docx = AllEngines().Resolve([Id("a.docx", FileCategory.Document)], WheelKind.Conversion).Actions;
        Assert.Contains(docx, a => a.Id == "doc-pdf");
    }

    [Fact]
    public void Hidden_actions_are_removed()
    {
        var hidden = new HashSet<string> { "image-webp" };
        var actions = AllEngines().Resolve([Id("a.png", FileCategory.Image)], WheelKind.Conversion, hidden).Actions;
        Assert.DoesNotContain(actions, a => a.Id == "image-webp");
    }

    [Fact]
    public void More_than_the_batch_limit_disables_processing()
    {
        var files = Enumerable.Range(0, ActionCatalog.MaxBatchFiles + 1).Select(i => Id($"{i}.png", FileCategory.Image)).ToList();
        Assert.All(AllEngines().ResolveAll(files).Actions, a => Assert.False(a.IsProcessing));
    }

    [Fact]
    public void Action_ids_are_unique() =>
        Assert.Equal(BuiltInActions.All.Count, BuiltInActions.All.Select(a => a.Id).Distinct().Count());
}
