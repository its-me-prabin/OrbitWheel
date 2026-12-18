using System.ComponentModel;
using System.Runtime.CompilerServices;
using OrbitWheel.Core;

namespace OrbitWheel.Engines;

public enum JobStatus
{
    Queued,
    Running,
    Succeeded,
    Failed,
    Canceled,
}

/// <summary>One unit of work shown in the jobs panel. Raises change notifications for data binding.</summary>
public sealed class Job : INotifyPropertyChanged
{
    private readonly CancellationTokenSource _cts = new();
    private JobStatus _status = JobStatus.Queued;
    private double _progress = -1;
    private string? _outputPath;
    private OrbError? _error;

    internal Job(ActionDescriptor action, IReadOnlyList<string> inputs, string? presetValue)
    {
        Action = action;
        Inputs = inputs;
        PresetValue = presetValue;
        Created = DateTime.Now;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; } = Guid.NewGuid();
    public ActionDescriptor Action { get; }
    public IReadOnlyList<string> Inputs { get; }
    public string? PresetValue { get; }
    public DateTime Created { get; }
    public DateTime? Finished { get; private set; }

    public string Title => Inputs.Count == 1 ? Path.GetFileName(Inputs[0]) : $"{Inputs.Count} files";
    public string ActionLabel => Action.Wheel == WheelKind.Conversion ? $"Convert to {Action.Label}" : Action.Label;
    public string? FidelityNote => Action.FidelityNote;

    public JobStatus Status
    {
        get => _status;
        internal set
        {
            if (Set(ref _status, value))
            {
                if (value is JobStatus.Succeeded or JobStatus.Failed or JobStatus.Canceled) Finished = DateTime.Now;
                OnChanged(nameof(StatusText));
                OnChanged(nameof(IsFinished));
            }
        }
    }

    /// <summary>0 to 1, or -1 when the engine reports no progress.</summary>
    public double Progress
    {
        get => _progress;
        internal set
        {
            if (Set(ref _progress, value)) OnChanged(nameof(StatusText));
        }
    }

    public string? OutputPath
    {
        get => _outputPath;
        internal set => Set(ref _outputPath, value);
    }

    public OrbError? Error
    {
        get => _error;
        internal set
        {
            if (Set(ref _error, value)) OnChanged(nameof(StatusText));
        }
    }

    public bool IsFinished => Status is JobStatus.Succeeded or JobStatus.Failed or JobStatus.Canceled;

    public string StatusText => Status switch
    {
        JobStatus.Queued => "Queued",
        JobStatus.Running => Progress >= 0 ? $"Running {Progress:P0}" : "Running",
        JobStatus.Succeeded => "Done",
        JobStatus.Canceled => "Canceled",
        JobStatus.Failed => Error is null ? "Failed" : $"Failed ({Error.CodeText})",
        _ => Status.ToString(),
    };

    public CancellationToken CancellationToken => _cts.Token;

    public void Cancel()
    {
        if (!IsFinished) _cts.Cancel();
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnChanged(name!);
        return true;
    }

    private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
