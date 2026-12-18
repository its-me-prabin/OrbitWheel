namespace OrbitWheel.Core;

/// <summary>Broad file categories used to pick compatible actions (PRD: Default wheel contents).</summary>
public enum FileCategory
{
    Unknown = 0,
    Image,
    Video,
    Audio,
    Document,
    Spreadsheet,
    Pdf,
    Archive,
    Presentation,
}

/// <summary>The wheels a trigger tap cycles through: Convert, File tools, Create, Actions (PRD: Trigger model).</summary>
public enum WheelKind
{
    Conversion = 0,
    FileTools = 1,

    /// <summary>Makes something new from the file: GIFs, stickers, collages, photo effects, palettes.</summary>
    Create = 2,
    Actions = 3,
}

public static class WheelKindExtensions
{
    public static string DisplayName(this WheelKind kind) => kind switch
    {
        WheelKind.Conversion => "Convert",
        WheelKind.FileTools => "File tools",
        WheelKind.Create => "Create",
        WheelKind.Actions => "Actions",
        _ => kind.ToString(),
    };

    public const int WheelCount = 4;

    public static WheelKind Next(this WheelKind kind) => (WheelKind)(((int)kind + 1) % WheelCount);
}
