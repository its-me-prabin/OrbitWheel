using System.Text.Json;

namespace OrbitWheel.Infrastructure;

/// <summary>
/// Local usage counters (PRD: Local measurement): counts only, no names, paths or contents.
/// Shown on the Settings Stats page; exported only when the user chooses to.
/// </summary>
public sealed class StatsStore
{
    private readonly string _path;
    private readonly object _gate = new();
    private Dictionary<string, long> _counters;

    public StatsStore(string? path = null)
    {
        _path = path ?? AppPaths.StatsFile;
        _counters = Load();
    }

    public void Increment(string key, long by = 1)
    {
        lock (_gate)
        {
            _counters[key] = _counters.GetValueOrDefault(key) + by;
            Save();
        }
    }

    public IReadOnlyDictionary<string, long> Snapshot()
    {
        lock (_gate)
        {
            return new SortedDictionary<string, long>(_counters);
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _counters = new();
            Save();
        }
    }

    public void Export(string destination)
    {
        lock (_gate)
        {
            File.WriteAllText(destination, JsonSerializer.Serialize(new SortedDictionary<string, long>(_counters), new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    private Dictionary<string, long> Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                return JsonSerializer.Deserialize<Dictionary<string, long>>(File.ReadAllText(_path)) ?? new();
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
        }

        return new();
    }

    private void Save()
    {
        try
        {
            File.WriteAllText(_path, JsonSerializer.Serialize(_counters));
        }
        catch (IOException)
        {
        }
    }
}
