using System.Globalization;
using OrbitWheel.Core;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.Engines;

/// <summary>
/// PDF to PNG or JPG, one image per page, using Windows' built-in PDF renderer. Rendering runs in
/// "OrbitWheel.exe --render-pdf", a child process inside the usual Job Object limits (FR-024).
/// Windows can't open AES-256 encrypted PDFs; when no password is needed to open one, QPDF makes a
/// temporary decrypted copy (what any PDF reader does to display it) and that copy is rendered.
/// </summary>
public sealed class PdfRenderAdapter(Func<string, string> resolveEngine) : IEngineAdapter
{
    /// <summary>Exit code of the render process for encryption Windows can't open.</summary>
    public const int ExitUnsupportedEncryption = 4;

    public string EngineId => BuiltInActions.PdfRender;

    public async Task RunAsync(EngineJob job, IProgress<double> progress, CancellationToken ct)
    {
        var input = job.Inputs[0];
        if (await RenderAsync(job, input, progress, ct).ConfigureAwait(false) != ExitUnsupportedEncryption)
        {
            return;
        }

        // Same file name in a private folder, so the pages keep the original name.
        var work = Path.Combine(AppPaths.WorkDirectory, $"pdf-{job.JobId:N}");
        Directory.CreateDirectory(work);
        try
        {
            var decrypted = Path.Combine(work, Path.GetFileName(input));
            var qpdf = resolveEngine(BuiltInActions.Qpdf);
            await EngineProcess.RunCheckedAsync(
                new ProcessSpec(qpdf, ["--decrypt", "--", input, decrypted]),
                job,
                ct,
                exitCodeIsSuccess: code => code is 0 or 3, // 3 = finished with warnings
                classifyStdErr: err => err.Contains("password", StringComparison.OrdinalIgnoreCase) ? OrbErrorCode.EncryptedInput : null)
                .ConfigureAwait(false);

            if (await RenderAsync(job, decrypted, progress, ct).ConfigureAwait(false) == ExitUnsupportedEncryption)
            {
                throw new OrbException(OrbErrorCode.EncryptedInput);
            }
        }
        finally
        {
            try
            {
                Directory.Delete(work, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private async Task<int> RenderAsync(EngineJob job, string input, IProgress<double> progress, CancellationToken ct)
    {
        var exitCode = 0;
        var spec = new ProcessSpec(resolveEngine(EngineId), BuildArguments(job.Action, input, job.TempOutputDirectory!, job.PresetValue));
        await EngineProcess.RunCheckedAsync(
            spec,
            job,
            ct,
            onStdOut: line =>
            {
                // The renderer prints "page N/M" after each page.
                var parts = line.Split(' ', '/');
                if (parts.Length == 3 && parts[0] == "page" &&
                    int.TryParse(parts[1], CultureInfo.InvariantCulture, out var n) &&
                    int.TryParse(parts[2], CultureInfo.InvariantCulture, out var total) && total > 0)
                {
                    progress.Report((double)n / total);
                }
            },
            exitCodeIsSuccess: code =>
            {
                exitCode = code;
                return code is 0 or ExitUnsupportedEncryption;
            },
            classifyStdErr: err => err.Contains("password", StringComparison.OrdinalIgnoreCase) ? OrbErrorCode.EncryptedInput : null)
            .ConfigureAwait(false);
        return exitCode;
    }

    public static IReadOnlyList<string> BuildArguments(ActionDescriptor action, string input, string outDir, string? preset)
    {
        var format = action.OutputExtension switch
        {
            ".png" => "png",
            ".jpg" => "jpg",
            _ => throw new OrbException(OrbErrorCode.UnsupportedPair, action.Id),
        };

        var dpi = int.TryParse(preset, NumberStyles.None, CultureInfo.InvariantCulture, out var d) && d is >= 36 and <= 600 ? d : 150;
        return ["--render-pdf", input, outDir, format, dpi.ToString(CultureInfo.InvariantCulture)];
    }
}
