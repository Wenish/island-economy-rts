using Godot;

namespace IslandEconomyRTS.Client.Audio;

public enum MusicMode
{
    Menu,
    Game,
}

/// <summary>Background music (DD-135): the menu theme repeats, a match plays calm tracks with 1 to 3 minutes of quiet
/// between them. Two decks crossfade from one to the other.</summary>
public sealed partial class MusicPlayer : Node
{
    private const float FadeSeconds = 2.5f;
    private const double PauseMin = 60, PauseMax = 180;

    private sealed class Deck(AudioStreamPlayer player)
    {
        public AudioStreamPlayer Player { get; } = player;
        public float Gain;
        public float Target;
    }

    private readonly SoundBank _bank;
    private readonly Deck[] _decks = new Deck[2];
    private readonly List<SoundId> _bag = new();
    private MusicMode _wanted = MusicMode.Menu;
    private MusicMode? _mode;
    private Deck? _current;
    private SoundId? _lastGame;
    private SoundId? _playing;
    private double _pause = -1;
    private double _duckLeft;
    private float _duck = 1f;

    /// <summary>Track on the current deck, or null during the pause between match tracks.</summary>
    public SoundId? Current => _playing;

    /// <summary>Seconds left in the pause between match tracks, or -1 while a track plays.</summary>
    public double PauseLeft => _pause;

    public bool Ducking => _duckLeft > 0;

    /// <summary>Deck that currently holds the track, 1 or 2, or 0 during a pause.</summary>
    public int DeckIndex => _current is null ? 0 : Array.IndexOf(_decks, _current) + 1;

    /// <summary>Playback position of the current track, 0 to 1.</summary>
    public float Progress
    {
        get
        {
            if (_current?.Player.Stream is not { } stream) return 0f;
            var length = stream.GetLength();
            return length <= 0 ? 0f : (float)(_current.Player.GetPlaybackPosition() / length);
        }
    }

    public MusicPlayer(SoundBank bank) => _bank = bank;

    /// <summary>Music that should play. The change happens with the next frame.</summary>
    public MusicMode Mode { get => _wanted; set => _wanted = value; }

    public override void _Ready()
    {
        for (var i = 0; i < _decks.Length; i++)
        {
            var deck = _decks[i] = new Deck(new AudioStreamPlayer { Bus = AudioManager.BusName(AudioBus.Music), VolumeDb = -80f });
            AddChild(deck.Player);
            deck.Player.Finished += () => OnFinished(deck);
        }
    }

    /// <summary>Turns the music down for <paramref name="seconds"/>, e.g. under the victory theme.</summary>
    public void Duck(double seconds) => _duckLeft = Math.Max(_duckLeft, seconds);

    public override void _Process(double delta)
    {
        if (_mode != _wanted) Switch(_wanted);
        if (_pause >= 0)
        {
            _pause -= delta;
            if (_pause < 0) Start(NextGameTrack());
        }
        _duckLeft = Math.Max(0, _duckLeft - delta);
        _duck = Mathf.MoveToward(_duck, _duckLeft > 0 ? 0f : 1f, (float)delta / 1.5f);
        var step = (float)delta / FadeSeconds;
        foreach (var deck in _decks)
        {
            if (deck.Player.Stream is null) continue;
            deck.Gain = Mathf.MoveToward(deck.Gain, deck.Target, step);
            if (deck.Gain <= 0f && deck.Target <= 0f)
            {
                deck.Player.Stop();
                deck.Player.Stream = null;
                continue;
            }
            var level = deck.Gain * _duck;
            deck.Player.VolumeDb = level <= 0.001f ? -80f : Mathf.LinearToDb(level);
        }
    }

    private void Switch(MusicMode mode)
    {
        _mode = mode;
        _pause = -1;
        Start(mode == MusicMode.Menu ? SoundId.MenuMusic : NextGameTrack());
    }

    private void Start(SoundId id)
    {
        if (_current is not null) _current.Target = 0f;
        _current = null;
        if (_bank.Get(id) is not { } stream)
        {
            AudioDebug.Note(id, -1, "music", "missing");
            return;
        }
        var deck = _decks[0].Gain <= _decks[1].Gain ? _decks[0] : _decks[1];
        deck.Player.Stop();
        deck.Player.Stream = stream;
        deck.Player.VolumeDb = -80f;
        deck.Gain = 0f;
        deck.Target = 1f;
        deck.Player.Play();
        _current = deck;
        _playing = id;
        AudioDebug.Note(id, -1, "music", "played");
    }

    private void OnFinished(Deck deck)
    {
        deck.Player.Stream = null;
        deck.Gain = deck.Target = 0f;
        if (deck != _current) return;
        _current = null;
        _playing = null;
        if (_mode == MusicMode.Menu) Start(SoundId.MenuMusic);
        else _pause = PauseMin + Random.Shared.NextDouble() * (PauseMax - PauseMin);
    }

    /// <summary>Every game track once per round in random order, never the same twice in a row.</summary>
    private SoundId NextGameTrack()
    {
        if (_bag.Count == 0)
        {
            _bag.AddRange(SoundCatalog.GameMusic.OrderBy(_ => Random.Shared.Next()));
            if (_bag[^1] == _lastGame) (_bag[0], _bag[^1]) = (_bag[^1], _bag[0]);
        }
        var next = _bag[^1];
        _bag.RemoveAt(_bag.Count - 1);
        _lastGame = next;
        return next;
    }
}
