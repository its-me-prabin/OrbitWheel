using OrbitWheel.Core;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.Engines;

/// <summary>Everything an adapter needs to run one job. Outputs are always written to temp paths first (FR-029).</summary>
public sealed record EngineJob
{
    public required Guid JobId { get; init; }
    public required ActionDescriptor Action { get; init; }
    public required IReadOnlyList<string> Inputs { get; init; }
    /// <summary>The chosen preset's value, or the user's input for presets that ask for one.</summary>
    public string? PresetValue { get; init; }
    /// <summary>For single-output actions: the temp file to write.</summary>
    public string? TempOutputFile { get; init; }
    /// <summary>For multi-output actions: the temp folder to fill.</summary>
    public string? TempOutputDirectory { get; init; }
    public required ProcessLimits Limits { get; init; }
}

/// <summary>Engine adapter contract (PRD: Engine adapter contract). Adapters never build shell command strings.</summary>
public interface IEngineAdapter
{
    string EngineId { get; }

    Task RunAsync(EngineJob job, IProgress<double> progress, CancellationToken cancellationToken);
}

/// <summary>Shared helper: run a process spec and turn its outcome into an <see cref="OrbException"/> on failure.</summary>
internal static class EngineProcess
{
    public static async Task RunCheckedAsync(
        ProcessSpec spec,
        EngineJob job,
        CancellationToken ct,
        Action<string>? onStdOut = null,
        Action<string>? onStdErr = null,
        Func<int, bool>? exitCodeIsSuccess = null,
        Func<string, OrbErrorCode?>? classifyStdErr = null)
    {
        var outcome = await ProcessRunner.RunAsync(spec, job.Limits, onStdOut, onStdErr, ct).ConfigureAwait(false);
        if (outcome.Canceled)
        {
            throw new OrbException(OrbErrorCode.Canceled);
        }

        if (outcome.TimedOut || (outcome.ExitCode != 0 && outcome.HitMemoryLimit))
        {
            throw new OrbException(OrbErrorCode.EngineLimitExceeded, outcome.StdErrTail);
        }

        var ok = exitCodeIsSuccess?.Invoke(outcome.ExitCode) ?? outcome.ExitCode == 0;
        if (!ok)
        {
            var known = classifyStdErr?.Invoke(outcome.StdErrTail);
            var paths = job.Inputs.Concat([job.TempOutputFile ?? "", job.TempOutputDirectory ?? ""]);
            throw new OrbException(known ?? OrbErrorCode.EngineFailed,
                $"Exit code {outcome.ExitCode}{Environment.NewLine}{PathRedactor.Redact(outcome.StdErrTail, paths)}");
        }
    }
}
