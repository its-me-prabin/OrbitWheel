namespace OrbitWheel.Core;

public enum TriggerKey
{
    Shift,
    Ctrl,
    Alt,
    CapsLock,
}

public enum TriggerMode
{
    /// <summary>Tap the key during a drag (default, keeps the drop effect unchanged; D-1).</summary>
    Tap,
    /// <summary>v1.0 behavior: hold the key while dragging. Changes Explorer's drop effect.</summary>
    Hold,
}

/// <summary>User settings persisted locally (FR-017). Bump <see cref="CurrentSchema"/> and add a migration when changing shape.</summary>
public sealed class OrbitSettings
{
    public const int CurrentSchema = 1;

    public int SchemaVersion { get; set; } = CurrentSchema;
    public TriggerKey TriggerKey { get; set; } = TriggerKey.Shift;
    public TriggerMode TriggerMode { get; set; } = TriggerMode.Tap;
    public int TapMaxMilliseconds { get; set; } = 300;
    public int MaxParallelJobs { get; set; } = 2;
    public string FallbackFolder { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Orbit Wheel");
    public bool StartAtSignIn { get; set; }
    public bool ContextMenuEnabled { get; set; } = true;
    public bool SendToEnabled { get; set; } = true;
    public bool HistoryEnabled { get; set; }
    public bool OnboardingCompleted { get; set; }
    public bool ReplaceExistingWithConfirmation { get; set; }
    public int EngineMemoryLimitMb { get; set; } = 2048;
    public int EngineTimeLimitMinutes { get; set; } = 10;
    public int LogRetentionDays { get; set; } = 14;
    /// <summary>Optional explicit engine paths, by engine id (magick, ffmpeg, soffice, pandoc, qpdf).</summary>
    public Dictionary<string, string> EnginePaths { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Last preset chosen per action (FR-028).</summary>
    public Dictionary<string, string> LastPreset { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Color the wheel by the dragged file's type (images teal, video purple, …) instead of the Windows accent.</summary>
    public bool ColorByFileType { get; set; } = true;
    /// <summary>Opening, cycling and success animations. Off also when Windows animations are off.</summary>
    public bool Animations { get; set; } = true;
    /// <summary>Show the file's thumbnail in the middle of the wheel.</summary>
    public bool HubPreview { get; set; } = true;
    /// <summary>Frosted glass: the wheel blurs and tints what is behind it.</summary>
    public bool Glass { get; set; } = true;
    /// <summary>Play a sound when a job finishes.</summary>
    public bool Sounds { get; set; }
    /// <summary>Actions the user hid from the wheel (FR-035).</summary>
    public HashSet<string> HiddenActions { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public void Normalize()
    {
        MaxParallelJobs = Math.Clamp(MaxParallelJobs, 1, 8);
        TapMaxMilliseconds = Math.Clamp(TapMaxMilliseconds, 150, 800);
        EngineMemoryLimitMb = Math.Clamp(EngineMemoryLimitMb, 256, 16384);
        EngineTimeLimitMinutes = Math.Clamp(EngineTimeLimitMinutes, 1, 240);
        LogRetentionDays = Math.Clamp(LogRetentionDays, 1, 90);
        if (string.IsNullOrWhiteSpace(FallbackFolder))
        {
            FallbackFolder = new OrbitSettings().FallbackFolder;
        }
    }
}
