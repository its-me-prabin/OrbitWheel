using OrbitWheel.Core;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.Engines;

/// <summary>
/// Validates inputs, queues jobs, runs them with a parallel limit (FR-034), writes outputs
/// atomically (FR-029), validates them (FR-012) and maps every failure to an error code (FR-036).
/// </summary>
public sealed class JobCoordinator
{
    private readonly Dictionary<string, IEngineAdapter> _adapters;
    private readonly Func<OrbitSettings> _settings;
    private readonly StatsStore? _stats;
    private readonly object _gate = new();
    private readonly Queue<Job> _queue = new();
    private readonly List<Job> _jobs = [];
    private int _running;

    public JobCoordinator(IEnumerable<IEngineAdapter> adapters, Func<OrbitSettings> settings, StatsStore? stats = null)
    {
        _adapters = adapters.ToDictionary(a => a.EngineId, StringComparer.OrdinalIgnoreCase);
        _settings = settings;
        _stats = stats;
    }

    public static JobCoordinator CreateDefault(EngineLocator engines, Func<OrbitSettings> settings, StatsStore? stats)
    {
        Func<string, string> resolve = engines.Resolve;
        return new JobCoordinator(
        [
            new MagickAdapter(resolve),
            new FfmpegAdapter(resolve),
            new SofficeAdapter(resolve),
            new PandocAdapter(resolve),
            new QpdfAdapter(resolve),
            new ZipAdapter(),
            new PdfRenderAdapter(resolve),
            new ComposeAdapter(resolve),
        ], settings, stats);
    }

    /// <summary>Raised on a thread-pool thread when a job is added.</summary>
    public event Action<Job>? JobAdded;

    /// <summary>Raised on a thread-pool thread when a job finishes in any state.</summary>
    public event Action<Job>? JobFinished;

    public IReadOnlyList<Job> Jobs
    {
        get
        {
            lock (_gate) return _jobs.ToList();
        }
    }

    /// <summary>Creates the jobs for an action: one per file, or one for combine actions (merge, ZIP).</summary>
    public IReadOnlyList<Job> Submit(ActionDescriptor action, IReadOnlyList<string> inputs, string? presetValue)
    {
        if (!action.IsProcessing)
        {
            throw new InvalidOperationException("Shell actions are run by the app, not the job coordinator.");
        }

        if (inputs.Count > ActionCatalog.MaxBatchFiles)
        {
            throw new OrbException(OrbErrorCode.TooManyFiles);
        }

        if (inputs.Count < action.MinFiles)
        {
            throw new OrbException(OrbErrorCode.NeedsMoreFiles);
        }

        var jobs = action.Shape == ActionShape.Combine
            ? [new Job(action, inputs, presetValue)]
            : inputs.Select(i => new Job(action, [i], presetValue)).ToList();

        lock (_gate)
        {
            foreach (var job in jobs)
            {
                _jobs.Add(job);
                _queue.Enqueue(job);
            }
        }

        foreach (var job in jobs) JobAdded?.Invoke(job);
        Pump();
        return jobs;
    }

    public void ClearFinished()
    {
        lock (_gate) _jobs.RemoveAll(j => j.IsFinished);
    }

