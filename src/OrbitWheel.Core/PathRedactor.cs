using System.Text.RegularExpressions;

namespace OrbitWheel.Core;

/// <summary>
/// Redacts file system paths in log text (PRD: Threat model, sensitive names in logs).
/// Known paths become "&lt;path&gt;.ext"; any other drive or UNC path is redacted up to the
/// end of the line or quote, preferring over-redaction to leaking a name.
/// </summary>
public static partial class PathRedactor
{
    [GeneratedRegex(@"(?:\b[A-Za-z]:[\\/]|\\\\)[^""'\r\n<>|]*")]
    private static partial Regex AnyWindowsPath();

    public static string RedactPath(string path)
    {
        var ext = Path.GetExtension(path);
        return string.IsNullOrEmpty(ext) ? "<path>" : $"<path>{ext.ToLowerInvariant()}";
    }

    public static string Redact(string text, IEnumerable<string>? knownPaths = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        if (knownPaths is not null)
        {
            foreach (var p in knownPaths.Where(p => !string.IsNullOrEmpty(p)).OrderByDescending(p => p.Length))
            {
                text = text.Replace(p, RedactPath(p), StringComparison.OrdinalIgnoreCase);
            }
        }

        return AnyWindowsPath().Replace(text, "<path>");
    }
}
