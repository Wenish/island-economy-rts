using Godot;
using IslandEconomyRTS.Client.Audio;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Ships of the match (few entities → one <see cref="ShipFigure"/> each). Positions are interpolated between the previous and
/// the current tick using <see cref="SimDriver.InterpolationAlpha"/>; bobbing, heeling, lying alongside a quay and sinking are presentation
/// only. Selection rings: <see cref="SelectionRenderer"/>, foam: <see cref="WakeRenderer"/>,
/// water at the hull: <see cref="HullWaterRenderer"/>.</summary>
public sealed partial class ShipRenderer : Node3D
{
    private sealed class Entry
    {
        public required ShipFigure Figure;
        public int OwnerId, MaxHealth;
        /// <summary>Displayed speed (tiles) and turn (radians) per second of game time, smoothed.</summary>
        public float Speed, Turn;
        public float LastX, LastZ, LastRot;
        public Color Paint;
        public double PrevX, PrevY, PrevRot;
        /// <summary>Way towards the berth (0 = where the match has the ship, 1 = alongside) and the berth itself.</summary>
        public float Berthed, BerthYaw;
        public Vector2 BerthShift;
        public bool Resting;
        /// <summary>Dock and cargo of the last tick heard, for the harbour bell and cargo sounds.</summary>
        public int Docked = -1, Cargo;
        public long Heard = -1;
    }

    private sealed class Wreck
    {
        public required ShipFigure Figure;
        public required Entry Ship;
        public Vector3 From;
        public float Heading, Side, Age;
        public int Puffs, Id;
    }

    private SimDriver _driver = null!;
    private readonly Dictionary<int, Entry> _entries = new();
    private readonly List<int> _remove = new();
    private readonly HashSet<int> _sunk = new();
    private readonly List<Wreck> _wrecks = new();
    private readonly WakeRenderer _wakes = new() { Name = "WakeRenderer" };
    private readonly HullWaterRenderer _hullWater = new() { Name = "HullWaterRenderer" };
    private double _time;

    private GameSimulation Sim => _driver.Sim;

    /// <summary>Set by the game root; null in previews.</summary>
    public Atmosphere? Air { get; set; }
    /// <summary>Boats of the fishing huts, whose water is drawn here (DD-151).</summary>
    public FishingBoats? Boats { get; set; }
    public ImpactRenderer? Impacts { get; set; }

    /// <summary>Ships that are going down right now, and all that went down so far (scenario test).</summary>
    internal int Sinking => _wrecks.Count;
    internal int SunkCount { get; private set; }

    public void Initialize(SimDriver driver, Selection selection)
    {
        _driver = driver;
        _ = selection; // rings are drawn by SelectionRenderer
        _driver.BeforeTick += CapturePrevious;
        _driver.EventRaised += OnSimEvent;
        AddChild(_wakes);
        AddChild(_hullWater);
        ShipModels.Prepare(Sim.Content.Ships.Select(s => s.VisualId));
    }

    public override void _ExitTree()
    {
        if (_driver is null) return;
        _driver.BeforeTick -= CapturePrevious;
        _driver.EventRaised -= OnSimEvent;
    }

    private void OnSimEvent(SimEvent e)
    {
        if (e.Type == SimEventType.ShipDestroyed) _sunk.Add(e.EntityId);
    }

    private void CapturePrevious()
    {
        foreach (var ship in Sim.State.Ships.Values)
        {
            if (!_entries.TryGetValue(ship.Id, out var e)) continue;
            e.PrevX = ship.X;
            e.PrevY = ship.Y;
            e.PrevRot = ship.Rotation;
        }
    }

    /// <summary>Displayed world position of a ship (for camera focus / picking).</summary>
    public Vector3? GetShipPosition(int shipId) => _entries.TryGetValue(shipId, out var e) ? e.Figure.Position : null;

    /// <summary>Displayed position, yaw and model of a ship (selection ring, health bar).</summary>
    public (Vector3 Position, float Yaw, ShipModels.Model Model)? GetShipPose(int shipId) =>
        _entries.TryGetValue(shipId, out var e) ? (e.Figure.Position, e.Figure.Rotation.Y, e.Figure.Model) : null;

