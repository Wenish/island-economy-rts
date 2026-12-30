namespace IslandEconomyRTS.Client.Audio;

/// <summary>Mixer buses (DD-135). Each has its own volume in the settings and feeds the master bus.</summary>
public enum AudioBus
{
    Music,
    Ambience,
    Effects,
    Interface,
}

/// <summary>Every sound of the game. <see cref="SoundCatalog"/> maps each to its files in <c>assets/audio</c>.</summary>
public enum SoundId
{
    // Interface
    Click,
    Select,
    Place,
    Reject,
    Coin,
    Order,
    WindowOpen,
    WindowClose,
    MapOpen,
    Warning,
    Urgent,
    Unlock,
    Victory,
    Defeat,

    // Ambience
    Sea,
    Wind,
    Birds,
    Gulls,
    Forest,
    Harbour,
    City,
    Crickets,
    Rain,
    Storm,
    Thunder,

    // World
    Smithy,
    Mill,
    Saw,
    Market,
    Construction,
    Chop,
    Pickaxe,
    TreeFall,
    Sheep,
    Cow,
    ShipSail,
    HarbourBell,
    Cargo,
    Fire,
    Plague,

    // Combat
    Cannon,
    Impact,
    Sword,
    Musket,
    ShipSink,

    // Music
    MenuMusic,
    GameMusic1,
    GameMusic2,
    GameMusic3,
    GameMusic4,
}

/// <summary>One entry of <see cref="SoundCatalog"/>. A sound with several variants has the files
/// <c>&lt;group&gt;/&lt;name&gt;_1..n.ogg</c>, otherwise <c>&lt;group&gt;/&lt;name&gt;.ogg</c>.</summary>
/// <param name="PitchVariation">Random pitch offset in both directions (0.04 = up to 4 %).</param>
/// <param name="VolumeDb">Offset of this sound against the others on its bus.</param>
/// <param name="CooldownMs">Shortest time between two starts of this sound.</param>
public sealed record SoundDefinition(
    SoundId Id, string Group, string Name, AudioBus Bus,
    int Variants = 1, bool Loop = false, float PitchVariation = 0.04f, float VolumeDb = 0f, int CooldownMs = 60)
{
    /// <summary>Resource path of variant <paramref name="variant"/> (0-based).</summary>
    public string Path(int variant = 0) => Variants > 1
        ? $"{SoundCatalog.Root}/{Group}/{Name}_{variant + 1}.ogg"
        : $"{SoundCatalog.Root}/{Group}/{Name}.ogg";

    /// <summary>Resource paths of all variants.</summary>
    public IEnumerable<string> Paths => Enumerable.Range(0, Variants).Select(Path);
}

/// <summary>Godot-free table of all sounds, so mixing logic can be tested without the engine.</summary>
public static class SoundCatalog
{
    public const string Root = "res://assets/audio";

    /// <summary>Tracks played in a match.</summary>
    public static IReadOnlyList<SoundId> GameMusic { get; } = [SoundId.GameMusic1, SoundId.GameMusic2, SoundId.GameMusic3, SoundId.GameMusic4];

    private static readonly SoundDefinition[] Entries = Build();

    /// <summary>All sounds, indexed by <see cref="SoundId"/>.</summary>
    public static IReadOnlyList<SoundDefinition> All => Entries;

    public static SoundDefinition Get(SoundId id) => Entries[(int)id];

    /// <summary>Victory and defeat: long musical closings that take the place of the music while they play.</summary>
    public static bool IsStinger(SoundId id) => id is SoundId.Victory or SoundId.Defeat;

    private static SoundDefinition Ui(SoundId id, string name, int variants = 1, float pitch = 0.03f, float db = 0f, int cooldown = 60) =>
        new(id, "ui", name, AudioBus.Interface, variants, false, pitch, db, cooldown);

    private static SoundDefinition Ambience(SoundId id, string name) =>
        new(id, "ambience", name, AudioBus.Ambience, 1, true, 0f, 0f, 0);

    private static SoundDefinition Work(SoundId id, string name) =>
        new(id, "world", name, AudioBus.Effects, 1, true, 0f, 0f, 0);

    private static SoundDefinition World(SoundId id, string name, int variants = 1, float pitch = 0.06f, float db = 0f, int cooldown = 80) =>
        new(id, "world", name, AudioBus.Effects, variants, false, pitch, db, cooldown);

    private static SoundDefinition Combat(SoundId id, string name, int variants = 1, float pitch = 0.06f, float db = 0f, int cooldown = 80) =>
        new(id, "combat", name, AudioBus.Effects, variants, false, pitch, db, cooldown);

    private static SoundDefinition Music(SoundId id, string name) =>
        new(id, "music", name, AudioBus.Music, 1, false, 0f, 0f, 0);

