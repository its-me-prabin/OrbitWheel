using System.Globalization;
using OrbitWheel.Core;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.Engines;

/// <summary>Create wheel actions made with FFmpeg: GIF, sticker, boomerang, contact sheet, slideshow, waveforms.</summary>
public sealed partial class FfmpegAdapter
{
    /// <summary>The wheel's waveform color (a blue that reads on light and dark backgrounds).</summary>
    private const string WaveColor = "0x4F8EF7";

    public const int GifMaxSeconds = 30;
    public const int StickerSeconds = 6;
    public const int BoomerangSeconds = 2;
    public const int BoomerangLoops = 3;

    private static IReadOnlyList<string> CreateArguments(
        ActionDescriptor action, IReadOnlyList<string> inputs, string output, string? preset, ISet<string> encoders, double? inputSeconds)
    {
        var args = new List<string> { "-hide_banner", "-nostdin", "-n" };
        void Input(string path, params string[] before)
        {
            args.AddRange(before);
            args.AddRange(["-i", path]);
        }

        void Progress() => args.AddRange(["-progress", "pipe:1", "-nostats"]);

        switch (action.Id)
        {
            case "create-gif":
            {
                var width = Bounded(preset, 160, 1080, 480);
                Input(inputs[0], "-t", Int(GifMaxSeconds));
                Progress();
                // Two-pass palette in one filter graph: far better colors than GIF's default palette.
                args.AddRange(["-vf", $"fps=12,scale={width}:-2:flags=lanczos,split[a][b];[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=4", "-loop", "0"]);
                break;
            }

            case "create-sticker":
                Input(inputs[0], "-t", Int(StickerSeconds));
                Progress();
                args.AddRange(["-vf", "fps=15,scale=512:512:force_original_aspect_ratio=decrease", "-an",
                    "-c:v", Require(encoders, "libwebp_anim"), "-quality", "75", "-loop", "0"]);
                break;

            case "create-boomerang":
            {
                Input(inputs[0], "-t", Int(BoomerangSeconds));
                Progress();
                var frames = BoomerangSeconds * 2 * 30;
                args.AddRange(["-filter_complex",
                    $"[0:v]fps=30,scale=-2:'min(1080,ih)',setpts=PTS-STARTPTS,split[f][b];[b]reverse[r];[f][r]concat=n=2:v=1:a=0,loop=loop={BoomerangLoops - 1}:size={frames}[v]",
                    "-map", "[v]", "-an"]);
                args.AddRange(H264(encoders, "high"));
                args.AddRange(["-movflags", "+faststart"]);
                break;
            }

            case "create-contact-sheet":
            {
                var grid = Bounded(preset, 2, 6, 4);
                var seconds = inputSeconds is > 0 ? inputSeconds.Value : 60;
                var interval = Math.Max(0.04, seconds / (grid * grid));
                Input(inputs[0]);
                args.AddRange(["-vf", $"fps=1/{interval.ToString("0.###", CultureInfo.InvariantCulture)},scale=320:-2,tile={grid}x{grid}:padding=6:margin=12:color=white",
                    "-frames:v", "1", "-update", "1"]);
                break;
            }

            case "create-slideshow":
            {
                var seconds = Bounded(preset, 1, 10, 3);
                var frames = seconds * 30;
                var fadeOut = (seconds - 0.4).ToString("0.0", CultureInfo.InvariantCulture);
                foreach (var image in inputs) Input(image);
                Progress();

                // Each photo: fit into 1080p on black, a slow 8% zoom toward the center, fade in and out.
                var graph = new System.Text.StringBuilder();
                for (var i = 0; i < inputs.Count; i++)
                {
                    graph.Append(CultureInfo.InvariantCulture,
                        $"[{i}:v]scale=1920:1080:force_original_aspect_ratio=decrease,pad=1920:1080:(ow-iw)/2:(oh-ih)/2:color=black,setsar=1,scale=3840:2160," +
                        $"zoompan=z='min(zoom+0.0008,1.08)':d={frames}:x='iw/2-(iw/zoom/2)':y='ih/2-(ih/zoom/2)':s=1920x1080:fps=30," +
                        $"fade=t=in:st=0:d=0.4,fade=t=out:st={fadeOut}:d=0.4[v{i}];");
                }

                for (var i = 0; i < inputs.Count; i++) graph.Append(CultureInfo.InvariantCulture, $"[v{i}]");
                graph.Append(CultureInfo.InvariantCulture, $"concat=n={inputs.Count}:v=1:a=0,format=yuv420p[v]");
                args.AddRange(["-filter_complex", graph.ToString(), "-map", "[v]"]);
                args.AddRange(H264(encoders, "high"));
                args.AddRange(["-movflags", "+faststart"]);
                break;
            }

            case "create-waveform":
            case "create-video-waveform":
                Input(inputs[0]);
                args.AddRange(["-filter_complex", $"[0:a:0]showwavespic=s=1920x400:colors={WaveColor}:split_channels=0", "-frames:v", "1"]);
                break;

            case "create-wave-video":
                Input(inputs[0]);
                Progress();
                args.AddRange(["-filter_complex", $"[0:a:0]showwaves=s=1280x720:mode=cline:colors={WaveColor}:rate=30,format=yuv420p[v]",
                    "-map", "[v]", "-map", "0:a:0"]);
                args.AddRange(H264(encoders, "balanced"));
                args.AddRange(["-c:a", "aac", "-b:a", "160k", "-shortest", "-movflags", "+faststart"]);
                break;

            default:
                throw new OrbException(OrbErrorCode.UnsupportedPair, action.Id);
        }

        args.AddRange(["-sn", "-dn", output]);
        return args;
    }

    /// <summary>Seconds of output when the action fixes it, for the progress bar.</summary>
    private static double? ExpectedOutputSeconds(string actionId, int inputCount, string? preset) => actionId switch
    {
        "create-boomerang" => BoomerangSeconds * 2 * BoomerangLoops,
        "create-slideshow" => inputCount * Bounded(preset, 1, 10, 3),
        _ => null,
    };

    /// <summary>Actions that only read the start of the input.</summary>
    private static double? InputCapSeconds(string actionId) => actionId switch
    {
        "create-gif" => GifMaxSeconds,
        "create-sticker" => StickerSeconds,
        _ => null,
    };

    private async Task<double?> ProbeDurationAsync(string ffmpegExe, EngineJob job, CancellationToken ct)
    {
        var ffprobe = Path.Combine(Path.GetDirectoryName(ffmpegExe)!, "ffprobe.exe");
        if (!File.Exists(ffprobe)) return null;

        string? text = null;
        var spec = new ProcessSpec(ffprobe, ["-v", "error", "-show_entries", "format=duration", "-of", "default=nw=1:nk=1", job.Inputs[0]]);
        var outcome = await ProcessRunner.RunAsync(spec, job.Limits, line => text ??= line, null, ct).ConfigureAwait(false);
        return outcome.ExitCode == 0 && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? seconds
            : null;
    }

    private static int Bounded(string? value, int min, int max, int fallback) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var v) && v >= min && v <= max ? v : fallback;

    private static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);
}