    public ShipFigure? GetFigure(int shipId) => _entries.TryGetValue(shipId, out var e) ? e.Figure : null;

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("Ships", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        _time += delta;
        var alpha = _driver.InterpolationAlpha;
        var gameDelta = Sim.IsPaused ? 0f : (float)(delta * Sim.TicksPerRealSecond / SimConstants.TicksPerSecond);
        _wakes.Advance(gameDelta);
        _hullWater.Begin(_time, gameDelta);
        var sea = Air?.Air.Sea ?? 0f;
        var lamps = Air is { Air.Lamps: > 0.01f };
        var view = ViewAngle(this);
        ViewDetail.Update(this);
        var audio = WorldAudio.Active;
        foreach (var ship in Sim.State.Ships.Values)
        {
            if (!_entries.TryGetValue(ship.Id, out var e))
            {
                e = Create(ship);
                _entries[ship.Id] = e;
            }
            else if (e.OwnerId != ship.OwnerId) ApplyOwner(e, ship.OwnerId); // sold to another player (DD-061)
            var x = Mathf.Lerp(e.PrevX, ship.X, alpha);
            var z = Mathf.Lerp(e.PrevY, ship.Y, alpha);
            var rot = Mathf.LerpAngle(e.PrevRot, ship.Rotation, alpha);
            if (_driver.Prediction is { } prediction && prediction.TryGetPose(ship.Id, out var pose))
                (x, z, rot) = (pose.X, pose.Y, pose.Rotation);
            UpdateMotion(e, (float)x, (float)z, (float)rot, (float)delta, gameDelta);
            var (at, heading) = Alongside(e, (float)delta);
            _hullWater.Track(ship.Id, e.Figure.Model, at, heading, ViewDetail.Sees(at.X, at.Y, HullWaterMargin), rests: ship.Speed < 0.01);
            _wakes.Track(ship.Id, at, heading, e.Figure.Model.Length, e.Figure.Model.Beam, e.Speed, e.Turn);
            if (audio is not null && e.Heard != Sim.CurrentTick) Listen(audio, e, ship);
            if (!ViewDetail.Sees((float)x, (float)z, OffscreenMargin) && !ViewDetail.Turn(ship.Id)) continue;
            // Out of view there is nothing to glide: she comes into view as she is.
            e.Figure.SetDamage(1f - ship.Health / (float)Math.Max(e.MaxHealth, 1), ship.Id, ViewDetail.Sees((float)x, (float)z, HullWaterMargin) ? gameDelta : 10f);
            e.Figure.Pose(at, heading, _time, sea, ship.Id);
            e.Figure.LightLantern(lamps);
            e.Figure.TrimSails(heading - view, (float)delta);
            ShowLoad(e.Figure, ship);
            e.Figure.Smoke(Impacts, gameDelta);
            e.Figure.SetWhiteFlag(ship.IsSurrendered(Sim.State.Tick));
        }
        _remove.Clear();
        foreach (var id in _entries.Keys)
            if (!Sim.State.Ships.ContainsKey(id)) _remove.Add(id);
        foreach (var id in _remove)
        {
            var e = _entries[id];
            _entries.Remove(id);
            if (_sunk.Contains(id)) StartSinking(e, id);
            else e.Figure.QueueFree(); // sold, scuttled or gone with a loaded game
        }
        _sunk.Clear();
        var forget = Boats?.Show(_wakes, _hullWater, gameDelta) == true;
        if (forget || _remove.Count > 0) _wakes.Forget(id => _entries.ContainsKey(id) || Boats?.HasWake(id) == true);
        _wakes.Build();
        UpdateWrecks(gameDelta);
        _hullWater.End();
    }

    /// <summary>Direction in which the camera looks, as an angle on the map.</summary>
    internal static float ViewAngle(Node3D node)
    {
        var ahead = node.GetViewport().GetCamera3D() is { } camera ? -camera.GlobalBasis.Z : Vector3.Back;
        return Mathf.Atan2(ahead.Z, ahead.X);
    }

