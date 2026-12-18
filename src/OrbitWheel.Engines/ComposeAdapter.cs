using OrbitWheel.Core;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.Engines;

/// <summary>
/// Background: puts a picture on a background with rounded corners and a shadow, as chosen in the editor.
/// Two steps, each a child process inside the job's limits (FR-024):
/// 1. ImageMagick reads the picture (any format it supports, HEIC included), turns it upright and saves a PNG.
/// 2. "OrbitWheel.exe --compose-background" draws the result with the same code as the editor's preview.
/// </summary>
public sealed class ComposeAdapter(Func<string, string> resolveEngine) : IEngineAdapter
{
    public string EngineId => BuiltInActions.Compose;

    public async Task RunAsync(EngineJob job, IProgress<double> progress, CancellationToken ct)
    {
        var spec = BackgroundSpec.Parse(job.PresetValue);
        var work = Path.Combine(AppPaths.WorkDirectory, $"compose-{job.JobId:N}");
        Directory.CreateDirectory(work);
        try
        {
            var upright = Path.Combine(work, "upright.png");
            await EngineProcess.RunCheckedAsync(
                MagickAdapter.Spec(resolveEngine(BuiltInActions.Magick), MagickAdapter.UprightPngArguments(job.Inputs[0], upright)), job, ct)
                .ConfigureAwait(false);
            progress.Report(0.4);

            await EngineProcess.RunCheckedAsync(
                new ProcessSpec(resolveEngine(EngineId), BuildArguments(spec, upright, job.TempOutputFile!)), job, ct)
                .ConfigureAwait(false);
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

    public static IReadOnlyList<string> BuildArguments(BackgroundSpec spec, string uprightPng, string output) =>
        ["--compose-background", spec.ToString(), uprightPng, output];
}
