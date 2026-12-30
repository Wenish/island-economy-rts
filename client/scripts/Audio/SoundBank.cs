using Godot;

namespace IslandEconomyRTS.Client.Audio;

/// <summary>Loads the sounds of <see cref="SoundCatalog"/> on first use, picks variants and a slight pitch offset.
/// A missing file stays silent.</summary>
public sealed class SoundBank
{
    private readonly AudioStream[]?[] _streams = new AudioStream[]?[SoundCatalog.All.Count];
    private readonly int[] _last = new int[SoundCatalog.All.Count];

    /// <summary>Every sound and its files.</summary>
    public static IReadOnlyList<SoundDefinition> Catalog => SoundCatalog.All;

    public static SoundDefinition Definition(SoundId id) => SoundCatalog.Get(id);

    /// <summary>True when every file of <paramref name="id"/> is there. Loads nothing, so it also works headless.</summary>
    public static bool Exists(SoundId id) => Definition(id).Paths.All(p => ResourceLoader.Exists(p));

    /// <summary>Files of the catalog that are not there.</summary>
    public static IEnumerable<string> MissingFiles() => Catalog.SelectMany(d => d.Paths).Where(p => !ResourceLoader.Exists(p));

    /// <summary>Loads <paramref name="ids"/> ahead of their first use.</summary>
    public void Preload(IEnumerable<SoundId> ids)
    {
        foreach (var id in ids) Streams(id);
    }

    /// <summary>A variant of <paramref name="id"/>, never the same one twice in a row. Null when no file is there.</summary>
    public AudioStream? Next(SoundId id)
    {
        var streams = Streams(id);
        if (streams.Length == 0) return null;
        if (streams.Length == 1) return streams[0];
        var i = (int)id;
        var pick = (_last[i] + 1 + Random.Shared.Next(streams.Length - 1)) % streams.Length;
        _last[i] = pick;
        return streams[pick];
    }

    /// <summary>Variant <paramref name="variant"/> of <paramref name="id"/> (wrapped to the loaded ones), null when missing.</summary>
    public AudioStream? Get(SoundId id, int variant = 0)
    {
        var streams = Streams(id);
        if (streams.Length == 0) return null;
        var pick = Math.Abs(variant) % streams.Length;
        _last[(int)id] = pick;
        return streams[pick];
    }

    /// <summary>Variant index last returned by <see cref="Next"/> or <see cref="Get"/>.</summary>
    public int LastIndex(SoundId id) => _last[(int)id];

    /// <summary>Pitch scale for one start of <paramref name="id"/>.</summary>
    public static float Pitch(SoundId id)
    {
        var range = Definition(id).PitchVariation;
        return range <= 0f ? 1f : 1f + (Random.Shared.NextSingle() * 2f - 1f) * range;
    }

    private AudioStream[] Streams(SoundId id)
    {
        if (_streams[(int)id] is { } loaded) return loaded;
        var def = Definition(id);
        var list = new List<AudioStream>(def.Variants);
        foreach (var path in def.Paths)
        {
            if (!ResourceLoader.Exists(path) || ResourceLoader.Load<AudioStream>(path) is not { } stream)
            {
                GD.PushWarning($"Sound file missing: {path}");
                continue;
            }
            if (stream is AudioStreamOggVorbis ogg && ogg.Loop != def.Loop) ogg.Loop = def.Loop;
            list.Add(stream);
        }
        _last[(int)id] = list.Count > 1 ? Random.Shared.Next(list.Count) : 0;
        return _streams[(int)id] = list.ToArray();
    }
}
