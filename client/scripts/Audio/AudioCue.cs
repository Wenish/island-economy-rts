namespace IslandEconomyRTS.Client.Audio;

/// <summary>Stable names, the one-shot log and its filters (DD-139). No Godot types, so tests can use it.</summary>
public static class AudioCue
{
    public const int LogCapacity = 200;

    /// <summary>Name an agent can look up: <c>ambience/harbour</c>, or <c>ui/click_2</c> for one variant.</summary>
    public static string Key(SoundId id, int variant = -1)
    {
        var def = SoundCatalog.Get(id);
        if (def.Variants > 1 && variant >= 0)
            return $"{def.Group}/{def.Name}_{Math.Clamp(variant, 0, def.Variants - 1) + 1}";
        return $"{def.Group}/{def.Name}";
    }

    /// <summary>Reads a key written by <see cref="Key"/>. Variant is -1 when the key names the whole sound.</summary>
    public static bool TryParse(string key, out SoundId id, out int variant)
    {
        id = default;
        variant = -1;
        if (string.IsNullOrWhiteSpace(key)) return false;
        key = key.Trim();
        foreach (var def in SoundCatalog.All)
        {
            var stem = $"{def.Group}/{def.Name}";
            if (key == stem)
            {
                id = def.Id;
                return true;
            }
            if (def.Variants <= 1 || !key.StartsWith(stem + "_", StringComparison.Ordinal)) continue;
            if (!int.TryParse(key[(stem.Length + 1)..], out var n) || n < 1 || n > def.Variants) continue;
            id = def.Id;
            variant = n - 1;
            return true;
        }
        return false;
    }

    public static bool Matches(in AudioLogEntry entry, string query, AudioBus? bus, bool playedOnly)
    {
        if (playedOnly && entry.Result != "played") return false;
        if (bus is { } want && SoundCatalog.Get(entry.Id).Bus != want) return false;
        if (string.IsNullOrWhiteSpace(query)) return true;
        query = query.Trim();
        return entry.Key.Contains(query, StringComparison.OrdinalIgnoreCase)
            || entry.Id.ToString().Contains(query, StringComparison.OrdinalIgnoreCase)
            || entry.Source.Contains(query, StringComparison.OrdinalIgnoreCase)
            || entry.Result.Contains(query, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>One line of the audio debug log.</summary>
public readonly record struct AudioLogEntry(
    double Time,
    SoundId Id,
    int Variant,
    string Key,
    string Source,
    string Result,
    float X,
    float Z,
    bool HasPosition);

/// <summary>Ring of the last <see cref="AudioCue.LogCapacity"/> audio events, oldest first.</summary>
public sealed class AudioLog
{
    private readonly AudioLogEntry[] _items = new AudioLogEntry[AudioCue.LogCapacity];
    private int _start;
    private int _count;

    public int Count => _count;
    public int Version { get; private set; }

    public void Add(in AudioLogEntry entry)
    {
        if (_count < _items.Length)
        {
            _items[(_start + _count) % _items.Length] = entry;
            _count++;
        }
        else
        {
            _items[_start] = entry;
            _start = (_start + 1) % _items.Length;
        }
        Version++;
    }

    public void Clear()
    {
        _start = 0;
        _count = 0;
        Version++;
    }

    /// <summary>Oldest first.</summary>
    public AudioLogEntry this[int index] => _items[(_start + index) % _items.Length];

    public List<AudioLogEntry> Filtered(string query, AudioBus? bus, bool playedOnly)
    {
        var list = new List<AudioLogEntry>();
        for (var i = _count - 1; i >= 0; i--)
        {
            var entry = this[i];
            if (AudioCue.Matches(entry, query, bus, playedOnly)) list.Add(entry);
        }
        return list;
    }

    public string Dump(string query, AudioBus? bus, bool playedOnly)
    {
        var lines = new List<string>();
        foreach (var e in Filtered(query, bus, playedOnly))
        {
            var where = e.HasPosition ? $" @ {e.X:0},{e.Z:0}" : "";
            lines.Add($"{e.Time:0.00} {e.Key} {SoundCatalog.Get(e.Id).Bus} {e.Source} {e.Result}{where}");
        }
        return string.Join('\n', lines);
    }
}
