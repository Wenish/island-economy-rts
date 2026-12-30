using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.UI.Panels;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Audio;

/// <summary>Sounds of the world in a match (DD-135): a listener at <see cref="CameraRig.Focus"/> and a pool of spatial voices.
/// Renderers report moments through <see cref="Active"/>, which is null while audio is off. Buildings, herds and ships are
/// looked at twice a second.</summary>
public sealed partial class WorldAudio : Node3D
{
    private const double Interval = 0.5;
    private const float LoopFade = 1.5f;

    private struct Voice
    {
        public AudioStreamPlayer3D Player;
        public Vector3 At;
        public float Scale, Fade;
        /// <summary>Building of a loop, 0 for one-shots.</summary>
        public int Loop;
        public bool Ending;
    }

    private struct Candidate
    {
        public int Building;
        public SoundId Id;
        public Vector3 At;
        public float Distance;
    }

    private readonly record struct Kind(BuildingDefinition Def, SoundId? Loop, bool Harbour);

    /// <summary>The world audio of the running match, null while audio is off.</summary>
    public static WorldAudio? Active { get; private set; }

    /// <summary>Ambience layers of this match, for the audio debug panel.</summary>
    public AmbienceMixer Ambience => _ambience;

    private AudioManager _audio = null!;
    private SimDriver _driver = null!;
    private CameraRig _camera = null!;
    private TerrainHeights _heights = null!;
    private HerdRenderer _herds = null!;
    private ShipRenderer _ships = null!;
    private EventLog? _log;
    private AudioListener3D _listener = null!;
    private AmbienceMixer _ambience = null!;
    private readonly VoiceLimiter _limiter = new();
    private readonly Voice[] _voices = new Voice[VoiceLimiter.Voices];
    private readonly Candidate[] _candidates = new Candidate[WorldMix.MaxLoops * 3];
    private int _candidateCount;
    private readonly Dictionary<string, Kind> _kinds = new(StringComparer.Ordinal);
    private readonly double[] _lastCue = new double[Enum.GetValues<SimEventType>().Length];
    private double _time, _wait, _animalAt = 3, _sailAt = 2, _fireAt;
    private bool _ended;

    private GameSimulation Sim => _driver.Sim;
    private bool Paused => Sim.IsPaused || _driver.HoldingForReconnect || LaunchOptions.Freeze;

    public void Initialize(AudioManager audio, SimDriver driver, CameraRig camera, Atmosphere air, TerrainHeights heights,
        HerdRenderer herds, ShipRenderer ships, EventLog? log)
    {
        (_audio, _driver, _camera, _heights, _herds, _ships, _log) = (audio, driver, camera, heights, herds, ships, log);
        Array.Fill(_lastCue, double.NegativeInfinity);
        foreach (var def in driver.Content.Buildings) _kinds[def.Id] = new Kind(def, WorldMix.LoopOf(def), WorldMix.IsHarbour(def));
        audio.Bank.Preload(SoundCatalog.All.Where(d => d.Bus == AudioBus.Effects).Select(d => d.Id));

        _listener = new AudioListener3D { Name = "Listener" };
        AddChild(_listener);
        Follow();
        _listener.MakeCurrent();
        for (var i = 0; i < _voices.Length; i++)
        {
            // Distance is mixed here, the engine only pans.
            var player = new AudioStreamPlayer3D
            {
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled,
                PanningStrength = 0.6f,
                DopplerTracking = AudioStreamPlayer3D.DopplerTrackingEnum.Disabled,
                MaxDb = 6f,
                Bus = AudioManager.BusName(AudioBus.Effects),
            };
            AddChild(player);
            _voices[i].Player = player;
        }
        _ambience = new AmbienceMixer { Name = "Ambience" };
        AddChild(_ambience);
        _ambience.Initialize(audio, driver, camera, air);
        driver.EventRaised += OnSimEvent;
        ProcessPriority = 110; // after the camera and the atmosphere
        Active = this;
    }

    public override void _ExitTree()
    {
        if (Active == this) Active = null;
        if (_driver is not null) _driver.EventRaised -= OnSimEvent;
    }

