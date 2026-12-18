using System.Text.Json;
using System.Text.Json.Serialization;
using OrbitWheel.Core;

namespace OrbitWheel.Infrastructure;

/// <summary>Loads and saves settings as local JSON, with a backup before any schema migration (NFR-012).</summary>
public sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object _gate = new();

    public SettingsStore() : this(AppPaths.SettingsFile) { }

    public string FilePath { get; } = path;

    public OrbitSettings Load()
    {
        lock (_gate)
        {
            if (!File.Exists(FilePath))
            {
                return new OrbitSettings();
            }

            string text;
            try
            {
                text = File.ReadAllText(FilePath);
            }
            catch (IOException ex)
            {
                Log.Warn($"Settings could not be read, using defaults: {ex.Message}");
                return new OrbitSettings();
            }

            OrbitSettings? settings;
            try
            {
                settings = JsonSerializer.Deserialize<OrbitSettings>(text, Json);
            }
            catch (JsonException ex)
            {
                Backup("corrupt");
                Log.Warn($"Settings file was invalid and was backed up: {ex.Message}");
                return new OrbitSettings();
            }

            settings ??= new OrbitSettings();
            if (settings.SchemaVersion < OrbitSettings.CurrentSchema)
            {
                Backup($"v{settings.SchemaVersion}");
                Migrate(settings);
                SaveCore(settings);
            }

            settings.Normalize();
            return settings;
        }
    }

    public void Save(OrbitSettings settings)
    {
        lock (_gate)
        {
            settings.Normalize();
            SaveCore(settings);
        }
    }

    private void SaveCore(OrbitSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Json));
        File.Move(tmp, FilePath, overwrite: true);
    }

    private void Backup(string tag)
    {
        try
        {
            File.Copy(FilePath, $"{FilePath}.{tag}.{DateTime.Now:yyyyMMddHHmmss}.bak", overwrite: false);
        }
        catch (IOException)
        {
            // A failed backup must not block startup.
        }
    }

    private static void Migrate(OrbitSettings settings)
    {
        // Schema 1 is the first; future migrations go here, one step per version.
        settings.SchemaVersion = OrbitSettings.CurrentSchema;
    }
}
