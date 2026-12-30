using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.Audio;

/// <summary>Audio of the whole game (DD-135), a child of <see cref="AppServices"/> that lives across scenes. Owns the
/// mixer buses, the <see cref="SoundBank"/>, the <see cref="MusicPlayer"/> and a pool of voices for sounds without a
/// place in the world. Headless and automated runs create it switched off: no buses, no players, nothing loaded.</summary>
public sealed partial class AudioManager : Node
{
    private const int Voices = 12;
    private const ulong ClickGraceMs = 100;

    private static readonly StringName[] BusNames = ["Music", "Ambience", "Effects", "Interface"];

    private readonly List<AudioStreamPlayer> _voices = new();
    private readonly SoundId[] _playing = new SoundId[Voices];
    private readonly ulong[] _lastPlayed = new ulong[SoundCatalog.All.Count];
    private int _next;
    private AudioVolumes _volumes = AudioVolumes.Default;
    private bool _focused = true;
    private MusicMode _musicMode = MusicMode.Menu;

    private SoundId? _pendingClick;
    private ulong _interfaceFrame = ulong.MaxValue;
    private AudioStreamPlayer? _clickVoice;
    private ulong _clickAt;
    private AudioStreamPlayer? _solo;

    /// <summary>The manager, null before <see cref="AppServices"/> started.</summary>
    public static AudioManager? Instance { get; private set; }

    /// <summary>False in headless and automated runs. Then nothing is played.</summary>
    public bool Enabled { get; private set; }

    public SoundBank Bank { get; } = new();

    /// <summary>Null while <see cref="Enabled"/> is false.</summary>
    public MusicPlayer? Music { get; private set; }

    /// <summary>Name of <paramref name="bus"/> for <c>AudioStreamPlayer.Bus</c>.</summary>
    public static StringName BusName(AudioBus bus) => BusNames[(int)bus];

    /// <summary>True when a pool voice is currently playing <paramref name="id"/>, e.g. thunder.</summary>
    public bool VoicePlaying(SoundId id)
    {
        if (!Enabled) return false;
        for (var i = 0; i < _voices.Count; i++)
            if (_voices[i].Playing && _playing[i] == id) return true;
        return false;
    }

    /// <summary>Saved volume of <paramref name="bus"/>, 0 to 1. Debug solo does not change this.</summary>
    public float BusVolume(AudioBus bus) => _volumes.Of(bus);

    /// <summary>True when the mixer currently silences <paramref name="bus"/>, including debug solo.</summary>
    public bool BusSilent(AudioBus bus)
    {
        if (!Enabled) return true;
        var index = AudioServer.GetBusIndex(BusName(bus));
        return index < 0 || AudioServer.IsBusMute(index);
    }

    /// <summary>Menu or match music. <see cref="SoundFx"/> switches it when a match starts and ends.</summary>
    public MusicMode MusicMode
    {
        get => _musicMode;
        set
        {
            _musicMode = value;
            if (Music is not null) Music.Mode = value;
        }
    }