    /// <summary>DD-135: a bell when a ship docks and crates when its cargo changes at the quay.</summary>
    private void Listen(WorldAudio audio, Entry e, ShipState ship)
    {
        e.Heard = Sim.CurrentTick;
        var cargo = 0;
        foreach (var slot in ship.Cargo)
            if (slot.Resource is not null && slot.Amount > 0) cargo += slot.Amount;
        if (e.Docked >= 0)
        {
            var at = new Vector3(e.LastX, TerrainHeights.WaterLevel + 0.5f, e.LastZ);
            if (ship.DockedAtId != 0 && ship.DockedAtId != e.Docked) audio.Play(SoundId.HarbourBell, at);
            else if (cargo != e.Cargo && (ship.DockedAtId != 0 || e.Docked != 0 || ship.WaitTicks > 0)) audio.Play(SoundId.Cargo, at);
        }
        (e.Docked, e.Cargo) = (ship.DockedAtId, cargo);
    }

    private static void ShowLoad(ShipFigure figure, ShipState ship)
    {
        var used = 0;
        foreach (var slot in ship.Cargo)
            if (slot.Resource is not null && slot.Amount > 0) used++;
        figure.SetLoad(ship.Cargo.Count == 0 ? 0f : used / (float)ship.Cargo.Count, ship.MountedCannons, ship.EmbarkedCount);
    }

    /// <summary>Speed and turn over ground, and the lean that follows from them.</summary>
    private static void UpdateMotion(Entry e, float x, float z, float rot, float delta, float gameDelta)
    {
        if (gameDelta > 0f)
        {
            var follow = 1f - Mathf.Exp(-gameDelta * 6f);
            e.Speed = Mathf.Lerp(e.Speed, Mathf.Min(new Vector2(x - e.LastX, z - e.LastZ).Length() / gameDelta, 5f), follow);
            e.Turn = Mathf.Lerp(e.Turn, Mathf.Clamp(Mathf.AngleDifference(e.LastRot, rot) / gameDelta, -3f, 3f), follow);
        }
        (e.LastX, e.LastZ, e.LastRot) = (x, z, rot);
        e.Figure.Lean(e.Speed, e.Turn, gameDelta > 0f, delta);
    }

    // ---------------------------------------------------------------- berths

    /// <summary>Gap between hull and quay.</summary>
    private const float Fender = 0.10f;

    /// <summary>In the match a ship stops on the tile in front of a quay, whatever its size and heading. On screen a resting ship turns
    /// parallel to the wall and moves off it by half its beam, so that no hull stands in the stone.</summary>
    private (Vector2 At, float Heading) Alongside(Entry e, float delta)
    {
        var at = new Vector2(e.LastX, e.LastZ);
        var rests = e.Speed < 0.06f && Mathf.Abs(e.Turn) < 0.05f;
        if (rests && !e.Resting) FindBerth(e, at);
        e.Resting = rests;
        e.Berthed = Mathf.MoveToward(e.Berthed, rests ? 1f : 0f, delta * (rests ? 0.5f : 1.2f));
        if (e.Berthed <= 0f) return (at, e.LastRot);
        var share = Mathf.SmoothStep(0f, 1f, e.Berthed);
        return (at + e.BerthShift * share, e.LastRot + e.BerthYaw * share);
    }

