using System.Collections.Concurrent;
using System.Text.Json;

namespace MopDisk.Core.Ai;

public interface IAiAnswerCache
{
    bool TryGet(string key, out AiAnswer? answer);
    void Set(string key, AiAnswer answer);
}

/// <summary>Cache des réponses en mémoire, sauvegardé dans un fichier JSON (si un chemin est donné).</summary>
public sealed class AiAnswerCache : IAiAnswerCache
{
    private const int MaxEntries = 2000;
    private readonly ConcurrentDictionary<string, AiAnswer> _entries;
    private readonly string? _filePath;
    private readonly object _saveLock = new();

    public AiAnswerCache(string? filePath = null)
    {
        _filePath = filePath;
        _entries = new ConcurrentDictionary<string, AiAnswer>(Load(filePath));
    }

    public int Count => _entries.Count;

    public bool TryGet(string key, out AiAnswer? answer)
    {
        var found = _entries.TryGetValue(key, out var a);
        answer = a;
        return found;
    }

    public void Set(string key, AiAnswer answer)
    {
        if (_entries.Count >= MaxEntries) _entries.Clear(); // simple : on repart de zéro
        _entries[key] = answer;
        Save();
    }

    public void Clear()
    {
        _entries.Clear();
        Save();
    }

    private void Save()
    {
        if (_filePath is null) return;
        lock (_saveLock)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
                File.WriteAllText(_filePath, JsonSerializer.Serialize(_entries));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Le cache n'est qu'une optimisation.
            }
        }
    }

    private static Dictionary<string, AiAnswer> Load(string? filePath)
    {
        try
        {
            if (filePath is not null && File.Exists(filePath))
                return JsonSerializer.Deserialize<Dictionary<string, AiAnswer>>(File.ReadAllText(filePath)) ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }
        return [];
    }
}