    private void Pump()
    {
        while (true)
        {
            Job next;
            lock (_gate)
            {
                if (_running >= _settings().MaxParallelJobs || _queue.Count == 0) return;
                next = _queue.Dequeue();
                _running++;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await RunAsync(next).ConfigureAwait(false);
                }
                finally
                {
                    lock (_gate) _running--;
                    JobFinished?.Invoke(next);
                    Pump();
                }
            });
        }
    }

    private async Task RunAsync(Job job)
    {
        if (job.CancellationToken.IsCancellationRequested)
        {
            Fail(job, OrbError.From(OrbErrorCode.Canceled), JobStatus.Canceled);
            return;
        }

        job.Status = JobStatus.Running;
        string? tempFile = null;
        string? tempDir = null;

        try
        {
            ValidateInputs(job);
            var settings = _settings();
            var destination = ChooseDestination(job.Inputs[0], settings);

            var engineJob = new EngineJob
            {
                JobId = job.Id,
                Action = job.Action,
                Inputs = job.Inputs,
                PresetValue = job.PresetValue,
                Limits = new ProcessLimits(settings.EngineMemoryLimitMb * 1024L * 1024L, TimeSpan.FromMinutes(settings.EngineTimeLimitMinutes)),
            };

            string finalName;
            if (job.Action.Shape == ActionShape.MultiOutput)
            {
                tempDir = Path.Combine(destination, $".orbit-tmp-{job.Id:N}");
                Directory.CreateDirectory(tempDir);
                File.SetAttributes(tempDir, File.GetAttributes(tempDir) | FileAttributes.Hidden);
                engineJob = engineJob with { TempOutputDirectory = tempDir };
                finalName = OutputNaming.FolderName(job.Inputs[0], job.Action);
            }
            else
            {
                finalName = job.Action.Shape == ActionShape.Combine
                    ? OutputNaming.CombinedFileName(job.Inputs, job.Action)
                    : OutputNaming.FileName(job.Inputs[0], job.Action);
                tempFile = Path.Combine(destination, $".orbit-tmp-{job.Id:N}{Path.GetExtension(finalName)}");
                engineJob = engineJob with { TempOutputFile = tempFile };
            }

            if (!_adapters.TryGetValue(job.Action.EngineId, out var adapter))
            {
                throw new OrbException(OrbErrorCode.EngineMissing, job.Action.EngineId);
            }

            var progress = new Progress<double>(p => job.Progress = p);
            await adapter.RunAsync(engineJob, progress, job.CancellationToken).ConfigureAwait(false);
            job.CancellationToken.ThrowIfCancellationRequested();

            job.OutputPath = tempDir is not null
                ? FinalizeDirectory(tempDir, destination, finalName)
                : FinalizeFile(tempFile!, destination, finalName);
            tempFile = null;
            tempDir = null;

            job.Progress = 1;
            job.Status = JobStatus.Succeeded;
            _stats?.Increment($"actions.{job.Action.Wheel}.{job.Action.Id}");
            Log.Info($"Job {job.Id:N} {job.Action.Id} succeeded");
        }
        catch (OperationCanceledException)
        {
            Fail(job, OrbError.From(OrbErrorCode.Canceled), JobStatus.Canceled);
        }
        catch (OrbException ex) when (ex.Error.Code == OrbErrorCode.Canceled)
        {
            Fail(job, ex.Error, JobStatus.Canceled);
        }
        catch (OrbException ex)
        {
            Fail(job, ex.Error, JobStatus.Failed);
        }
        catch (UnauthorizedAccessException ex)
        {
            Fail(job, OrbError.From(OrbErrorCode.AccessDenied, ex.Message), JobStatus.Failed);
        }
        catch (IOException ex) when (IsDiskFull(ex))
        {
            Fail(job, OrbError.From(OrbErrorCode.DiskFull, ex.Message), JobStatus.Failed);
        }
        catch (Exception ex)
        {
            Log.Error($"Job {job.Id:N} {job.Action.Id} crashed", ex);
            Fail(job, OrbError.From(OrbErrorCode.Unexpected, ex.Message), JobStatus.Failed);
        }
        finally
        {
            TryDeleteFile(tempFile);
            TryDeleteDirectory(tempDir);
        }
    }

    private void Fail(Job job, OrbError error, JobStatus status)
    {
        job.Error = error with { Details = error.Details is null ? null : PathRedactor.Redact(error.Details, job.Inputs) };
        job.Status = status;
        if (status == JobStatus.Failed)
        {
            _stats?.Increment($"failures.{error.CodeText}");
            Log.Warn($"Job {job.Id:N} {job.Action.Id} failed: {error.CodeText} {error.Details}");
        }
    }

    private static void ValidateInputs(Job job)
    {
        foreach (var input in job.Inputs)
        {
            if (Directory.Exists(input) && job.Action.Id == "archive-zip") continue;
            if (!File.Exists(input)) throw new OrbException(OrbErrorCode.FileNotFound);

            var id = FileClassifier.Identify(input);
            if (id.Category != FileCategory.Unknown && !id.SignatureMatches)
            {
                throw new OrbException(OrbErrorCode.TypeMismatch, $"{id.Extension} file detected as {id.DetectedFormat ?? "unknown"}");
            }

            if (!job.Action.Accepts(id)) throw new OrbException(OrbErrorCode.UnsupportedPair);
        }
    }

    /// <summary>Output goes beside the source, or to the fallback folder when that folder can't be written (FR-030).</summary>
    public static string ChooseDestination(string source, OrbitSettings settings)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(source.TrimEnd(Path.DirectorySeparatorChar)))!;
        if (CanWrite(dir)) return dir;

        Directory.CreateDirectory(settings.FallbackFolder);
        if (!CanWrite(settings.FallbackFolder)) throw new OrbException(OrbErrorCode.DestinationUnwritable);
        return settings.FallbackFolder;
    }

    private static bool CanWrite(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, $".orbit-probe-{Guid.NewGuid():N}");
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string FinalizeFile(string temp, string destination, string finalName)
    {
        if (!FileClassifier.OutputLooksValid(temp))
        {
            throw new OrbException(OrbErrorCode.OutputInvalid);
        }

        // Rename without overwrite; if another file appears in between, pick the next free name.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var target = OutputNaming.Unique(destination, finalName);
            try
            {
                File.Move(temp, target, overwrite: false);
                File.SetAttributes(target, File.GetAttributes(target) & ~FileAttributes.Hidden);
                return target;
            }
            catch (IOException) when (File.Exists(target))
            {
            }
        }

        throw new OrbException(OrbErrorCode.OutputInvalid, "Could not claim an output name.");
    }

    private static string FinalizeDirectory(string tempDir, string destination, string finalName)
    {
        if (!Directory.EnumerateFileSystemEntries(tempDir).Any())
        {
            throw new OrbException(OrbErrorCode.OutputInvalid, "No files were produced.");
        }

        var target = OutputNaming.Unique(destination, finalName);
        Directory.Move(tempDir, target);
        File.SetAttributes(target, File.GetAttributes(target) & ~FileAttributes.Hidden);
        return target;
    }

    private static bool IsDiskFull(IOException ex) =>
        (ex.HResult & 0xFFFF) is 0x70 or 0x27; // ERROR_DISK_FULL, ERROR_HANDLE_DISK_FULL

    private static void TryDeleteFile(string? path)
    {
        if (path is null) return;
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void TryDeleteDirectory(string? path)
    {
        if (path is null) return;
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
