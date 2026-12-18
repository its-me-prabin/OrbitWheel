using System.Text.RegularExpressions;
using OrbitWheel.Core;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.Engines;

/// <summary>QPDF adapter for merge, split, rotate and page extraction (Apache 2.0, D-5).</summary>
public sealed partial class QpdfAdapter(Func<string, string> resolveEngine) : IEngineAdapter
{
    public string EngineId => BuiltInActions.Qpdf;

    public Task RunAsync(EngineJob job, IProgress<double> progress, CancellationToken ct)
    {
        var args = BuildArguments(job.Action, job.Inputs, job.TempOutputFile, job.TempOutputDirectory, job.PresetValue);
        return EngineProcess.RunCheckedAsync(
            new ProcessSpec(resolveEngine(EngineId), args),
            job,
            ct,
            exitCodeIsSuccess: code => code is 0 or 3, // 3 = succeeded with warnings
            classifyStdErr: err => err.Contains("password", StringComparison.OrdinalIgnoreCase) ? OrbErrorCode.EncryptedInput : null);
    }

    public static IReadOnlyList<string> BuildArguments(ActionDescriptor action, IReadOnlyList<string> inputs, string? outputFile, string? outputDir, string? preset)
    {
        switch (action.Id)
        {
            case "pdf-merge":
            {
                var args = new List<string> { "--empty", "--pages" };
                args.AddRange(inputs);
                args.AddRange(["--", outputFile!]);
                return args;
            }
            case "pdf-rotate":
            {
                var angle = preset is "+90" or "-90" or "+180" ? preset : "+90";
                return [inputs[0], outputFile!, $"--rotate={angle}"];
            }
            case "pdf-extract":
            {
                var range = (preset ?? "").Replace(" ", "");
                if (!PageRangeRegex().IsMatch(range))
                {
                    throw new OrbException(OrbErrorCode.UnsupportedPair, "Pages must look like 1-3,5 or 2-z.");
                }

                return [inputs[0], "--pages", ".", range, "--", outputFile!];
            }
            case "pdf-split":
            {
                var name = Path.GetFileNameWithoutExtension(inputs[0]);
                return ["--split-pages", inputs[0], Path.Combine(outputDir!, $"{name} p%d.pdf")];
            }
            default:
                throw new OrbException(OrbErrorCode.UnsupportedPair, action.Id);
        }
    }

    [GeneratedRegex(@"^(r?\d+|z)(-(r?\d+|z))?(,(r?\d+|z)(-(r?\d+|z))?)*$")]
    private static partial Regex PageRangeRegex();
}
