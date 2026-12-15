using Godot;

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

/// <summary>Tiny UI/feedback sounds synthesised at startup into 16-bit PCM <see cref="AudioStreamWav"/>s (no external
/// assets). Presentation only; a small player pool allows overlapping sounds. Safe in headless runs (dummy driver).</summary>
public sealed partial class SoundFx : Node
{
    private const int MixRate = 22050;
    private const int Voices = 6;

    private static SoundFx? _instance;
    private readonly Dictionary<Sfx, AudioStreamWav> _streams = new();
    private readonly List<AudioStreamPlayer> _players = new();
    private readonly Dictionary<Sfx, ulong> _lastPlayed = new();
    private int _next;

    /// <summary>Number of sounds requested (smoke test / diagnostics).</summary>
    public static int PlayCount { get; private set; }

    /// <summary>Settings toggle: no sound effects (the play counter still counts for diagnostics).</summary>
    public static bool Muted { get; set; }

    public static void Play(Sfx sfx)
    {
        if (Muted) { PlayCount++; return; }
        _instance?.PlayInternal(sfx);
    }

    public override void _EnterTree() => _instance = this;

    public override void _ExitTree()
    {
        if (_instance == this) _instance = null;
    }

    public override void _Ready()
    {
        if (DisplayServer.GetName() == "headless") return;
        _streams[Sfx.Click] = Build(0.045, t => Tone(t, 1250, 0.045) * 0.35);
        _streams[Sfx.Select] = Build(0.09, t => Tone(t, 880, 0.09) * 0.25 + Tone(t - 0.03, 1320, 0.06) * 0.2);
        _streams[Sfx.Place] = Build(0.22, t => Thud(t) * 0.55 + Tone(t - 0.02, 520, 0.12) * 0.15);
        _streams[Sfx.Reject] = Build(0.28, t => Buzz(t, 220, 0.12) * 0.3 + Buzz(t - 0.13, 165, 0.14) * 0.3);
        _streams[Sfx.Coin] = Build(0.30, t => Tone(t, 1568, 0.12) * 0.22 + Tone(t - 0.07, 2093, 0.22) * 0.22);
        _streams[Sfx.Order] = Build(0.10, t => Tone(t, 660, 0.06) * 0.22 + Tone(t - 0.04, 990, 0.06) * 0.18);
        for (var i = 0; i < Voices; i++)
        {
            var p = new AudioStreamPlayer { VolumeDb = -6f };
            AddChild(p);
            _players.Add(p);
        }
    }

    private void PlayInternal(Sfx sfx)
    {
        PlayCount++;
        if (!_streams.TryGetValue(sfx, out var stream) || _players.Count == 0) return;
        // Don't stack the same sound within 60 ms (e.g. a batch of rejected commands).
        var now = Time.GetTicksMsec();
        if (_lastPlayed.TryGetValue(sfx, out var last) && now - last < 60) return;
        _lastPlayed[sfx] = now;
        var player = _players[_next];
        _next = (_next + 1) % _players.Count;
        player.Stream = stream;
        player.Play();
    }

    // ---------------------------------------------------------------- synthesis

    private static AudioStreamWav Build(double seconds, Func<double, double> sample)
    {
        var n = (int)(seconds * MixRate);
        var data = new byte[n * 2];
        for (var i = 0; i < n; i++)
        {
            var t = i / (double)MixRate;
            var fade = Math.Min(1.0, (n - i) / (MixRate * 0.01)); // 10 ms release, no click
            var v = Math.Clamp(sample(t) * fade, -1.0, 1.0);
            var s = (short)(v * short.MaxValue);
            data[2 * i] = (byte)(s & 0xFF);
            data[2 * i + 1] = (byte)((s >> 8) & 0xFF);
        }
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = MixRate,
            Stereo = false,
            Data = data,
        };
    }

    /// <summary>Sine with a fast attack and exponential decay over <paramref name="length"/> seconds.</summary>
    private static double Tone(double t, double freq, double length)
    {
        if (t < 0 || t > length) return 0;
        var env = Math.Min(1.0, t / 0.004) * Math.Exp(-4.0 * t / length);
        return Math.Sin(2 * Math.PI * freq * t) * env;
    }

    /// <summary>Soft square-ish tone for the reject buzz.</summary>
    private static double Buzz(double t, double freq, double length)
    {
        if (t < 0 || t > length) return 0;
        var env = Math.Min(1.0, t / 0.005) * (1 - t / length);
        var x = Math.Sin(2 * Math.PI * freq * t);
        return Math.Tanh(x * 3) * env;
    }

    /// <summary>Wooden thunk: pitch-dropping sine plus a short deterministic noise burst.</summary>
    private static double Thud(double t)
    {
        if (t < 0) return 0;
        var freq = 180 - 90 * Math.Min(1, t / 0.15);
        var body = Math.Sin(2 * Math.PI * freq * t) * Math.Exp(-t * 18);
        var noise = t < 0.025 ? (Hash(t) * 2 - 1) * (1 - t / 0.025) * 0.5 : 0;
        return body + noise;
    }

    private static double Hash(double t)
    {
        var x = (uint)(t * MixRate) * 2654435761u;
        x ^= x >> 13;
        x *= 0x5bd1e995;
        return (x & 0xFFFF) / 65535.0;
    }
}
