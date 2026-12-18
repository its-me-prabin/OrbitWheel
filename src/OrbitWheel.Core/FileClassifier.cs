using System.Text;

namespace OrbitWheel.Core;

/// <summary>Result of identifying a file from its extension and its signature (FR-005).</summary>
public sealed record FileIdentity(
    string Path,
    string Extension,
    FileCategory Category,
    bool SignatureMatches,
    string? DetectedFormat)
{
    /// <summary>A file whose extension and content disagree is untrusted and never reaches an engine.</summary>
    public bool IsTrusted => SignatureMatches && Category != FileCategory.Unknown;
}

/// <summary>
/// Identifies a file's category by extension, then confirms it with the file signature
/// ("magic bytes"). Extension alone is never trusted for engine routing.
/// </summary>
public static class FileClassifier
{
    private static readonly Dictionary<string, (FileCategory Category, string Format)> ByExtension =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [".png"] = (FileCategory.Image, "png"),
            [".jpg"] = (FileCategory.Image, "jpeg"),
            [".jpeg"] = (FileCategory.Image, "jpeg"),
            [".webp"] = (FileCategory.Image, "webp"),
            [".bmp"] = (FileCategory.Image, "bmp"),
            [".gif"] = (FileCategory.Image, "gif"),
            [".tif"] = (FileCategory.Image, "tiff"),
            [".tiff"] = (FileCategory.Image, "tiff"),
            [".heic"] = (FileCategory.Image, "heif"),
            [".heif"] = (FileCategory.Image, "heif"),

            [".mp4"] = (FileCategory.Video, "isobmff"),
            [".m4v"] = (FileCategory.Video, "isobmff"),
            [".mov"] = (FileCategory.Video, "isobmff"),
            [".mkv"] = (FileCategory.Video, "matroska"),
            [".webm"] = (FileCategory.Video, "matroska"),
            [".avi"] = (FileCategory.Video, "avi"),

            [".mp3"] = (FileCategory.Audio, "mp3"),
            [".wav"] = (FileCategory.Audio, "wav"),
            [".flac"] = (FileCategory.Audio, "flac"),
            [".aac"] = (FileCategory.Audio, "aac"),
            [".m4a"] = (FileCategory.Audio, "isobmff"),
            [".ogg"] = (FileCategory.Audio, "ogg"),
            [".opus"] = (FileCategory.Audio, "ogg"),

            [".docx"] = (FileCategory.Document, "zip"),
            [".odt"] = (FileCategory.Document, "zip"),
            [".doc"] = (FileCategory.Document, "ole"),
            [".rtf"] = (FileCategory.Document, "rtf"),
            [".txt"] = (FileCategory.Document, "text"),
            [".md"] = (FileCategory.Document, "text"),
            [".markdown"] = (FileCategory.Document, "text"),
            [".html"] = (FileCategory.Document, "text"),
            [".htm"] = (FileCategory.Document, "text"),

            [".pptx"] = (FileCategory.Presentation, "zip"),
            [".odp"] = (FileCategory.Presentation, "zip"),
            [".ppt"] = (FileCategory.Presentation, "ole"),

            [".xlsx"] = (FileCategory.Spreadsheet, "zip"),
            [".ods"] = (FileCategory.Spreadsheet, "zip"),
            [".xls"] = (FileCategory.Spreadsheet, "ole"),
            [".csv"] = (FileCategory.Spreadsheet, "text"),

            [".pdf"] = (FileCategory.Pdf, "pdf"),