    private static SoundDefinition[] Build()
    {
        SoundDefinition[] list =
        [
            Ui(SoundId.Click, "click", 3, 0.03f, -4f),
            Ui(SoundId.Select, "select"),
            Ui(SoundId.Place, "place"),
            Ui(SoundId.Reject, "reject", 1, 0.02f, 0f, 120),
            Ui(SoundId.Coin, "coin", 1, 0.03f, 0f, 100),
            Ui(SoundId.Order, "order"),
            Ui(SoundId.WindowOpen, "window_open", 1, 0.02f, -2f, 100),
            Ui(SoundId.WindowClose, "window_close", 1, 0.02f, -2f, 100),
            Ui(SoundId.MapOpen, "map_open", pitch: 0f, db: 1f, cooldown: 100),
            Ui(SoundId.Warning, "warning", 1, 0f, 0f, 1500),
            Ui(SoundId.Urgent, "urgent", 1, 0f, 0f, 1500),
            Ui(SoundId.Unlock, "unlock", 1, 0f, 0f, 1000),
            Ui(SoundId.Victory, "victory", 1, 0f, 0f, 5000),
            Ui(SoundId.Defeat, "defeat", 1, 0f, 0f, 5000),

            Ambience(SoundId.Sea, "sea"),
            Ambience(SoundId.Wind, "wind"),
            Ambience(SoundId.Birds, "birds"),
            new(SoundId.Gulls, "ambience", "gulls", AudioBus.Ambience, 1, true, 0f, -6f, 0),
            Ambience(SoundId.Forest, "forest"),
            Ambience(SoundId.Harbour, "harbour"),
            Ambience(SoundId.City, "city"),
            Ambience(SoundId.Crickets, "crickets"),
            Ambience(SoundId.Rain, "rain"),
            Ambience(SoundId.Storm, "storm"),
            new(SoundId.Thunder, "world", "thunder", AudioBus.Ambience, 1, false, 0.05f, 0f, 2000),

            Work(SoundId.Smithy, "smithy"),
            Work(SoundId.Mill, "mill"),
            Work(SoundId.Saw, "saw"),
            Work(SoundId.Market, "market"),
            Work(SoundId.Construction, "construction"),
            World(SoundId.Chop, "chop", 3),
            World(SoundId.Pickaxe, "pickaxe"),
            World(SoundId.TreeFall, "tree_fall", 1, 0.05f, 0f, 300),
            World(SoundId.Sheep, "sheep", 1, 0.08f, 0f, 1000),
            World(SoundId.Cow, "cow", 1, 0.08f, 0f, 1000),
            World(SoundId.ShipSail, "ship_sail", 1, 0.05f, 0f, 500),
            World(SoundId.HarbourBell, "harbour_bell", 1, 0.02f, 0f, 1500),
            World(SoundId.Cargo, "cargo", 1, 0.05f, 0f, 300),
            World(SoundId.Fire, "fire", 1, 0.03f, 0f, 2000),
            World(SoundId.Plague, "plague", 1, 0f, 0f, 3000),

            Combat(SoundId.Cannon, "cannon", 3),
            Combat(SoundId.Impact, "impact", 3),
            Combat(SoundId.Sword, "sword", 3),
            Combat(SoundId.Musket, "musket"),
            Combat(SoundId.ShipSink, "ship_sink", 1, 0.04f, 0f, 1000),

            Music(SoundId.MenuMusic, "menu"),
            Music(SoundId.GameMusic1, "game_1"),
            Music(SoundId.GameMusic2, "game_2"),
            Music(SoundId.GameMusic3, "game_3"),
            Music(SoundId.GameMusic4, "game_4"),
        ];
        var ids = Enum.GetValues<SoundId>();
        var table = new SoundDefinition[ids.Length];
        foreach (var d in list) table[(int)d.Id] = d;
        foreach (var id in ids)
            if (table[(int)id] is null) throw new InvalidOperationException($"Sound {id} is missing in the catalog.");
        return table;
    }
}

/// <summary>Volume settings (DD-135), each 0 to 1.</summary>
public readonly record struct AudioVolumes(float Master, float Music, float Ambience, float Effects, float Interface, bool MuteInBackground)
{
    public static AudioVolumes Default { get; } = new(0.8f, 0.6f, 0.7f, 0.8f, 0.8f, true);

    public float Of(AudioBus bus) => bus switch
    {
        AudioBus.Music => Music,
        AudioBus.Ambience => Ambience,
        AudioBus.Effects => Effects,
        _ => Interface,
    };

    public AudioVolumes Clamped() => new(Clamp(Master, Default.Master), Clamp(Music, Default.Music), Clamp(Ambience, Default.Ambience),
        Clamp(Effects, Default.Effects), Clamp(Interface, Default.Interface), MuteInBackground);

    private static float Clamp(float v, float fallback) => float.IsFinite(v) ? Math.Clamp(v, 0f, 1f) : fallback;

    /// <summary>Decibels of a slider value. The square follows how loudness is heard; 0 is silence.</summary>
    public static float ToDb(float volume) => volume <= 0.001f ? -80f : 40f * MathF.Log10(Math.Min(volume, 1f));
}