    /// <summary>Plays a one-shot at <paramref name="at"/> in the world, if it can be heard and a voice is free for it.</summary>
    public void Play(SoundId id, Vector3 at, float scale = 1f)
    {
        if (!_limiter.Ready(id, _time))
        {
            AudioDebug.Note(id, -1, "world", "cooldown", at.X, at.Z, true);
            return;
        }
        if (Paused && WorldMix.Of(id).Work)
        {
            AudioDebug.Note(id, -1, "world", "paused", at.X, at.Z, true);
            return;
        }
        var gain = WorldMix.Gain(id, DistanceTo(at), _camera.Zoom, Paused, scale);
        if (gain < WorldMix.Audible)
        {
            AudioDebug.Note(id, -1, "world", "inaudible", at.X, at.Z, true);
            return;
        }
        if (_audio.Bank.Next(id) is not { } stream)
        {
            AudioDebug.Note(id, -1, "world", "missing", at.X, at.Z, true);
            return;
        }
        var pitch = WorldMix.Pitch(SoundBank.Pitch(id), Sim.State.Speed);
        var slot = _limiter.Acquire(id, _time, gain, stream.GetLength() / pitch);
        if (slot < 0)
        {
            AudioDebug.Note(id, -1, "world", "no voice", at.X, at.Z, true);
            return;
        }
        var def = SoundCatalog.Get(id);
        AudioDebug.Note(id, def.Variants > 1 ? _audio.Bank.LastIndex(id) : -1, "world", "played", at.X, at.Z, true);
        Start(slot, id, stream, at, scale, pitch, gain, 0);
    }

    /// <summary>Production loops that are audible right now.</summary>
    public void CopyLoops(List<(SoundId Id, int Building, float Distance, float Gain)> into)
    {
        into.Clear();
        for (var i = 0; i < _voices.Length; i++)
        {
            ref var v = ref _voices[i];
            if (v.Loop == 0 || !_limiter.IsActive(i)) continue;
            var id = _limiter.SoundAt(i);
            var distance = DistanceTo(v.At);
            var gain = WorldMix.Gain(id, distance, _camera.Zoom, Paused, v.Scale) * v.Fade;
            into.Add((id, v.Loop, distance, gain));
        }
    }

    private void Start(int slot, SoundId id, AudioStream stream, Vector3 at, float scale, float pitch, float gain, int loop)
    {
        ref var v = ref _voices[slot];
        (v.At, v.Scale, v.Loop, v.Ending, v.Fade) = (at, scale, loop, false, loop == 0 ? 1f : 0f);
        var def = SoundCatalog.Get(id);
        var player = v.Player;
        player.Stream = stream;
        player.Bus = AudioManager.BusName(def.Bus);
        player.Position = at;
        player.PitchScale = pitch;
        player.VolumeDb = def.VolumeDb + WorldMix.ToDb(gain * v.Fade);
        player.Play(loop == 0 ? 0f : Random.Shared.NextSingle() * (float)stream.GetLength());
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        var t = FrameProfile.Now();
        _time += delta;
        Follow();
        _wait -= delta;
        if (_wait <= 0)
        {
            _wait = Interval;
            Scan();
        }
        Mix((float)delta);
        FrameProfile.Add("WorldAudio", t);
    }

    private void Follow()
    {
        var focus = _camera.Focus;
        _listener.Transform = new Transform3D(new Basis(Vector3.Up, _camera.YawRadians), new Vector3(focus.X, TerrainHeights.LandLevel, focus.Z));
    }

