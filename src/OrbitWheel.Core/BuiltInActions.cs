namespace OrbitWheel.Core;

/// <summary>
/// The shipped action registry (PRD: Default wheel contents). Engine IDs:
/// magick, ffmpeg, soffice, pandoc, qpdf, zip, shell.
/// </summary>
public static class BuiltInActions
{
    public const string Magick = "magick";
    public const string Ffmpeg = "ffmpeg";
    public const string Soffice = "soffice";
    public const string Pandoc = "pandoc";
    public const string Qpdf = "qpdf";
    /// <summary>Windows' built-in PDF renderer, run by OrbitWheel.exe in a separate, limited process.</summary>
    public const string PdfRender = "pdfrender";
    /// <summary>Orbit Wheel's own picture composer (OrbitWheel.exe --compose-background), for Background.</summary>
    public const string Compose = "compose";
    public const string Zip = "zip";
    public const string Shell = "shell";

    private static readonly FileCategory[] Image = [FileCategory.Image];
    private static readonly FileCategory[] Video = [FileCategory.Video];
    private static readonly FileCategory[] Audio = [FileCategory.Audio];
    private static readonly FileCategory[] Document = [FileCategory.Document];
    private static readonly FileCategory[] Sheet = [FileCategory.Spreadsheet];
    private static readonly FileCategory[] Pdf = [FileCategory.Pdf];
    private static readonly FileCategory[] Archive = [FileCategory.Archive];
    private static readonly FileCategory[] Presentation = [FileCategory.Presentation];

    private static readonly string[] OfficeDocInputs = [".docx", ".odt", ".doc", ".rtf", ".txt", ".html", ".htm"];
    private static readonly string[] MarkdownInputs = [".md", ".markdown"];

    // Glyphs from Segoe Fluent Icons / Segoe MDL2 Assets.
    private const string GSlides = "\uE786";
    private const string GGif = "\uF4A9";
    private const string GSticker = "\uE76E";
    private const string GBoomerang = "\uE8EE";
    private const string GGrid = "\uF0E2";
    private const string GCollage = "\uE80A";
    private const string GContrast = "\uE793";
    private const string GVintage = "\uE771";
    private const string GPolaroid = "\uE91B";
    private const string GShadow = "\uE81E";
    private const string GCrop = "\uE7A8";
    private const string GPalette = "\uE790";
    private const string GAppIcon = "\uECAA";
    private const string GWave = "\uE8D6";
    private const string GPhoto = "";
    private const string GVideo = "";
    private const string GAudio = "";
    private const string GDoc = "";
    private const string GTable = "";
    private const string GPdf = "";
    private const string GResize = "";
    private const string GCompress = "";
    private const string GRotate = "";
    private const string GClean = "";
    private const string GMute = "";
    private const string GMerge = "";
    private const string GSplit = "";
    private const string GPages = "";
    private const string GZip = "";
    private const string GCopy = "";
    private const string GFolder = "";
    private const string GTerminal = "";
    private const string GRename = "";
    private const string GOpenWith = "";
    private const string GSettings = "";

    public static IReadOnlyList<ActionDescriptor> All { get; } = Build();