    private void FindBerth(Entry e, Vector2 at)
    {
        (e.BerthShift, e.BerthYaw) = (Vector2.Zero, 0f);
        var (tx, ty) = (Mathf.FloorToInt(at.X), Mathf.FloorToInt(at.Y));
        var (model, best, wall) = (e.Figure.Model, 1.6f, Vector2.Zero);
        // Nearest wall in one of the four directions of the grid; quays and cliffs follow it.
        foreach (var d in (ReadOnlySpan<Vector2I>)[new(1, 0), new(-1, 0), new(0, 1), new(0, -1)])
            for (var i = 1; i <= 2; i++)
            {
                if (!IsSolid(tx + d.X * i, ty + d.Y * i)) continue;
                var gap = d.X > 0 ? tx + i - at.X : d.X < 0 ? at.X - (tx - i + 1) : d.Y > 0 ? ty + i - at.Y : at.Y - (ty - i + 1);
                if (gap < best) (best, wall) = (gap, d);
                break;
            }
        if (wall == Vector2.Zero) return;
        var along = Mathf.Atan2(wall.X, -wall.Y);
        var turn = Mathf.AngleDifference(e.LastRot, along);
        if (Mathf.Abs(turn) > Mathf.Pi / 2f) turn = Mathf.AngleDifference(e.LastRot, along + Mathf.Pi);
        e.BerthYaw = turn;
        e.BerthShift = -wall * Mathf.Max(0f, model.Beam / 2f + Fender - best);
    }

    private bool IsSolid(int x, int y) => Sim.Map.InBounds(x, y) && (!TerrainInfo.IsNavigable(Sim.Map.GetTerrain(x, y)) || Sim.Grid.BuildingAt(new TilePos(x, y)) != 0);

    // ---------------------------------------------------------------- hits

    /// <summary>How far off the hull (tiles) a ball still counts as a hit on it.</summary>
    private const float HitReach = 0.12f;

    /// <summary>Shows a ball that lands at <paramref name="point"/>, if a ship is there: on the side that faces the shooter, on the ship as
    /// drawn (alongside a quay she lies beside her place in the match). The ship that goes down by this very ball is hit too: the match
    /// has already taken her out by the time the ball arrives on screen.</summary>
    public bool Strike(Vector3 point, Vector3 from, int salt)
    {
        foreach (var e in _entries.Values)
            if (Strike(e, point, from, salt)) return true;
        foreach (var w in _wrecks)
            if (w.Age < 0.6f && Strike(w.Ship, point, from, salt)) return true;
        return false;
    }

    private bool Strike(Entry e, Vector3 point, Vector3 from, int salt)
    {
        var model = e.Figure.Model;
        var local = (new Vector2(point.X, point.Z) - new Vector2(e.LastX, e.LastZ)).Rotated(-e.LastRot);
        var half = (model.Length - model.Beam) / 2f;
        if (local.DistanceTo(new Vector2(Mathf.Clamp(local.X, -half, half), 0f)) > model.Beam / 2f + HitReach) return false;
        var side = (e.Figure.GlobalTransform.AffineInverse() * from).Z < 0f ? -1f : 1f;
        e.Figure.Strike(Impacts, local.X + model.Hull.Middle, side, 0.35f + 0.50f * TerrainHeights.Hash01(salt, 3, 91), e.Paint);
        return true;
    }

    // ---------------------------------------------------------------- sinking

    private void StartSinking(Entry e, int id)
    {
        SunkCount++;
        // Leans to the side to which she was rolling.
        _wrecks.Add(new Wreck { Figure = e.Figure, Ship = e, From = e.Figure.Position, Heading = -e.Figure.Rotation.Y, Id = id, Side = e.Figure.Rotation.X < 0 || (e.Figure.Rotation.X == 0 && id % 2 == 0) ? -1f : 1f });
        e.Figure.LightLantern(false);
        e.Figure.SetWhiteFlag(false);
        WorldAudio.Active?.Play(SoundId.ShipSink, e.Figure.Position);
    }

