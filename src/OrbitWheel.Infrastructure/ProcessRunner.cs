using System.Diagnostics;
using System.Text;

namespace OrbitWheel.Infrastructure;

/// <summary>A process to start: an absolute executable path and an argument list, never a shell string (FR-009).</summary>
public sealed record ProcessSpec(string ExecutablePath, IReadOnlyList<string> Arguments)
{
    public string? WorkingDirectory { get; init; }
    public IReadOnlyDictionary<string, string>? Environment { get; init; }
}

public sealed record ProcessLimits(long MemoryBytes, TimeSpan TimeLimit);

public sealed record ProcessOutcome(int ExitCode, bool Canceled, bool TimedOut, bool HitMemoryLimit, string StdErrTail);

/// <summary>Runs an engine inside a Job Object with memory and time limits; cancellation kills the whole job.</summary>
public static class ProcessRunner
{
    private const int TailLines = 60;

    public static async Task<ProcessOutcome> RunAsync(
        ProcessSpec spec,
        ProcessLimits limits,
        Action<string>? onStdOut,
        Action<string>? onStdErr,
        CancellationToken cancellationToken)
    {
        if (!Path.IsPathFullyQualified(spec.ExecutablePath))
        {
            throw new ArgumentException("Engines must be started from an absolute path.", nameof(spec));
        }

        var psi = new ProcessStartInfo(spec.ExecutablePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = spec.WorkingDirectory ?? Path.GetTempPath(),
        };
        foreach (var arg in spec.Arguments)
        {
            psi.ArgumentList.Add(arg);
        }

        if (spec.Environment is not null)
        {
            foreach (var (k, v) in spec.Environment)
            {
                psi.Environment[k] = v;
            }
        }

        var tail = new Queue<string>();
        void AddTail(string line)
        {
            lock (tail)
            {
                tail.Enqueue(line);
                while (tail.Count > TailLines) tail.Dequeue();
            }
        }

        using var job = new JobObject(limits.MemoryBytes);
        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) onStdOut?.Invoke(e.Data); };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            AddTail(e.Data);
            onStdErr?.Invoke(e.Data);
        };

        process.Start();
        try
        {
            job.Assign(process.Handle);
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not assign engine to job object: {ex.Message}");
        }

        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeout = new CancellationTokenSource(limits.TimeLimit);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        var canceled = false;
        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            canceled = cancellationToken.IsCancellationRequested;
            timedOut = !canceled;
            job.Terminate();
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }

            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        }

        // Flush remaining async output.
        process.WaitForExit();

        string tailText;
        lock (tail)
        {
            tailText = string.Join(Environment.NewLine, tail);
        }

        return new ProcessOutcome(process.ExitCode, canceled, timedOut, job.HitMemoryLimit(), tailText);
    }
}
