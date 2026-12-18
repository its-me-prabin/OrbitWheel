using OrbitWheel.Core;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.Engines;

/// <summary>Pandoc adapter for Markdown in and out. Runs with --sandbox so documents cannot read other files or the network.</summary>
public sealed class PandocAdapter(Func<string, string> resolveEngine) : IEngineAdapter
{
    public string EngineId => BuiltInActions.Pandoc;

    public Task RunAsync(EngineJob job, IProgress<double> progress, CancellationToken ct) =>
        EngineProcess.RunCheckedAsync(
            new ProcessSpec(resolveEngine(EngineId), BuildArguments(job.Inputs[0], job.TempOutputFile!)),
            job,
            ct);

    public static IReadOnlyList<string> BuildArguments(string input, string output)
    {
        var from = Path.GetExtension(input).ToLowerInvariant() switch
        {
            ".md" or ".markdown" or ".txt" => "markdown",
            ".docx" => "docx",
            ".odt" => "odt",
            ".html" or ".htm" => "html",
            ".rtf" => "rtf",
            var other => throw new OrbException(OrbErrorCode.UnsupportedPair, other),
        };

        var to = Path.GetExtension(output).ToLowerInvariant() switch
        {
            ".md" => "gfm",
            ".html" => "html",
            ".docx" => "docx",
            ".odt" => "odt",
            ".txt" => "plain",
            var other => throw new OrbException(OrbErrorCode.UnsupportedPair, other),
        };

        var args = new List<string> { "--sandbox", "-f", from, "-t", to };
        if (to == "html") args.Add("--standalone");
        args.AddRange(["-o", output, "--", input]);
        return args;
    }
}