            [".zip"] = (FileCategory.Archive, "zip"),
        };

    public static IReadOnlyCollection<string> KnownExtensions => ByExtension.Keys;

    public static FileCategory CategoryForExtension(string extension) =>
        ByExtension.TryGetValue(extension, out var v) ? v.Category : FileCategory.Unknown;

    public static FileIdentity Identify(string path)
    {
        var ext = System.IO.Path.GetExtension(path);
        if (!ByExtension.TryGetValue(ext, out var expected))
        {
            return new FileIdentity(path, ext, FileCategory.Unknown, false, null);
        }

        byte[] head;
        try
        {
            head = ReadHead(path, 64);
        }
        catch (IOException)
        {
            return new FileIdentity(path, ext, expected.Category, false, null);
        }
        catch (UnauthorizedAccessException)
        {
            return new FileIdentity(path, ext, expected.Category, false, null);
        }

        var detected = DetectFormat(head);
        var matches = expected.Format switch
        {
            // Plain-text formats have no signature: accept anything that is not a known binary format.
            "text" => detected is null or "text",
            // AAC can be raw ADTS or wrapped in an MP4 container.
            "aac" => detected is "aac" or "isobmff",
            // MP3 files may start with an ID3 tag or directly with a frame header.
            "mp3" => detected is "mp3",
            _ => detected == expected.Format,
        };

        return new FileIdentity(path, ext, expected.Category, matches, detected);
    }

    /// <summary>Checks that a produced output really is the format its extension claims (FR-012).</summary>
    public static bool OutputLooksValid(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length == 0)
        {
            return false;
        }

        var id = Identify(path);
        return id.Category == FileCategory.Unknown || id.SignatureMatches;
    }

    internal static byte[] ReadHead(string path, int count)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var buffer = new byte[count];
        var read = fs.Read(buffer, 0, count);
        Array.Resize(ref buffer, read);
        return buffer;
    }

    /// <summary>Returns a short format name for well-known signatures, "text" for likely text, or null.</summary>
    public static string? DetectFormat(ReadOnlySpan<byte> h)
    {
        if (h.Length == 0) return null;
        if (StartsWith(h, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return "png";
        if (StartsWith(h, [0xFF, 0xD8, 0xFF])) return "jpeg";
        if (StartsWith(h, "GIF87a"u8) || StartsWith(h, "GIF89a"u8)) return "gif";
        if (StartsWith(h, "BM"u8) && h.Length >= 14) return "bmp";
        if (StartsWith(h, [0x49, 0x49, 0x2A, 0x00]) || StartsWith(h, [0x4D, 0x4D, 0x00, 0x2A])) return "tiff";
        if (h.Length >= 12 && StartsWith(h, "RIFF"u8))
        {
            var kind = h.Slice(8, 4);
            if (kind.SequenceEqual("WEBP"u8)) return "webp";
            if (kind.SequenceEqual("WAVE"u8)) return "wav";
            if (kind.SequenceEqual("AVI "u8)) return "avi";
            return null;
        }
        if (StartsWith(h, "%PDF-"u8)) return "pdf";
        if (StartsWith(h, [0x50, 0x4B, 0x03, 0x04]) || StartsWith(h, [0x50, 0x4B, 0x05, 0x06])) return "zip";
        if (StartsWith(h, [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1])) return "ole";
        if (h.Length >= 12 && h.Slice(4, 4).SequenceEqual("ftyp"u8))
        {
            // HEIF photos (iPhone HEIC) share the MP4 container; the major brand tells them apart.
            var brand = h.Slice(8, 4);
            foreach (var heif in HeifBrands)
            {
                if (brand.SequenceEqual(heif)) return "heif";
            }

            return "isobmff";
        }
        if (StartsWith(h, [0x1A, 0x45, 0xDF, 0xA3])) return "matroska";
        if (StartsWith(h, "fLaC"u8)) return "flac";
        if (StartsWith(h, "OggS"u8)) return "ogg";
        if (StartsWith(h, "ID3"u8)) return "mp3";
        if (StartsWith(h, "{\\rtf"u8)) return "rtf";
        if (h.Length >= 2 && h[0] == 0xFF && (h[1] & 0xF6) == 0xF0) return "aac"; // ADTS sync word, layer 0
        if (h.Length >= 2 && h[0] == 0xFF && (h[1] & 0xE0) == 0xE0) return "mp3"; // MPEG audio frame sync
        if (StartsWith(h, [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C])) return "7z";
        if (StartsWith(h, [0x4D, 0x5A])) return "exe";
        return LooksLikeText(h) ? "text" : null;
    }

    private static bool StartsWith(ReadOnlySpan<byte> h, ReadOnlySpan<byte> sig) =>
        h.Length >= sig.Length && h[..sig.Length].SequenceEqual(sig);

    private static readonly byte[][] HeifBrands =
    [
        "heic"u8.ToArray(), "heix"u8.ToArray(), "hevc"u8.ToArray(), "hevx"u8.ToArray(),
        "heim"u8.ToArray(), "heis"u8.ToArray(), "mif1"u8.ToArray(), "msf1"u8.ToArray(),
    ];

    private static bool LooksLikeText(ReadOnlySpan<byte> h)
    {
        // UTF-16 text with a BOM is still text.
        if (StartsWith(h, [0xFF, 0xFE]) || StartsWith(h, [0xFE, 0xFF])) return true;
        foreach (var b in h)
        {
            if (b == 0) return false;
            if (b < 0x09) return false;
        }
        return true;
    }
}
