using Godot;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Audio;

/// <summary>Ambience of the match (DD-135, DD-140): sea, wind, birds, gulls, forest, harbour and city after what the camera shows, crickets at
/// night, rain, storm and thunder from <see cref="Atmosphere"/>. Targets are chosen twice a second and faded in between.</summary>
public sealed partial class AmbienceMixer : Node
{
    private const double Interval = 0.5;
    private const float FadePerSecond = 0.5f;
    private const int Samples = 9;

    private SimDriver _driver = null!;
    private CameraRig _camera = null!;
    private Atmosphere _air = null!;
    private AudioManager _audio = null!;
    private readonly AudioStreamPlayer[] _players = new AudioStreamPlayer[AmbienceMix.Layers.Length];
    private readonly float[] _level = new float[AmbienceMix.Layers.Length];
    private readonly float[] _target = new float[AmbienceMix.Layers.Length];
    private double _wait;
    private int _strikes;
    private double _thunder = -1;

    /// <summary>Distance to the nearest harbour building and residents nearby, from the building scan of <see cref="WorldAudio"/>.</summary>
    public float HarbourDistance { get; set; } = float.MaxValue;
    public int Residents { get; set; }

    /// <summary>Current fade level of an ambience layer, 0 when that layer is silent.</summary>
    public float LevelOf(SoundId id)
    {
        for (var i = 0; i < AmbienceMix.Layers.Length; i++)
            if (AmbienceMix.Layers[i] == id) return _level[i];
        return 0f;
    }

    public bool IsPlaying(SoundId id)
    {
        for (var i = 0; i < AmbienceMix.Layers.Length; i++)
            if (AmbienceMix.Layers[i] == id) return _players[i].Playing;
        return false;
    }

    public void Initialize(AudioManager audio, SimDriver driver, CameraRig camera, Atmosphere air)
    {
        (_audio, _driver, _camera, _air) = (audio, driver, camera, air);
        for (var i = 0; i < _players.Length; i++)
        {
            var id = AmbienceMix.Layers[i];
            var player = new AudioStreamPlayer { Bus = AudioManager.BusName(AudioBus.Ambience), Stream = audio.Bank.Get(id), VolumeDb = -80f };
            AddChild(player);
            _players[i] = player;
        }
        _strikes = air.Effects.Strikes;
        ProcessPriority = 120;
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        _wait -= delta;
        if (_wait <= 0)
        {
            _wait = Interval;
            Choose();
        }
        var step = (float)delta * FadePerSecond;
        for (var i = 0; i < _players.Length; i++)
        {
            if (_level[i] == _target[i]) continue;
            var player = _players[i];
            if (player.Stream is not { } stream) continue;
            _level[i] = WorldMix.Approach(_level[i], _target[i], step);
            if (_level[i] <= 0.001f)
            {
                if (player.Playing) player.Stop();
                continue;
            }
            player.VolumeDb = SoundCatalog.Get(AmbienceMix.Layers[i]).VolumeDb + WorldMix.ToDb(_level[i]);
            if (!player.Playing) player.Play(Random.Shared.NextSingle() * (float)stream.GetLength());
        }
        Thunder(delta);
    }

    private void Choose()
    {
        var sim = _driver.Sim;
        var map = sim.Map;
        var focus = _camera.Focus;
        var zoom = _camera.Zoom;
        var reach = MathF.Max(8f, zoom * 0.6f);
        int water = 0, forest = 0, beach = 0, total = 0;
        for (var i = 0; i < Samples; i++)
        for (var j = 0; j < Samples; j++)
        {
            var x = (int)(focus.X + (i / (Samples - 1f) * 2f - 1f) * reach);
            var y = (int)(focus.Z + (j / (Samples - 1f) * 2f - 1f) * reach);
            total++;
            if (!map.InBounds(x, y)) { water++; continue; }
            var index = map.Index(x, y);
            var terrain = map.GetTerrain(index);
            if (TerrainInfo.IsWater(terrain)) water++;
            else if (terrain == TerrainType.Beach) beach++;
            else if (sim.Grid.HasGrownTree(index, sim.State.Tick)) forest++;
        }
        var air = _air.Air;
        var scene = new AmbienceScene(
            water / (float)total,
            WorldMix.Smooth(0.05f, 0.45f, forest / (float)total),
            WorldMix.Smooth(0.04f, 0.28f, beach / (float)total),
            AmbienceMix.Harbour(HarbourDistance, zoom),
            AmbienceMix.City(Residents),
            air.Key.Night, air.Rain, air.Storm, air.Wind, zoom);
        for (var i = 0; i < _target.Length; i++)
        {
            var level = AmbienceMix.Level(AmbienceMix.Layers[i], scene);
            _target[i] = level < WorldMix.Audible ? 0f : level;
        }
    }

    private void Thunder(double delta)
    {
        var strikes = _air.Effects.Strikes;
        if (strikes != _strikes)
        {
            _strikes = strikes;
            if (!_air.Effects.Hold) _thunder = 0.3 + Random.Shared.NextDouble() * 1.2;
        }
        if (_thunder < 0) return;
        _thunder -= delta;
        if (_thunder > 0) return;
        _thunder = -1;
        _audio.Play(SoundId.Thunder, -2f);
    }
}
