using Godot;
using IslandEconomyRTS.Client.Audio;

namespace IslandEconomyRTS.Client.Core;

public enum Sfx
{
    Click,
    Select,
    Place,
    Reject,
    Coin,
    Order,
}

/// <summary>Entry point for feedback sounds. Forwards to <see cref="AudioManager"/>. The node itself sits in a match
/// and switches the music to the match tracks while it lives.</summary>
public sealed partial class SoundFx : Node
{
    private static SoundFx? _instance;

    /// <summary>Number of sounds requested (smoke test / diagnostics). Counts in headless runs too.</summary>
    public static int PlayCount { get; private set; }

    public static void Play(Sfx sfx) => Play(sfx switch
    {
        Sfx.Select => SoundId.Select,
        Sfx.Place => SoundId.Place,
        Sfx.Reject => SoundId.Reject,
        Sfx.Coin => SoundId.Coin,
        Sfx.Order => SoundId.Order,
        _ => SoundId.Click,
    });

    /// <summary>Plays a one-shot without a place in the world. <paramref name="volumeDb"/> adds to its own level.</summary>
    public static void Play(SoundId id, float volumeDb = 0f)
    {
        PlayCount++;
        AudioManager.Instance?.Play(id, volumeDb);
    }

    /// <summary>Generic sound of a control the player used. An interface sound played for the same press replaces it.</summary>
    public static void ControlClick(SoundId id = SoundId.Click) => AudioManager.Instance?.QueueClick(id);

    public override void _EnterTree()
    {
        _instance = this;
        if (AudioManager.Instance is { } audio) audio.MusicMode = MusicMode.Game;
    }

    public override void _ExitTree()
    {
        if (_instance != this) return;
        _instance = null;
        if (AudioManager.Instance is { } audio) audio.MusicMode = MusicMode.Menu;
    }
}