    private void UpdateWrecks(float gameDelta)
    {
        for (var i = _wrecks.Count - 1; i >= 0; i--)
        {
            var w = _wrecks[i];
            w.Age += gameDelta;
            var progress = w.Age / ShipFigure.SinkSeconds;
            if (progress >= 1f)
            {
                w.Figure.QueueFree();
                _wrecks.RemoveAt(i);
                continue;
            }
            // The water closes over her long before she is gone.
            var left = 1f - Mathf.SmoothStep(0f, 0.5f, progress);
            _hullWater.Track(w.Id, w.Figure.Model, new Vector2(w.From.X, w.From.Z), w.Heading, ViewDetail.Sees(w.From.X, w.From.Z, HullWaterMargin), left, rests: false);
            w.Figure.SetDamage(1f, w.Id, gameDelta, burns: progress < 0.22f);
            w.Figure.Sink(w.From, w.Heading, w.Side, progress);
            if (progress < 0.45f) w.Figure.Smoke(Impacts, gameDelta);
            // Spray along the hull while she goes under.
            if (w.Puffs >= (int)(progress * 12f)) continue;
            var along = (TerrainHeights.Hash01(w.Puffs, i, 31) - 0.5f) * w.Figure.Model.Length * 0.9f;
            Impacts?.Sinking(new Vector3(w.From.X + Mathf.Cos(w.Heading) * along, TerrainHeights.WaterLevel, w.From.Z + Mathf.Sin(w.Heading) * along), w.Puffs % 2 == 0);
            w.Puffs++;
        }
    }

    /// <summary>Tiles around the view in which ships still move smoothly.</summary>
    private const float OffscreenMargin = 12f;
    /// <summary>The same for the water at the hull: half a ship and <see cref="ShipHull.SkirtReach"/>.</summary>
    private const float HullWaterMargin = 3f;

    private Entry Create(ShipState ship)
    {
        var def = Sim.Content.FindShip(ship.DefId);
        var figure = new ShipFigure(def?.VisualId ?? "") { Name = $"Ship_{ship.Id}" };
        AddChild(figure);
        var entry = new Entry
        {
            Figure = figure, MaxHealth = def?.MaxHealth ?? ship.Health, PrevX = ship.X, PrevY = ship.Y, PrevRot = ship.Rotation,
            LastX = (float)ship.X, LastZ = (float)ship.Y, LastRot = (float)ship.Rotation, Berthed = 1f,
        };
        ApplyOwner(entry, ship.OwnerId);
        ShowLoad(figure, ship);
        return entry;
    }

    /// <summary>Sails and strakes in the owner's colour; other ship types in the hands of pirates (DD-069) also fly a black flag.</summary>
    private void ApplyOwner(Entry e, int ownerId)
    {
        e.OwnerId = ownerId;
        var isPlayer = Sim.State.Players.TryGetValue(ownerId, out var owner);
        var colour = isPlayer ? owner!.Color
            : ownerId == 0 ? "#e6c36a"
            : PirateRules.CrewDefinition(Sim, ownerId)?.Color ?? "#202020";
        e.Paint = new Color(colour);
        e.Figure.SetOwner(colour, !isPlayer && ownerId != 0);
    }

    /// <summary>Ship under a point of the water (own ones only with an <paramref name="ownerId"/>), or 0. Hull and sails count: a sail
    /// is drawn above the water behind the ship, so the point below the mouse can be well off the hull.</summary>
    public int PickShip(Vector3 ground, int ownerId)
    {
        const float reach = 0.55f;
        var best = 0;
        var bestD = reach;
        var back = GetViewport()?.GetCamera3D() is { } camera ? -camera.GlobalBasis.Z : Vector3.Down;
        var perHeight = back.Y < -0.1f ? new Vector2(back.X, back.Z) / -back.Y : Vector2.Zero;
        var point = new Vector2(ground.X, ground.Z);
        foreach (var (id, e) in _entries)
        {
            if (!Sim.State.Ships.TryGetValue(id, out var s) || (ownerId != 0 && s.OwnerId != ownerId)) continue;
            var (model, at) = (e.Figure.Model, new Vector2(e.Figure.Position.X, e.Figure.Position.Z));
            var ahead = Vector2.FromAngle(-e.Figure.Rotation.Y) * model.Length / 2f;
            var top = at + perHeight * model.Height * 0.8f;
            var d = Mathf.Min(Distance(at - ahead, at + ahead), Distance(at, top) + 0.1f) - model.Beam / 2f;
            if (d >= bestD) continue;
            (bestD, best) = (d, id);
        }
        return best;

        float Distance(Vector2 a, Vector2 b) => point.DistanceTo(Geometry2D.GetClosestPointToSegment(point, a, b));
    }
}
