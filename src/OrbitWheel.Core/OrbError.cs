namespace OrbitWheel.Core;

/// <summary>Stable error codes (FR-036): 1xxx intake, 2xxx engine, 3xxx output, 4xxx system.</summary>
public enum OrbErrorCode
{
    NoFilePath = 1001,
    UnsupportedPair = 1002,
    TypeMismatch = 1003,
    FileNotFound = 1004,
    TooManyFiles = 1005,
    NeedsMoreFiles = 1006,

    EngineMissing = 2001,
    EngineFailed = 2002,
    EngineLimitExceeded = 2003,
    EngineIntegrityFailed = 2004,
    EncryptedInput = 2005,

    OutputInvalid = 3001,
    DestinationUnwritable = 3002,
    UnsafeArchiveEntry = 3003,
    ArchiveLimitExceeded = 3004,

    DiskFull = 4001,
    Canceled = 4002,
    AccessDenied = 4003,
    Unexpected = 4999,
}

public sealed record OrbError(OrbErrorCode Code, string Message, string NextStep, string? Details = null)
{
    public string CodeText => $"ORB-{(int)Code}";

    public override string ToString() => $"{CodeText}: {Message}";

    public static OrbError From(OrbErrorCode code, string? details = null) => code switch
    {
        OrbErrorCode.NoFilePath => new(code, "This app didn't share a file.", "Open the drop window or right-click the file in File Explorer.", details),
        OrbErrorCode.UnsupportedPair => new(code, "This action isn't available for this file type.", "Pick another action from the wheel.", details),
        OrbErrorCode.TypeMismatch => new(code, "The file's contents don't match its extension, so it was not processed.", "Check where the file came from, or rename it to its real type.", details),
        OrbErrorCode.FileNotFound => new(code, "The file could not be found.", "It may have been moved, deleted, or be a cloud placeholder that is not downloaded.", details),
        OrbErrorCode.TooManyFiles => new(code, "Too many files at once.", "Orbit Wheel handles up to 100 files per batch.", details),
        OrbErrorCode.NeedsMoreFiles => new(code, "This action needs at least two files.", "Select two or more files and try again.", details),
        OrbErrorCode.EngineMissing => new(code, "The engine for this action isn't installed.", "Open Settings > Engines to see how to add it.", details),
        OrbErrorCode.EngineFailed => new(code, "The conversion engine reported an error.", "Open Details in the jobs panel. The file may be damaged or use an unsupported codec.", details),
        OrbErrorCode.EngineLimitExceeded => new(code, "The job hit its time or memory limit and was stopped.", "Try a smaller file, or raise the limits in Settings.", details),
        OrbErrorCode.EngineIntegrityFailed => new(code, "A bundled engine failed its integrity check and was not run.", "Reinstall Orbit Wheel to restore the engine.", details),
        OrbErrorCode.EncryptedInput => new(code, "The file is password-protected.", "Remove the password in its original app, then try again.", details),
        OrbErrorCode.OutputInvalid => new(code, "The result didn't pass its validation check, so it was discarded.", "Try another target format. Your original file is unchanged.", details),
        OrbErrorCode.DestinationUnwritable => new(code, "The output folder can't be written to.", "Choose a fallback folder in Settings > General.", details),
        OrbErrorCode.UnsafeArchiveEntry => new(code, "The archive contains an entry that points outside its folder, so extraction stopped.", "Don't trust this archive.", details),
        OrbErrorCode.ArchiveLimitExceeded => new(code, "The archive is too large or has too many entries to extract safely.", "Extract it with a dedicated archive tool if you trust it.", details),
        OrbErrorCode.DiskFull => new(code, "There isn't enough disk space to finish.", "Free some space and try again.", details),
        OrbErrorCode.Canceled => new(code, "Canceled.", "Your original file is unchanged.", details),
        OrbErrorCode.AccessDenied => new(code, "Windows denied access to the file or folder.", "Check the file isn't open elsewhere and that you have permission.", details),
        _ => new(OrbErrorCode.Unexpected, "Something went wrong.", "Open Details in the jobs panel.", details),
    };
}

public sealed class OrbException(OrbError error) : Exception(error.ToString())
{
    public OrbError Error { get; } = error;

    public OrbException(OrbErrorCode code, string? details = null) : this(OrbError.From(code, details)) { }
}
