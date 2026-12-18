using System.Text.RegularExpressions;
using OrbitWheel.Core;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.Engines;

/// <summary>
/// ImageMagick adapter. Runs with the restrictive policy in tools\policy\policy.xml
/// (remote delegates and risky coders denied, resource limits set) plus explicit -limit arguments.
/// </summary>
public sealed partial class MagickAdapter(Func<string, string> resolveEngine) : IEngineAdapter
{
    private static readonly string[] SingleFrameOutputs = [".png", ".jpg", ".jpeg", ".bmp"];

    /// <summary>Explicit resource limits on every command, in addition to the policy file.</summary>
    internal static readonly string[] Limits =
    [
        "-limit", "memory", "1GiB",
        "-limit", "map", "2GiB",
        "-limit", "disk", "4GiB",
        "-limit", "width", "32KP",
        "-limit", "height", "32KP",
        "-limit", "area", "256MP",
        "-limit", "time", "600",
    ];

    public string EngineId => BuiltInActions.Magick;

    public Task RunAsync(EngineJob job, IProgress<double> progress, CancellationToken ct) =>
        job.Action.Id switch
        {
            "create-palette" => PaletteAsync(job, progress, ct),
            "create-icons" => IconsAsync(job, progress, ct),
            "create-collage" => Run(job, CollageArguments(job.Inputs, job.TempOutputFile!), ct),
            _ => Run(job, BuildArguments(job.Action, job.Inputs[0], job.TempOutputFile!, job.PresetValue), ct),
        };

    /// <summary>Runs one magick command with the security policy.</summary>
    private Task Run(EngineJob job, IReadOnlyList<string> args, CancellationToken ct, Action<string>? onStdOut = null) =>
        EngineProcess.RunCheckedAsync(Spec(resolveEngine(EngineId), args), job, ct, onStdOut);

    /// <summary>A magick command that runs under the restrictive policy file.</summary>
    internal static ProcessSpec Spec(string magickExe, IReadOnlyList<string> args)
    {
        var policyDir = Path.Combine(AppPaths.ToolsDirectory, "policy");
        return new ProcessSpec(magickExe, args)
        {
            Environment = Directory.Exists(policyDir)
                ? new Dictionary<string, string> { ["MAGICK_CONFIGURE_PATH"] = policyDir }
                : null,
        };
    }

    /// <summary>Arguments that turn any picture ImageMagick reads into an upright PNG (first frame only).</summary>
    public static IReadOnlyList<string> UprightPngArguments(string input, string outputPng, int? maxSide = null)
    {
        var args = new List<string>(Limits) { input + "[0]", "-auto-orient", "-print", "%w %h\\n" };
        if (maxSide is { } side) args.AddRange(["-resize", $"{side}x{side}>"]);
        args.AddRange(["-strip", "png32:" + outputPng]);
        return args;
    }

    /// <summary>
    /// An upright preview of a picture for the editors, at most <paramref name="maxSide"/> pixels across,
    /// made inside the usual engine limits. Returns the size of the full upright picture.
    /// </summary>
    public async Task<(int Width, int Height)> RenderPreviewAsync(string input, string outputPng, int maxSide, ProcessLimits limits, CancellationToken ct)
    {
        string? size = null;
        var outcome = await ProcessRunner.RunAsync(Spec(resolveEngine(EngineId), UprightPngArguments(input, outputPng, maxSide)), limits,
            line => size ??= line.Trim(), null, ct).ConfigureAwait(false);
        if (outcome.Canceled) throw new OrbException(OrbErrorCode.Canceled);
        if (outcome.ExitCode != 0 || !File.Exists(outputPng)) throw new OrbException(OrbErrorCode.EngineFailed, PathRedactor.Redact(outcome.StdErrTail, [input, outputPng]));
        return ParseSize(size);
    }

