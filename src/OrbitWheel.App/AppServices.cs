using OrbitWheel.Core;
using OrbitWheel.Engines;
using OrbitWheel.Infrastructure;
using OrbitWheel.Windows;

namespace OrbitWheel.App;

/// <summary>The app's long-lived services, created once at startup.</summary>
public sealed class AppServices
{
    public static AppServices Current { get; private set; } = null!;

    public AppServices()
    {
        Store = new SettingsStore();
        Settings = Store.Load();
        Log.Configure(Settings.LogRetentionDays);
        Stats = new StatsStore();
        Engines = new EngineLocator(() => Settings);
        Catalog = ActionCatalog.CreateDefault(Engines.IsAvailable);
        Jobs = JobCoordinator.CreateDefault(Engines, () => Settings, Stats);
        Current = this;
    }

    public SettingsStore Store { get; }
    public OrbitSettings Settings { get; }
    public StatsStore Stats { get; }
    public EngineLocator Engines { get; }
    public ActionCatalog Catalog { get; }
    public JobCoordinator Jobs { get; }

    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "OrbitWheel.exe");

    public void SaveSettings() => Store.Save(Settings);

    /// <summary>Identifies a file for the wheel without forcing a cloud placeholder to download.</summary>
    public static FileIdentity IdentifyForUi(string path)
    {
        if (Directory.Exists(path))
        {
            return new FileIdentity(path, "", FileCategory.Unknown, false, "folder");
        }

        try
        {
            var attributes = (int)File.GetAttributes(path);
            const int Offline = 0x1000, RecallOnOpen = 0x40000, RecallOnDataAccess = 0x400000;
            if ((attributes & (Offline | RecallOnOpen | RecallOnDataAccess)) != 0)
            {
                var ext = Path.GetExtension(path);
                return new FileIdentity(path, ext, FileClassifier.CategoryForExtension(ext), false, "cloud placeholder");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return FileClassifier.Identify(path);
    }
}
