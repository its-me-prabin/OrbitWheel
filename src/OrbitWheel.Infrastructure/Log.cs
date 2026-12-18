using System.Text;
using OrbitWheel.Core;

namespace OrbitWheel.Infrastructure;

/// <summary>
/// Local, bounded diagnostic log (PRD: Data retention): paths redacted, 10 MB cap per day file,
/// files older than the retention period deleted, never uploaded.
/// </summary>
public static class Log
{
    private const long MaxBytesPerFile = 10L * 1024 * 1024;
    private static readonly object Gate = new();
    private static int _retentionDays = 14;

    public static void Configure(int retentionDays)
    {
        _retentionDays = retentionDays;
        try
        {
            foreach (var f in Directory.EnumerateFiles(AppPaths.LogDirectory, "orbit-*.log"))
            {
                if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-_retentionDays))
                {
                    File.Delete(f);
                }
            }
        }
        catch (IOException)
        {
        }
    }

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message} | {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {PathRedactor.Redact(message)}{Environment.NewLine}";
        lock (Gate)
        {
            try
            {
                var file = Path.Combine(AppPaths.LogDirectory, $"orbit-{DateTime.Now:yyyyMMdd}.log");
                var info = new FileInfo(file);
                if (info.Exists && info.Length > MaxBytesPerFile)
                {
                    return;
                }

                File.AppendAllText(file, line, Encoding.UTF8);
            }
            catch (IOException)
            {
                // Logging must never break a job.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