    /// <summary>Reads the "width height" line printed by <see cref="UprightPngArguments"/>.</summary>
    public static (int Width, int Height) ParseSize(string? line)
    {
        var parts = (line ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2 && int.TryParse(parts[0], out var w) && int.TryParse(parts[1], out var h) && w > 0 && h > 0
            ? (w, h)
            : throw new OrbException(OrbErrorCode.EngineFailed, "ImageMagick did not report the picture size.");
    }

    public static IReadOnlyList<string> BuildArguments(ActionDescriptor action, string input, string output, string? preset)
    {
        var outExt = Path.GetExtension(output).ToLowerInvariant();
        var args = new List<string>(Limits);

        // Animated or multi-page sources: keep only the first frame for single-frame formats.
        // HEIC files can hold extra images (bursts, thumbnails, depth maps): a photo converts to one picture.
        var sourceExt = Path.GetExtension(input).ToLowerInvariant();
        var multiFrameSource = sourceExt is ".gif" or ".tif" or ".tiff" or ".webp";
        var firstImageOnly = sourceExt is ".heic" or ".heif" || (multiFrameSource && SingleFrameOutputs.Contains(outExt));
        args.Add(firstImageOnly ? input + "[0]" : input);
        args.Add("-auto-orient");

        switch (action.Id)
        {
            case "create-bw":
                args.AddRange(["-colorspace", "Gray", "-sigmoidal-contrast", "3x50%"]);
                break;
            case "create-vintage":
                // Faded film: muted colors, warm tint, lifted blacks, soft darkening toward the corners.
                args.AddRange(["-modulate", "100,60", "-fill", "#c08a4a", "-colorize", "12%", "+level", "8%,96%",
                    "(", "+clone", "-fill", "white", "-colorize", "100%", "-background", "#555555", "-vignette", "0x40%+0+0", "-blur", "0x80", ")",
                    "-compose", "Multiply", "-composite"]);
                break;
            case "create-polaroid":
                args.AddRange(["-resize", "1600x1600>", "-bordercolor", "white", "-background", "none", "-polaroid", "-3"]);
                break;
            case "image-crop":
                // Pixels of the upright picture: -auto-orient above runs first, as in the editor's preview.
                var crop = CropSpec.Parse(preset);
                args.AddRange(["-crop", $"{crop.Width}x{crop.Height}+{crop.X}+{crop.Y}", "+repage"]);
                break;
            case "image-resize":
                var geometry = RequireValue(preset);
                if (!GeometryRegex().IsMatch(geometry))
                {
                    throw new OrbException(OrbErrorCode.UnsupportedPair, "Size must look like 800x600, 1920x1920> or 40%.");
                }

                args.AddRange(["-resize", geometry]);
                break;
            case "image-compress":
                // For PNG, ImageMagick's quality maps to zlib level and filter: 95 = level 9, adaptive filter.
                args.AddRange(["-quality", outExt == ".png" ? "95" : RequireValue(preset)]);
                if (outExt == ".png") args.Add("-strip");
                break;
            case "image-rotate":
                args.AddRange(["-rotate", RequireValue(preset)]);
                break;
            case "image-strip":
                args.Add("-strip");
                break;
        }

        if (outExt is ".jpg" or ".jpeg" or ".bmp")
        {
            // Formats without transparency: flatten onto white instead of black.
            args.AddRange(["-background", "white", "-alpha", "remove", "-alpha", "off"]);
        }

        args.Add(output);
        return args;
    }

    private static string RequireValue(string? preset)
    {
        if (string.IsNullOrWhiteSpace(preset) || preset.StartsWith('-') && !preset.Skip(1).All(char.IsDigit))
        {
            throw new OrbException(OrbErrorCode.UnsupportedPair, "Missing or invalid option value.");
        }

        return preset.Trim();
    }

    /// <summary>Square tiles, cropped to fill, in a grid as close to square as possible.</summary>
    public static IReadOnlyList<string> CollageArguments(IReadOnlyList<string> inputs, string output)
    {
        var columns = (int)Math.Ceiling(Math.Sqrt(inputs.Count));
        var args = new List<string> { "montage" };
        args.AddRange(Limits);
        args.AddRange(inputs.Select(i => i + "[0]"));
        args.AddRange(["-auto-orient", "-resize", "480x480^", "-gravity", "center", "-extent", "480x480",
            "-tile", $"{columns}x", "-geometry", "+10+10", "-background", "white", output]);
        return args;
    }

    /// <summary>Step 1 of the palette: the main colors as text ("#RRGGBB" in each line).</summary>
    public static IReadOnlyList<string> PaletteColorsArguments(string input, int colors)
    {
        var args = new List<string>(Limits) { input + "[0]", "-auto-orient", "-resize", "256x256", "+dither", "-colors", colors.ToString(System.Globalization.CultureInfo.InvariantCulture), "-unique-colors", "-depth", "8", "txt:-" };
        return args;
    }

    /// <summary>Step 2 of the palette: a swatch per color with its hex code underneath.</summary>
    public static IReadOnlyList<string> PaletteSwatchArguments(IReadOnlyList<string> hexColors, string output)
    {
        var args = new List<string>(Limits);
        foreach (var hex in hexColors)
        {
            args.AddRange(["(", "-size", "200x250", "xc:white", "-fill", hex, "-draw", "roundrectangle 8,8 191,191 14,14",
                "-fill", "#333333", "-font", "Segoe-UI-Semibold", "-pointsize", "24", "-gravity", "south", "-annotate", "+0+16", hex, ")"]);
        }

        args.AddRange(["+append", "-bordercolor", "white", "-border", "16", output]);
        return args;
    }

    private async Task PaletteAsync(EngineJob job, IProgress<double> progress, CancellationToken ct)
    {
        var count = int.TryParse(job.PresetValue, out var c) && c is >= 2 and <= 12 ? c : 6;
        var colors = new List<(string Hex, double Luma)>();
        await Run(job, PaletteColorsArguments(job.Inputs[0], count), ct, line =>
        {
            var m = HexRegex().Match(line);
            if (!m.Success) return;
            var hex = "#" + m.Groups[1].Value.ToUpperInvariant();
            var rgb = Convert.FromHexString(hex[1..]);
            lock (colors) colors.Add((hex, 0.2126 * rgb[0] + 0.7152 * rgb[1] + 0.0722 * rgb[2]));
        }).ConfigureAwait(false);

        if (colors.Count == 0) throw new OrbException(OrbErrorCode.EngineFailed, "No colors found.");
        progress.Report(0.5);

        // Dark to light reads like a designer's swatch card.
        var ordered = colors.OrderBy(x => x.Luma).Select(x => x.Hex).Distinct().ToList();
        await Run(job, PaletteSwatchArguments(ordered, job.TempOutputFile!), ct).ConfigureAwait(false);
    }

    /// <summary>The files in an icon set: name, size in pixels, and for .ico the sizes it contains.</summary>
    public static readonly (string Name, int Size, string? IcoSizes)[] IconSetFiles =
    [
        ("app.ico", 256, "256,128,64,48,32,16"),
        ("favicon.ico", 48, "48,32,16"),
        ("icon-512.png", 512, null),
        ("icon-192.png", 192, null),
        ("apple-touch-icon.png", 180, null),
    ];

    public static IReadOnlyList<string> IconArguments(string input, string output, int size, string? icoSizes)
    {
        // Fit inside the square and pad with transparency, so logos are never cropped.
        var args = new List<string>(Limits) { input + "[0]", "-auto-orient", "-background", "none", "-resize", $"{size}x{size}", "-gravity", "center", "-extent", $"{size}x{size}" };
        if (icoSizes is not null) args.AddRange(["-define", $"icon:auto-resize={icoSizes}"]);
        args.Add(output);
        return args;
    }

    private async Task IconsAsync(EngineJob job, IProgress<double> progress, CancellationToken ct)
    {
        for (var i = 0; i < IconSetFiles.Length; i++)
        {
            var (name, size, ico) = IconSetFiles[i];
            await Run(job, IconArguments(job.Inputs[0], Path.Combine(job.TempOutputDirectory!, name), size, ico), ct).ConfigureAwait(false);
            progress.Report((i + 1.0) / IconSetFiles.Length);
        }
    }

    // "#RRGGBB", or "#RRGGBBAA" for images with transparency; only the color is used.
    [GeneratedRegex(@"#([0-9A-Fa-f]{6})(?:[0-9A-Fa-f]{2})?\b")]
    private static partial Regex HexRegex();

    [GeneratedRegex(@"^(\d{1,3}(\.\d+)?%|\d{1,5}(x\d{1,5})?[!<>^]?|x\d{1,5}[!<>^]?)$")]
    private static partial Regex GeometryRegex();
}