    private static IReadOnlyList<ActionDescriptor> Build()
    {
        var list = new List<ActionDescriptor>();

        // ---- Images: conversion ----
        foreach (var (ext, label) in new[] { (".png", "PNG"), (".jpg", "JPG"), (".webp", "WebP"), (".gif", "GIF"), (".bmp", "BMP"), (".tiff", "TIFF") })
        {
            list.Add(new()
            {
                Id = $"image-{label.ToLowerInvariant()}", Label = label, Glyph = GPhoto, Wheel = WheelKind.Conversion,
                Categories = Image, OutputExtension = ext, EngineId = Magick,
                FidelityNote = ext is ".jpg" or ".bmp" ? "Transparency is flattened." : null,
            });
        }

        // ---- Images: tools ----
        list.Add(new()
        {
            Id = "image-resize", Label = "Resize", Glyph = GResize, Wheel = WheelKind.FileTools, Categories = Image,
            EngineId = Magick, Suffix = "resized",
            Presets = [new("half", "50%", "50%"), new("1920", "Fit 1920 px", "1920x1920>"), new("1280", "Fit 1280 px", "1280x1280>"), new("custom", "Custom size…", "", "Size, for example 800x600 or 40%")],
        });
        list.Add(new()
        {
            Id = "image-compress", Label = "Compress", Glyph = GCompress, Wheel = WheelKind.FileTools, Categories = Image,
            InputExtensions = [".jpg", ".jpeg", ".webp", ".png"], EngineId = Magick, Suffix = "compressed",
            Presets = [new("balanced", "Balanced (80)", "80"), new("small", "Small (65)", "65"), new("high", "High quality (90)", "90")],
        });
        list.Add(new()
        {
            Id = "image-rotate", Label = "Rotate", Glyph = GRotate, Wheel = WheelKind.FileTools, Categories = Image,
            EngineId = Magick, Suffix = "rotated",
            Presets = [new("right", "90° right", "90"), new("left", "90° left", "-90"), new("180", "180°", "180")],
        });
        list.Add(new()
        {
            Id = "image-crop", Label = "Crop", Glyph = GCrop, Wheel = WheelKind.FileTools, Categories = Image,
            InputExtensions = [".jpg", ".jpeg", ".png", ".webp", ".bmp", ".tif", ".tiff", ".heic", ".heif"],
            EngineId = Magick, Suffix = "cropped", MaxFiles = 1, Editor = ActionEditor.Crop,
            FidelityNote = "Choose the part to keep.",
        });
        list.Add(new()
        {
            Id = "image-strip", Label = "Strip metadata", Glyph = GClean, Wheel = WheelKind.FileTools, Categories = Image,
            EngineId = Magick, Suffix = "clean",
        });

        // ---- Video: conversion ----
        foreach (var (ext, label) in new[] { (".mp4", "MP4"), (".webm", "WebM"), (".mov", "MOV"), (".mkv", "MKV") })
        {
            list.Add(new()
            {
                Id = $"video-{label.ToLowerInvariant()}", Label = label, Glyph = GVideo, Wheel = WheelKind.Conversion,
                Categories = Video, OutputExtension = ext, EngineId = Ffmpeg,
            });
        }
        list.Add(new()
        {
            Id = "video-extract-audio", Label = "Audio (MP3)", Glyph = GAudio, Wheel = WheelKind.Conversion,
            Categories = Video, OutputExtension = ".mp3", EngineId = Ffmpeg,
        });

        // ---- Video: tools ----
        list.Add(new()
        {
            Id = "video-compress", Label = "Compress", Glyph = GCompress, Wheel = WheelKind.FileTools, Categories = Video,
            OutputExtension = ".mp4", EngineId = Ffmpeg, Suffix = "compressed",
            Presets = [new("balanced", "Balanced", "balanced"), new("small", "Small", "small"), new("high", "High quality", "high")],
        });
        list.Add(new()
        {
            Id = "video-resize", Label = "Resize", Glyph = GResize, Wheel = WheelKind.FileTools, Categories = Video,
            OutputExtension = ".mp4", EngineId = Ffmpeg, Suffix = "resized",
            Presets = [new("1080", "1080p", "1080"), new("720", "720p", "720")],
        });
        list.Add(new()
        {
            Id = "video-mute", Label = "Mute", Glyph = GMute, Wheel = WheelKind.FileTools, Categories = Video,
            EngineId = Ffmpeg, Suffix = "muted",
        });

        // ---- Audio: conversion ----
        foreach (var (ext, label) in new[] { (".mp3", "MP3"), (".wav", "WAV"), (".flac", "FLAC"), (".m4a", "AAC"), (".ogg", "OGG") })
        {
            list.Add(new()
            {
                Id = $"audio-{label.ToLowerInvariant()}", Label = label, Glyph = GAudio, Wheel = WheelKind.Conversion,
                Categories = Audio, OutputExtension = ext, EngineId = Ffmpeg,
                FidelityNote = ext is ".mp3" or ".m4a" or ".ogg" ? "Lossy format: some quality is lost." : null,
            });
        }
        list.Add(new()
        {
            Id = "audio-compress", Label = "Compress", Glyph = GCompress, Wheel = WheelKind.FileTools, Categories = Audio,
            OutputExtension = ".mp3", EngineId = Ffmpeg, Suffix = "compressed",
            Presets = [new("128", "128 kbps", "128k"), new("96", "96 kbps", "96k"), new("192", "192 kbps", "192k")],
        });

        // ---- Documents: conversion ----
        list.Add(new()
        {
            Id = "doc-pdf", Label = "PDF", Glyph = GPdf, Wheel = WheelKind.Conversion, Categories = Document,
            InputExtensions = OfficeDocInputs, OutputExtension = ".pdf", EngineId = Soffice,
            FidelityNote = "Layout can shift if fonts are missing.",
        });
        foreach (var (ext, label) in new[] { (".docx", "DOCX"), (".odt", "ODT"), (".html", "HTML"), (".txt", "TXT") })
        {
            list.Add(new()
            {
                Id = $"doc-{label.ToLowerInvariant()}", Label = label, Glyph = GDoc, Wheel = WheelKind.Conversion,
                Categories = Document, InputExtensions = OfficeDocInputs, OutputExtension = ext, EngineId = Soffice,
            });
            list.Add(new()
            {
                Id = $"md-{label.ToLowerInvariant()}", Label = label, Glyph = GDoc, Wheel = WheelKind.Conversion,
                Categories = Document, InputExtensions = MarkdownInputs, OutputExtension = ext, EngineId = Pandoc,
            });
        }
        list.Add(new()
        {
            Id = "doc-md", Label = "Markdown", Glyph = GDoc, Wheel = WheelKind.Conversion, Categories = Document,
            InputExtensions = [".docx", ".odt", ".html", ".htm", ".rtf", ".txt"], OutputExtension = ".md", EngineId = Pandoc,
            FidelityNote = "Only structure is kept: headings, lists, tables, links.",
        });

        // ---- Spreadsheets: conversion ----
        list.Add(new()
        {
            Id = "sheet-csv", Label = "CSV", Glyph = GTable, Wheel = WheelKind.Conversion, Categories = Sheet,
            InputExtensions = [".xlsx", ".xls", ".ods"], OutputExtension = ".csv", EngineId = Soffice,
            FidelityNote = "Only the first sheet is exported, as values.",
        });
        list.Add(new()
        {
            Id = "sheet-pdf", Label = "PDF", Glyph = GPdf, Wheel = WheelKind.Conversion, Categories = Sheet,
            OutputExtension = ".pdf", EngineId = Soffice,
        });
        list.Add(new()
        {
            Id = "sheet-xlsx", Label = "XLSX", Glyph = GTable, Wheel = WheelKind.Conversion, Categories = Sheet,
            OutputExtension = ".xlsx", EngineId = Soffice,
        });
        list.Add(new()
        {
            Id = "sheet-ods", Label = "ODS", Glyph = GTable, Wheel = WheelKind.Conversion, Categories = Sheet,
            OutputExtension = ".ods", EngineId = Soffice,
        });

        // ---- Presentations: conversion ----
        list.Add(new()
        {
            Id = "slides-pdf", Label = "PDF", Glyph = GPdf, Wheel = WheelKind.Conversion, Categories = Presentation,
            OutputExtension = ".pdf", EngineId = Soffice,
            FidelityNote = "Animations and embedded media are not kept.",
        });
        list.Add(new()
        {
            Id = "slides-pptx", Label = "PPTX", Glyph = GSlides, Wheel = WheelKind.Conversion, Categories = Presentation,
            OutputExtension = ".pptx", EngineId = Soffice,
        });
        list.Add(new()
        {
            Id = "slides-odp", Label = "ODP", Glyph = GSlides, Wheel = WheelKind.Conversion, Categories = Presentation,
            OutputExtension = ".odp", EngineId = Soffice,
        });

        // ---- PDF: conversion ----
        foreach (var (ext, label) in new[] { (".png", "PNG"), (".jpg", "JPG") })
        {
            list.Add(new()
            {
                Id = $"pdf-{label.ToLowerInvariant()}", Label = $"{label} images", Glyph = GPhoto, Wheel = WheelKind.Conversion,
                Categories = Pdf, OutputExtension = ext, EngineId = PdfRender, Shape = ActionShape.MultiOutput,
                Suffix = $"{label} pages",
                Presets = [new("screen", "Screen (150 dpi)", "150"), new("print", "Print (300 dpi)", "300")],
                FidelityNote = "One image per page, in a new folder.",
            });
        }
        list.Add(new()
        {
            Id = "pdf-docx", Label = "Word (DOCX)", Glyph = GDoc, Wheel = WheelKind.Conversion, Categories = Pdf,
            OutputExtension = ".docx", EngineId = Soffice,
            FidelityNote = "Each line becomes a text box: good for copying text, hard to edit. Scanned pages have no text.",
        });

        // ---- PDF tools ----
        list.Add(new()
        {
            Id = "pdf-merge", Label = "Merge", Glyph = GMerge, Wheel = WheelKind.FileTools, Categories = Pdf,
            EngineId = Qpdf, Shape = ActionShape.Combine, MinFiles = 2, Suffix = "merged",
        });
        list.Add(new()
        {
            Id = "pdf-split", Label = "Split", Glyph = GSplit, Wheel = WheelKind.FileTools, Categories = Pdf,
            EngineId = Qpdf, Shape = ActionShape.MultiOutput, Suffix = "split",
        });
        list.Add(new()
        {
            Id = "pdf-rotate", Label = "Rotate", Glyph = GRotate, Wheel = WheelKind.FileTools, Categories = Pdf,
            EngineId = Qpdf, Suffix = "rotated",
            Presets = [new("right", "90° right", "+90"), new("left", "90° left", "-90"), new("180", "180°", "+180")],
        });
        list.Add(new()
        {
            Id = "pdf-extract", Label = "Extract pages", Glyph = GPages, Wheel = WheelKind.FileTools, Categories = Pdf,
            EngineId = Qpdf, Suffix = "pages",
            Presets = [new("custom", "Choose pages…", "", "Pages to keep, for example 1-3,5"), new("first", "First page", "1")],
        });

        // ---- Create wheel: make something new from the file ----
        string[] photoInputs = [".jpg", ".jpeg", ".png", ".webp", ".bmp", ".tif", ".tiff", ".heic", ".heif"];
        string[] stillInputs = [".jpg", ".jpeg", ".png", ".webp", ".bmp", ".tif", ".tiff"];

        list.Add(new()
        {
            Id = "create-gif", Label = "GIF", Glyph = GGif, Wheel = WheelKind.Create, Categories = Video,
            OutputExtension = ".gif", EngineId = Ffmpeg,
            Presets = [new("medium", "Medium (480 px)", "480"), new("small", "Small (320 px)", "320"), new("large", "Large (720 px)", "720")],
            FidelityNote = "Animated GIF of the first 30 seconds.",
        });
        list.Add(new()
        {
            Id = "create-sticker", Label = "Sticker", Glyph = GSticker, Wheel = WheelKind.Create, Categories = Video,
            OutputExtension = ".webp", EngineId = Ffmpeg, Suffix = "sticker",
            FidelityNote = "Animated WebP sticker, 512 px, first 6 seconds, no sound.",
        });
        list.Add(new()
        {
            Id = "create-boomerang", Label = "Boomerang", Glyph = GBoomerang, Wheel = WheelKind.Create, Categories = Video,
            OutputExtension = ".mp4", EngineId = Ffmpeg, Suffix = "boomerang",
            FidelityNote = "The first 2 seconds, forwards then backwards, three times.",
        });
        list.Add(new()
        {
            Id = "create-contact-sheet", Label = "Contact sheet", Glyph = GGrid, Wheel = WheelKind.Create, Categories = Video,
            OutputExtension = ".png", EngineId = Ffmpeg, Suffix = "contact sheet",
            Presets = [new("4", "4 × 4 frames", "4"), new("3", "3 × 3 frames", "3"), new("5", "5 × 5 frames", "5")],
            FidelityNote = "Frames from across the whole video in one picture.",
        });
        list.Add(new()
        {
            Id = "create-collage", Label = "Collage", Glyph = GCollage, Wheel = WheelKind.Create, Categories = Image,
            OutputExtension = ".jpg", EngineId = Magick, Shape = ActionShape.Combine, MinFiles = 2, Suffix = "collage",
            FidelityNote = "Square tiles in a grid; edges are cropped to fit.",
        });
        list.Add(new()
        {
            Id = "create-slideshow", Label = "Slideshow", Glyph = GSlides, Wheel = WheelKind.Create, Categories = Image,
            InputExtensions = stillInputs, OutputExtension = ".mp4", EngineId = Ffmpeg, Shape = ActionShape.Combine, MinFiles = 2,
            Suffix = "slideshow",
            Presets = [new("3", "3 s per photo", "3"), new("2", "2 s per photo", "2"), new("5", "5 s per photo", "5")],
            FidelityNote = "1080p video with a slow zoom and fades.",
        });
        list.Add(new()
        {
            Id = "create-bw", Label = "Black & white", Glyph = GContrast, Wheel = WheelKind.Create, Categories = Image,
            InputExtensions = photoInputs, EngineId = Magick, Suffix = "black and white",
        });
        list.Add(new()
        {
            Id = "create-vintage", Label = "Vintage", Glyph = GVintage, Wheel = WheelKind.Create, Categories = Image,
            InputExtensions = photoInputs, EngineId = Magick, Suffix = "vintage",
            FidelityNote = "Faded film colors with soft dark corners.",
        });
        list.Add(new()
        {
            Id = "create-polaroid", Label = "Polaroid", Glyph = GPolaroid, Wheel = WheelKind.Create, Categories = Image,
            InputExtensions = photoInputs, OutputExtension = ".png", EngineId = Magick, Suffix = "polaroid",
        });
        list.Add(new()
        {
            Id = "create-background", Label = "Background", Glyph = GShadow, Wheel = WheelKind.Create, Categories = Image,
            InputExtensions = photoInputs, OutputExtension = ".png", EngineId = Compose, Suffix = "background",
            Editor = ActionEditor.Background,
            FidelityNote = "Put it on a background, with rounded corners and a shadow.",
        });
        list.Add(new()
        {
            Id = "create-palette", Label = "Color palette", Glyph = GPalette, Wheel = WheelKind.Create, Categories = Image,
            OutputExtension = ".png", EngineId = Magick, Suffix = "palette",
            Presets = [new("6", "6 colors", "6"), new("4", "4 colors", "4"), new("8", "8 colors", "8")],
            FidelityNote = "The main colors, with their hex codes.",
        });
        list.Add(new()
        {
            Id = "create-icons", Label = "Icon set", Glyph = GAppIcon, Wheel = WheelKind.Create, Categories = Image,
            EngineId = Magick, Shape = ActionShape.MultiOutput, Suffix = "icons",
            FidelityNote = "Windows .ico, favicon and app icons (512, 192, 180 px).",
        });
        list.Add(new()
        {
            Id = "create-waveform", Label = "Waveform", Glyph = GWave, Wheel = WheelKind.Create, Categories = Audio,
            OutputExtension = ".png", EngineId = Ffmpeg, Suffix = "waveform",
        });
        list.Add(new()
        {
            Id = "create-wave-video", Label = "Waveform video", Glyph = GVideo, Wheel = WheelKind.Create, Categories = Audio,
            OutputExtension = ".mp4", EngineId = Ffmpeg, Suffix = "waveform video",
            FidelityNote = "720p video of the moving waveform, ready to post.",
        });
        list.Add(new()
        {
            Id = "create-video-waveform", Label = "Waveform", Glyph = GWave, Wheel = WheelKind.Create, Categories = Video,
            OutputExtension = ".png", EngineId = Ffmpeg, Suffix = "waveform",
            FidelityNote = "A picture of the soundtrack.",
        });

        // ---- Archives (any file) ----
        list.Add(new()
        {
            Id = "archive-zip", Label = "Add to ZIP", Glyph = GZip, Wheel = WheelKind.FileTools,
            OutputExtension = ".zip", EngineId = Zip, Shape = ActionShape.Combine,
        });
        list.Add(new()
        {
            Id = "archive-extract", Label = "Extract ZIP", Glyph = GZip, Wheel = WheelKind.FileTools, Categories = Archive,
            EngineId = Zip, Shape = ActionShape.MultiOutput,
        });

        // ---- Actions wheel (any file, no engine) ----
        list.Add(new() { Id = "copy-path", Label = "Copy path", Glyph = GCopy, Wheel = WheelKind.Actions, EngineId = Shell, Shape = ActionShape.Shell });
        list.Add(new() { Id = "show-in-folder", Label = "Show in folder", Glyph = GFolder, Wheel = WheelKind.Actions, EngineId = Shell, Shape = ActionShape.Shell });
        list.Add(new() { Id = "open-terminal", Label = "Terminal here", Glyph = GTerminal, Wheel = WheelKind.Actions, EngineId = Shell, Shape = ActionShape.Shell });
        list.Add(new() { Id = "rename", Label = "Rename", Glyph = GRename, Wheel = WheelKind.Actions, EngineId = Shell, Shape = ActionShape.Shell });
        list.Add(new() { Id = "open-with", Label = "Open with", Glyph = GOpenWith, Wheel = WheelKind.Actions, EngineId = Shell, Shape = ActionShape.Shell });
        list.Add(new() { Id = "settings", Label = "Settings", Glyph = GSettings, Wheel = WheelKind.Actions, EngineId = Shell, Shape = ActionShape.Shell });

        return list;
    }
}
