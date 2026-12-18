namespace OrbitWheel.Infrastructure;

/// <summary>Where Orbit Wheel keeps its local data. Nothing is stored anywhere else.</summary>
public static class AppPaths
{
    public static string AppDirectory { get; } = AppContext.BaseDirectory;

    /// <summary>Bundled engines live here, each in its own folder (tools\ffmpeg, tools\imagemagick, …).</summary>
    public static string ToolsDirectory { get; } = FindToolsDirectory();

    private static string FindToolsDirectory()
    {
        var local = Path.Combine(AppDirectory, "tools");
#if DEBUG
        // Development builds use the repository's tools folder (filled by packaging\Get-Engines.ps1),
        // so engines aren't copied into every bin folder. Release builds only use their own folder.
        for (var dir = new DirectoryInfo(AppDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "OrbitWheel.sln")))
            {
                var repoTools = Path.Combine(dir.FullName, "tools");
                if (Directory.Exists(repoTools)) return repoTools;
            }
        }
#endif
        return local;
    }

    public static string RoamingDirectory { get; } = Ensure(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OrbitWheel"));

    public static string LocalDirectory { get; } = Ensure(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OrbitWheel"));

    public static string SettingsFile => Path.Combine(RoamingDirectory, "settings.json");
    public static string StatsFile => Path.Combine(LocalDirectory, "stats.json");
    public static string LogDirectory => Ensure(Path.Combine(LocalDirectory, "logs"));
    public static string WorkDirectory => Ensure(Path.Combine(LocalDirectory, "work"));

    public static string Ensure(string dir)
    {
        Directory.CreateDirectory(dir);
        return dir;
    }
}
