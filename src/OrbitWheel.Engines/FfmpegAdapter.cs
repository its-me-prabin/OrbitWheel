using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using OrbitWheel.Core;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.Engines;

/// <summary>
/// FFmpeg adapter. Prefers the Windows Media Foundation H.264 encoder (h264_mf) so an LGPL FFmpeg
/// build can be shipped (D-5); falls back to libx264 or libopenh264 when present.
/// </summary>
public sealed partial class FfmpegAdapter(Func<string, string> resolveEngine) : IEngineAdapter
{
    private HashSet<string>? _encoders;
    private string? _encodersFor;

    public string EngineId => BuiltInActions.Ffmpeg;

    public async Task RunAsync(EngineJob job, IProgress<double> progress, CancellationToken ct)
    {
        var exe = resolveEngine(EngineId);
        var encoders = await GetEncodersAsync(exe).ConfigureAwait(false);

        // The contact sheet spreads its frames over the whole video, so it needs the length first.
        double? probed = job.Action.Id == "create-contact-sheet" ? await ProbeDurationAsync(exe, job, ct).ConfigureAwait(false) : null;
        var args = BuildArguments(job.Action, job.Inputs, job.TempOutputFile!, job.PresetValue, encoders, probed);

        // Output length when the action decides it (clips, loops, slideshows); otherwise read from the input.
        double durationSeconds = ExpectedOutputSeconds(job.Action.Id, job.Inputs.Count, job.PresetValue) ?? 0;
        var cap = InputCapSeconds(job.Action.Id);
        await EngineProcess.RunCheckedAsync(
            new ProcessSpec(exe, args),
            job,
            ct,
            onStdOut: line =>
            {
                // -progress pipe:1 prints key=value lines; out_time_us is the position in microseconds.
                if (durationSeconds <= 0) return;
                var eq = line.IndexOf('=');
                if (eq <= 0) return;
                var key = line[..eq];
                if (key is "out_time_us" or "out_time_ms" &&
                    long.TryParse(line[(eq + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var us))
                {
                    progress.Report(Math.Clamp(us / 1_000_000.0 / durationSeconds, 0, 1));
                }
            },
            onStdErr: line =>
            {
                if (durationSeconds > 0) return;
                var m = DurationRegex().Match(line);
                if (m.Success)
                {
                    var input = TimeSpan.ParseExact(m.Groups[1].Value, @"hh\:mm\:ss\.ff", CultureInfo.InvariantCulture).TotalSeconds;
                    durationSeconds = cap is { } c ? Math.Min(input, c) : input;
                }
            }).ConfigureAwait(false);
    }

    public static IReadOnlyList<string> BuildArguments(ActionDescriptor action, string input, string output, string? preset, ISet<string> encoders) =>
        BuildArguments(action, [input], output, preset, encoders, null);

    public static IReadOnlyList<string> BuildArguments(
        ActionDescriptor action, IReadOnlyList<string> inputs, string output, string? preset, ISet<string> encoders, double? inputSeconds)
    {
        if (action.Wheel == WheelKind.Create)
        {
            return CreateArguments(action, inputs, output, preset, encoders, inputSeconds);
        }

        var input = inputs[0];
        var args = new List<string> { "-hide_banner", "-nostdin", "-n", "-i", input, "-progress", "pipe:1", "-nostats", "-sn", "-dn" };
        var outExt = Path.GetExtension(output).ToLowerInvariant();

        switch (action.Id)
        {
            case "video-mp4":
            case "video-mov":
            case "video-mkv":
                args.AddRange(H264(encoders, "default"));
                args.AddRange(["-c:a", "aac", "-b:a", "160k"]);
                break;
            case "video-webm":
                args.AddRange(["-c:v", Require(encoders, "libvpx-vp9"), "-b:v", "0", "-crf", "32", "-row-mt", "1", "-deadline", "good", "-cpu-used", "4"]);
                args.AddRange(["-c:a", encoders.Contains("libopus") ? "libopus" : Require(encoders, "libvorbis"), "-b:a", "128k"]);
                break;
            case "video-extract-audio":
                args.AddRange(["-vn", "-c:a", Require(encoders, "libmp3lame"), "-q:a", "2"]);
                break;
            case "video-compress":
                args.AddRange(H264(encoders, preset ?? "balanced"));
                args.AddRange(["-c:a", "aac", "-b:a", "128k"]);
                break;
            case "video-resize":
                var height = int.TryParse(preset, out var h) && h is >= 144 and <= 4320 ? h : 1080;
                args.AddRange(["-vf", $"scale=-2:'min({height},ih)'"]);
                args.AddRange(H264(encoders, "default"));
                args.AddRange(["-c:a", "aac", "-b:a", "160k"]);
                break;
            case "video-mute":
                args.AddRange(["-c:v", "copy", "-an"]);
                break;
            case "audio-mp3":
                args.AddRange(["-vn", "-c:a", Require(encoders, "libmp3lame"), "-q:a", "2"]);
                break;
            case "audio-wav":
                args.AddRange(["-vn", "-c:a", "pcm_s16le"]);
                break;
            case "audio-flac":
                args.AddRange(["-vn", "-c:a", "flac"]);
                break;
            case "audio-aac":
                args.AddRange(["-vn", "-c:a", "aac", "-b:a", "192k"]);
                break;
            case "audio-ogg":
                args.AddRange(["-vn", "-c:a", Require(encoders, "libvorbis"), "-q:a", "5"]);
                break;
            case "audio-compress":
                var bitrate = preset is { } p && BitrateRegex().IsMatch(p) ? p : "128k";
                args.AddRange(["-vn", "-c:a", Require(encoders, "libmp3lame"), "-b:a", bitrate]);
                break;
            default:
                throw new OrbException(OrbErrorCode.UnsupportedPair, action.Id);
        }

        if (outExt is ".mp4" or ".mov" or ".m4a")
        {
            args.AddRange(["-movflags", "+faststart"]);
        }

        args.Add(output);
        return args;
    }

    /// <summary>H.264 video arguments for a quality preset: default, balanced, small, high.</summary>
    private static IEnumerable<string> H264(ISet<string> encoders, string quality)
    {
        if (encoders.Contains("h264_mf"))
        {
            var bitrate = quality switch { "small" => "1500k", "balanced" => "4000k", "high" => "8000k", _ => "8000k" };
            return ["-c:v", "h264_mf", "-b:v", bitrate, "-pix_fmt", "yuv420p"];
        }

        if (encoders.Contains("libx264"))
        {
            var crf = quality switch { "small" => "28", "balanced" => "24", "high" => "20", _ => "20" };
            return ["-c:v", "libx264", "-preset", "medium", "-crf", crf, "-pix_fmt", "yuv420p"];
        }

        if (encoders.Contains("libopenh264"))
        {
            var bitrate = quality switch { "small" => "1500k", "balanced" => "4000k", _ => "8000k" };
            return ["-c:v", "libopenh264", "-b:v", bitrate, "-pix_fmt", "yuv420p"];
        }

        throw new OrbException(OrbErrorCode.EngineFailed, "This FFmpeg build has no H.264 encoder (h264_mf, libx264 or libopenh264).");
    }

    private static string Require(ISet<string> encoders, string name) =>
        encoders.Contains(name)
            ? name
            : throw new OrbException(OrbErrorCode.EngineFailed, $"This FFmpeg build has no {name} encoder.");

    private async Task<ISet<string>> GetEncodersAsync(string exe)
    {
        if (_encoders is not null && _encodersFor == exe) return _encoders;

        var set = new HashSet<string>(StringComparer.Ordinal);
        using var p = Process.Start(new ProcessStartInfo(exe, ["-hide_banner", "-encoders"])
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        });
        if (p is not null)
        {
            var text = await p.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
            await p.WaitForExitAsync().ConfigureAwait(false);
            foreach (Match m in EncoderLineRegex().Matches(text))
            {
                set.Add(m.Groups[1].Value);
            }
        }

        _encoders = set;
        _encodersFor = exe;
        return set;
    }

    [GeneratedRegex(@"Duration:\s*(\d{2}:\d{2}:\d{2}\.\d{2})")]
    private static partial Regex DurationRegex();

    [GeneratedRegex(@"^\s[VAS][A-Z.]{5}\s+(\S+)", RegexOptions.Multiline)]
    private static partial Regex EncoderLineRegex();

    [GeneratedRegex(@"^\d{2,3}k$")]
    private static partial Regex BitrateRegex();
}
