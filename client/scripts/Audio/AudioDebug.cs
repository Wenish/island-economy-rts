namespace IslandEconomyRTS.Client.Audio;

/// <summary>Session state of the audio debug panel (DD-139): recording, counters and solo. No saved settings.</summary>
public static class AudioDebug
{
    public static AudioLog Log { get; } = new();
    public static bool Recording { get; private set; }
    public static bool Paused { get; set; }
    public static double Clock { get; set; }

    /// <summary>Sound played alone, or null while the game mix is heard.</summary>
    public static SoundId? SoloSound { get; private set; }
    public static int SoloVariant { get; private set; } = -1;

    /// <summary>When set, only this bus of the game mix is heard.</summary>
    public static AudioBus? SoloBus { get; private set; }

    public static bool SoloActive => SoloSound is not null || SoloBus is not null;

    private static readonly int[] Played = new int[SoundCatalog.All.Count];
    private static readonly int[] Rejected = new int[SoundCatalog.All.Count];

    public static event Action? SoloChanged;

    public static void Begin()
    {
        Recording = true;
        Paused = false;
        Array.Clear(Played);
        Array.Clear(Rejected);
        Log.Clear();
    }

    public static void End()
    {
        Recording = false;
        Paused = false;
        ClearSolo();
        Log.Clear();
    }

    public static int PlayedCount(SoundId id) => Played[(int)id];
    public static int RejectedCount(SoundId id) => Rejected[(int)id];

    public static void Note(SoundId id, int variant, string source, string result, float x = 0, float z = 0, bool hasPosition = false)
    {
        if (!Recording || Paused) return;
        if (result == "played") Played[(int)id]++;
        else Rejected[(int)id]++;
        Log.Add(new AudioLogEntry(Clock, id, variant, AudioCue.Key(id, variant), source, result, x, z, hasPosition));
    }

    public static void PlaySolo(SoundId id, int variant = -1)
    {
        SoloBus = null;
        SoloSound = id;
        SoloVariant = variant;
        SoloChanged?.Invoke();
    }

    public static void PlayBus(AudioBus bus)
    {
        SoloSound = null;
        SoloVariant = -1;
        SoloBus = bus;
        SoloChanged?.Invoke();
    }

    public static void ClearSolo()
    {
        if (!SoloActive) return;
        SoloSound = null;
        SoloVariant = -1;
        SoloBus = null;
        SoloChanged?.Invoke();
    }

    /// <summary>True when the debug solo wants this game bus silent.</summary>
    public static bool BusMuted(AudioBus bus) =>
        SoloSound is not null || (SoloBus is { } only && only != bus);

    public static string StatusText()
    {
        if (SoloSound is { } id) return "Solo " + AudioCue.Key(id, SoloVariant);
        if (SoloBus is { } bus) return "Solo bus " + bus;
        return "Game mix";
    }
}