    private float DistanceTo(Vector3 at)
    {
        var focus = _camera.Focus;
        var (dx, dz) = (at.X - focus.X, at.Z - focus.Z);
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    private void Mix(float delta)
    {
        _limiter.Expire(_time);
        var zoom = _camera.Zoom;
        var paused = Paused;
        for (var i = 0; i < _voices.Length; i++)
        {
            ref var v = ref _voices[i];
            if (!_limiter.IsActive(i)) continue;
            var id = _limiter.SoundAt(i);
            var gain = WorldMix.Gain(id, DistanceTo(v.At), zoom, paused, v.Scale);
            if (v.Loop != 0)
            {
                v.Fade = WorldMix.Approach(v.Fade, v.Ending || paused ? 0f : 1f, delta * LoopFade);
                if (v.Fade <= 0f && (v.Ending || paused))
                {
                    v.Player.Stop();
                    v.Loop = 0;
                    _limiter.Release(i);
                    continue;
                }
                // A loop fading out on pause keeps its level while it fades.
                if (paused) gain = WorldMix.Gain(id, DistanceTo(v.At), zoom, false, v.Scale);
            }
            else if (paused && WorldMix.Of(id).Work)
            {
                v.Player.Stop();
                _limiter.Release(i);
                continue;
            }
            _limiter.Update(i, gain);
            v.Player.VolumeDb = SoundCatalog.Get(id).VolumeDb + WorldMix.ToDb(gain * v.Fade);
        }
    }

    // ---------------------------------------------------------------- twice a second

    private void Scan()
    {
        var sim = Sim;
        var focus = _camera.Focus;
        var zoom = _camera.Zoom;
        var radius = WorldMix.Radius(zoom);
        var reach = radius + 8f;
        var harbour = float.MaxValue;
        var residents = 0;
        var fire = default(Vector3);
        var fireDistance = radius;
        _candidateCount = 0;
        foreach (var b in sim.State.Buildings.Values)
        {
            var (dx, dz) = (b.Origin.X - focus.X, b.Origin.Y - focus.Z);
            if (dx > reach || dx < -reach || dz > reach || dz < -reach) continue;
            if (!_kinds.TryGetValue(b.DefId, out var kind)) continue;
            var (cx, cy) = Footprint.Center(b.Origin, kind.Def.Footprint.Width, kind.Def.Footprint.Height, b.Rotation);
            (dx, dz) = ((float)cx - focus.X, (float)cy - focus.Z);
            var distance = MathF.Sqrt(dx * dx + dz * dz);
            if (distance > reach) continue;
            if (b.FireTicks > 0)
            {
                if (distance < fireDistance) (fireDistance, fire) = (distance, Ground((float)cx, (float)cy));
                continue;
            }
            if (b.IsRuin) continue;
            if (b.Construction == ConstructionState.Completed)
            {
                if (kind.Harbour && distance < harbour) harbour = distance;
                if (b.Residence is { } home) residents += home.Residents;
            }
            if (distance < radius && WorldMix.Playing(b, kind.Loop) is { } loop)
                Offer(b.Id, loop, Ground((float)cx, (float)cy), distance);
        }
        _ambience.HarbourDistance = harbour;
        _ambience.Residents = residents;
        Loops(zoom);
        if (Paused) return;
        if (fireDistance < radius && _time >= _fireAt)
        {
            _fireAt = _time + 6;
            Play(SoundId.Fire, fire, 0.6f);
        }
        if (_time >= _animalAt) CallAnimal(radius);
        if (_time >= _sailAt) Creak(radius);
    }

    private Vector3 Ground(float x, float z) => new(x, _heights.HeightAt(x, z) + 0.5f, z);

    /// <summary>Keeps the nearest candidates, sorted by distance.</summary>
    private void Offer(int building, SoundId id, Vector3 at, float distance)
    {
        var i = _candidateCount;
        if (i == _candidates.Length)
        {
            if (distance >= _candidates[i - 1].Distance) return;
            i--;
        }
        else _candidateCount++;
        while (i > 0 && _candidates[i - 1].Distance > distance)
        {
            _candidates[i] = _candidates[i - 1];
            i--;
        }
        _candidates[i] = new Candidate { Building = building, Id = id, At = at, Distance = distance };
    }

    private void Loops(float zoom)
    {
        // Choose the nearest loops within the limits of each kind.
        var chosen = 0;
        Span<int> picks = stackalloc int[WorldMix.MaxLoops];
        if (!Paused)
        {
            for (var c = 0; c < _candidateCount && chosen < WorldMix.MaxLoops; c++)
            {
                var id = _candidates[c].Id;
                if (WorldMix.Gain(id, _candidates[c].Distance, zoom, false) < WorldMix.Audible) continue;
                var same = 0;
                for (var p = 0; p < chosen; p++) if (_candidates[picks[p]].Id == id) same++;
                if (same < WorldMix.Of(id).Voices) picks[chosen++] = c;
            }
        }
        for (var i = 0; i < _voices.Length; i++)
        {
            ref var v = ref _voices[i];
            if (v.Loop == 0 || !_limiter.IsActive(i)) continue;
            var keep = false;
            for (var p = 0; p < chosen; p++)
                if (_candidates[picks[p]].Building == v.Loop && _candidates[picks[p]].Id == _limiter.SoundAt(i)) { keep = true; break; }
            v.Ending = !keep;
        }
        for (var p = 0; p < chosen; p++)
        {
            ref var c = ref _candidates[picks[p]];
            if (Looping(c.Building) || _limiter.Count(c.Id) >= WorldMix.Of(c.Id).Voices) continue;
            if (_audio.Bank.Get(c.Id) is not { } stream)
            {
                AudioDebug.Note(c.Id, -1, "world", "missing");
                continue;
            }
            var gain = WorldMix.Gain(c.Id, c.Distance, zoom, false);
            var slot = _limiter.Acquire(c.Id, _time, gain);
            if (slot < 0) continue;
            Start(slot, c.Id, stream, c.At, 1f, WorldMix.Pitch(1f, Sim.State.Speed), gain, c.Building);
        }
    }

    private bool Looping(int building)
    {
        for (var i = 0; i < _voices.Length; i++)
            if (_voices[i].Loop == building && _limiter.IsActive(i)) return true;
        return false;
    }

    private void CallAnimal(float radius)
    {
        _animalAt = _time + 3 + Random.Shared.NextDouble() * 6;
        var focus = _camera.Focus;
        var herds = _herds.Herds as Dictionary<int, Herd>;
        if (herds is null) return;
        Herd? pick = null;
        var seen = 0;
        foreach (var herd in herds.Values)
        {
            if (herd.Animals.Count == 0) continue;
            var (dx, dz) = (herd.Centre.X - focus.X, herd.Centre.Y - focus.Z);
            if (dx * dx + dz * dz > radius * radius) continue;
            if (Random.Shared.Next(++seen) == 0) pick = herd;
        }
        if (pick is null) return;
        var animal = pick.Animals[Random.Shared.Next(pick.Animals.Count)];
        Play(pick.Species == Species.Sheep ? SoundId.Sheep : SoundId.Cow, Ground(animal.At.X, animal.At.Y));
    }

    private void Creak(float radius)
    {
        _sailAt = _time + 4 + Random.Shared.NextDouble() * 6;
        var focus = _camera.Focus;
        ShipState? pick = null;
        var seen = 0;
        foreach (var ship in Sim.State.Ships.Values)
        {
            if (ship.Speed < 0.2) continue;
            var (dx, dz) = ((float)ship.X - focus.X, (float)ship.Y - focus.Z);
            if (dx * dx + dz * dz > radius * radius) continue;
            if (Random.Shared.Next(++seen) == 0) pick = ship;
        }
        if (pick is not null && _ships.GetShipPosition(pick.Id) is { } at) Play(SoundId.ShipSail, at);
    }

    // ---------------------------------------------------------------- events

    private void OnSimEvent(SimEvent e)
    {
        var sim = Sim;
        var player = _driver.LocalPlayerId;
        if (e.Type == SimEventType.MatchContinued) { _ended = false; return; }
        SoundId? cue;
        if (e.Type == SimEventType.ShipAttacked)
            cue = player != 0 && e.PlayerId != player && sim.State.Ships.TryGetValue((int)e.Value, out var hit) && hit.OwnerId == player ? SoundId.Urgent : null;
        else
        {
            var won = e.Type == SimEventType.MatchEnded && sim.State.Players.TryGetValue(player, out var me) && sim.State.Victory.IsWinner(me);
            cue = EventCues.Of(e, player, won);
        }
        if (cue is not { } id) return;
        if (SoundCatalog.IsStinger(id))
        {
            if (_ended) return;
            _ended = true;
        }
        else if (_ended || Muted(e)) return;
        var type = (int)e.Type;
        if (type < 0 || type >= _lastCue.Length || _time - _lastCue[type] < EventCues.Repeat(e.Type)) return;
        _lastCue[type] = _time;
        if (id == SoundId.Fire) _fireAt = _time + 6;
        _audio.Play(id, id is SoundId.Fire or SoundId.Plague ? -3f : 0f);
    }

    private bool Muted(SimEvent e)
    {
        if (_log is null) return false;
        return e.Type switch
        {
            SimEventType.SettlementLost => false,
            SimEventType.BuildingAttacked or SimEventType.ShipAttacked => _log.IsMuted("attack"),
            SimEventType.ResidentsEmigrated => _log.IsMuted("emigration"),
            SimEventType.RouteWarning => _log.IsMuted($"route:{(RouteWarning)(int)e.Value}"),
            SimEventType.DiplomacyOfferReceived => _log.IsMuted("diplomacy:offer"),
            SimEventType.DiplomacyFavorPosted => _log.IsMuted("diplomacy:favor"),
            >= SimEventType.PirateWaveArrived and <= SimEventType.PirateNoNestSite => _log.IsMuted("pirates"),
            _ => _log.IsMuted(e.Type.ToString()),
        };
    }
}