    public override void _EnterTree() => Instance = this;

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
        AudioDebug.SoloChanged -= ApplySolo;
        AudioDebug.End();
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        Enabled = DisplayServer.GetName() != "headless" && !LaunchOptions.Automated;
        if (!Enabled) return;
        foreach (var bus in Enum.GetValues<AudioBus>())
        {
            var name = BusName(bus);
            if (AudioServer.GetBusIndex(name) >= 0) continue;
            AudioServer.AddBus();
            var index = AudioServer.BusCount - 1;
            AudioServer.SetBusName(index, name);
            AudioServer.SetBusSend(index, "Master");
        }
        for (var i = 0; i < Voices; i++)
        {
            var voice = new AudioStreamPlayer();
            AddChild(voice);
            _voices.Add(voice);
        }
        ApplyVolumes(AppSettings.Audio);
        Bank.Preload(SoundCatalog.All.Where(d => d.Bus == AudioBus.Interface && !SoundCatalog.IsStinger(d.Id)).Select(d => d.Id));
        Music = new MusicPlayer(Bank) { Name = "Music", Mode = _musicMode };
        AddChild(Music);
        AddChild(new ControlSounds { Name = "ControlSounds" });
        _solo = new AudioStreamPlayer { Name = "Solo", Bus = "Master" };
        AddChild(_solo);
        AudioDebug.SoloChanged += ApplySolo;
    }

    public override void _Process(double delta)
    {
        if (AudioDebug.Recording) AudioDebug.Clock += delta;
    }

    public override void _Notification(int what)
    {
        if (what != NotificationApplicationFocusIn && what != NotificationApplicationFocusOut) return;
        _focused = what == NotificationApplicationFocusIn;
        if (Enabled) ApplyMaster();
    }

    /// <summary>Sets the bus volumes. The settings screen also uses it to preview a draft.</summary>
    public void ApplyVolumes(AudioVolumes volumes)
    {
        _volumes = volumes.Clamped();
        if (!Enabled) return;
        ApplyMaster();
        foreach (var bus in Enum.GetValues<AudioBus>()) SetBus(AudioServer.GetBusIndex(BusName(bus)), _volumes.Of(bus));
        ApplySoloMute();
    }

    /// <summary>Starts the chosen sound alone. Game players keep running underneath, muted.</summary>
    public void PlaySolo(SoundId id, int variant = -1)
    {
        AudioDebug.PlaySolo(id, variant);
    }

    public void PlayBusSolo(AudioBus bus) => AudioDebug.PlayBus(bus);

    public void BackToGameSound() => AudioDebug.ClearSolo();

    private void ApplySolo()
    {
        if (!Enabled) return;
        ApplySoloMute();
        if (_solo is null) return;
        if (AudioDebug.SoloSound is not { } id)
        {
            _solo.Stop();
            _solo.Stream = null;
            return;
        }
        var stream = AudioDebug.SoloVariant >= 0 ? Bank.Get(id, AudioDebug.SoloVariant) : Bank.Get(id);
        if (stream is null)
        {
            _solo.Stop();
            return;
        }
        if (stream is AudioStreamOggVorbis ogg) ogg.Loop = SoundCatalog.Get(id).Loop || SoundCatalog.Get(id).Bus == AudioBus.Music;
        _solo.Stream = stream;
        _solo.VolumeDb = SoundCatalog.Get(id).VolumeDb;
        _solo.PitchScale = 1f;
        _solo.Play();
    }

    private void ApplySoloMute()
    {
        if (!Enabled) return;
        foreach (var bus in Enum.GetValues<AudioBus>())
        {
            var index = AudioServer.GetBusIndex(BusName(bus));
            if (index < 0) continue;
            var silent = _volumes.Of(bus) <= 0.001f || AudioDebug.BusMuted(bus);
            AudioServer.SetBusMute(index, silent);
        }
    }

    private void ApplyMaster() => SetBus(0, !_focused && _volumes.MuteInBackground ? 0f : _volumes.Master);

    private static void SetBus(int index, float volume)
    {
        if (index < 0) return;
        AudioServer.SetBusMute(index, volume <= 0.001f);
        AudioServer.SetBusVolumeDb(index, AudioVolumes.ToDb(volume));
    }

    /// <summary>Plays a one-shot without a place in the world on its bus. Loops and music are not played here.</summary>
    public void Play(SoundId id, float volumeDb = 0f, string? source = null)
    {
        if (!Enabled) return;
        var def = SoundCatalog.Get(id);
        if (def.Loop || def.Bus == AudioBus.Music) return;
        if (def.Bus == AudioBus.Interface)
        {
            // The explicit sound of this press replaces the generic click of the control.
            _interfaceFrame = Engine.GetProcessFrames();
            _pendingClick = null;
            if (_clickVoice is { Playing: true } click && Time.GetTicksMsec() - _clickAt < ClickGraceMs) click.Stop();
            _clickVoice = null;
        }
        Start(def, volumeDb, source ?? SourceOf(def));
    }

    private static string SourceOf(SoundDefinition def) => def.Bus switch
    {
        AudioBus.Interface => "ui",
        AudioBus.Ambience => "ambience",
        AudioBus.Music => "music",
        _ => "world",
    };

    /// <summary>Generic sound of a control. It waits for the end of the frame and gives way to an explicit interface
    /// sound of the same press.</summary>
    internal void QueueClick(SoundId id)
    {
        if (!Enabled || _interfaceFrame == Engine.GetProcessFrames()) return;
        if (_pendingClick is not null)
        {
            if (id != SoundId.Click) _pendingClick = id;
            return;
        }
        _pendingClick = id;
        Callable.From(FlushClick).CallDeferred();
    }

    private void FlushClick()
    {
        if (_pendingClick is not { } id) return;
        _pendingClick = null;
        if (_interfaceFrame == Engine.GetProcessFrames()) return;
        _clickVoice = Start(SoundCatalog.Get(id), 0f, "ui");
        _clickAt = Time.GetTicksMsec();
    }

    private AudioStreamPlayer? Start(SoundDefinition def, float volumeDb, string source)
    {
        if (_volumes.Of(def.Bus) <= 0.001f || _volumes.Master <= 0.001f)
        {
            AudioDebug.Note(def.Id, -1, source, "muted");
            return null;
        }
        var i = (int)def.Id;
        var now = Time.GetTicksMsec();
        if (_lastPlayed[i] != 0 && now - _lastPlayed[i] < (ulong)def.CooldownMs)
        {
            AudioDebug.Note(def.Id, -1, source, "cooldown");
            return null;
        }
        if (Bank.Next(def.Id) is not { } stream)
        {
            AudioDebug.Note(def.Id, -1, source, "missing");
            return null;
        }
        _lastPlayed[i] = now;
        AudioDebug.Note(def.Id, def.Variants > 1 ? Bank.LastIndex(def.Id) : -1, source, "played");
        var slot = FreeVoice();
        var voice = _voices[slot];
        if (voice == _clickVoice) _clickVoice = null;
        _playing[slot] = def.Id;
        voice.Stream = stream;
        voice.Bus = BusName(def.Bus);
        voice.VolumeDb = def.VolumeDb + volumeDb;
        voice.PitchScale = SoundBank.Pitch(def.Id);
        voice.Play();
        if (SoundCatalog.IsStinger(def.Id)) Music?.Duck(stream.GetLength());
        return voice;
    }

    private int FreeVoice()
    {
        for (var n = 0; n < Voices; n++)
        {
            var slot = (_next + n) % Voices;
            if (_voices[slot].Playing) continue;
            _next = (slot + 1) % Voices;
            return slot;
        }
        for (var n = 0; n < Voices; n++)
        {
            var slot = (_next + n) % Voices;
            if (SoundCatalog.IsStinger(_playing[slot])) continue;
            _next = (slot + 1) % Voices;
            return slot;
        }
        return _next;
    }
}
