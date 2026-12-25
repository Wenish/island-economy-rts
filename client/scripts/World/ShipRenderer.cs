using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Systems.Pirates;

namespace IslandEconomyRTS.Client.World;

/// <summary>Ships (few entities → one node each). Positions are interpolated between the previous and the
/// current tick using <see cref="SimDriver.InterpolationAlpha"/>; bobbing and heeling are presentation only. Selection
/// rings: <see cref="SelectionRenderer"/>, foam: <see cref="WakeRenderer"/>.</summary>
public sealed partial class ShipRenderer : Node3D
{
    private sealed class Entry
    {
        public required Node3D Root;
        public required MeshInstance3D Hull;
        /// <summary>Main mast top of the model, where the extra flags fly.</summary>
        public required Vector3 MastTop;
        public MeshInstance3D? WhiteFlag, SkullFlag;
        public MeshInstance3D? Lantern;
        public Vector3 LanternAt;
        public int OwnerId;
        /// <summary>Displayed speed (tiles) and turn (radians) per second of game time, smoothed.</summary>
        public float Speed, Turn;
        public float Heel, HeelSpeed;
        /// <summary>Angle of the yards and the side to which they are hauled; side of the triangular sails.</summary>
        public float Trim, TrimSide = 1f, Tack, TackSide = 1f;
        public Vector2 TrimSet = new(float.NaN, 0);
        public bool Pirate;
        public float LastX, LastZ, LastRot, Length;
        public double PrevX, PrevY, PrevRot;
    }

    private SimDriver _driver = null!;
    private readonly Dictionary<int, Entry> _entries = new();
    private readonly List<int> _remove = new();
    private readonly WakeRenderer _wakes = new() { Name = "WakeRenderer" };
    private double _time;

    private GameSimulation Sim => _driver.Sim;

    public void Initialize(SimDriver driver, Selection selection)
    {
        _driver = driver;
        _ = selection; // rings are drawn by SelectionRenderer
        _driver.BeforeTick += CapturePrevious;
        AddChild(_wakes);
    }

    public override void _ExitTree()
    {
        if (_driver is not null) _driver.BeforeTick -= CapturePrevious;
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

    /// <summary>Interpolated world position of a ship (for camera focus / picking).</summary>
    public Vector3? GetShipPosition(int shipId) => _entries.TryGetValue(shipId, out var e) ? e.Root.Position : null;

    /// <summary>Interpolated position, yaw and hull length of a ship (selection ring).</summary>
    public (Vector3 Position, float Yaw, float Length)? GetShipPose(int shipId) =>
        _entries.TryGetValue(shipId, out var e) ? (e.Root.Position, -e.LastRot, e.Length) : null;

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("Ships", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        _time += delta;
        var alpha = _driver.InterpolationAlpha;
        var gameDelta = Sim.IsPaused ? 0f : (float)(delta * Sim.TicksPerRealSecond / SimConstants.TicksPerSecond);
        _wakes.Advance(gameDelta);
        var sea = Air?.Air.Sea ?? 0f;
        var rough = 1f + sea * 1.8f;
        var lamps = Air is { Air.Lamps: > 0.01f };
        var ahead = GetViewport().GetCamera3D() is { } camera ? -camera.GlobalBasis.Z : Vector3.Back;
        var view = Mathf.Atan2(ahead.Z, ahead.X);
        ViewDetail.Update(this);
        foreach (var ship in Sim.State.Ships.Values)
        {
            if (!_entries.TryGetValue(ship.Id, out var e))
            {
                e = Create(ship.Id, ship.OwnerId, ship.DefId);
                e.PrevX = ship.X;
                e.PrevY = ship.Y;
                e.PrevRot = ship.Rotation;
                (e.LastX, e.LastZ, e.LastRot) = ((float)ship.X, (float)ship.Y, (float)ship.Rotation);
                _entries[ship.Id] = e;
            }
            else if (e.OwnerId != ship.OwnerId) ApplyOwner(e, ship.OwnerId); // sold to another player (DD-061)
            var x = Mathf.Lerp(e.PrevX, ship.X, alpha);
            var z = Mathf.Lerp(e.PrevY, ship.Y, alpha);
            var rot = Mathf.LerpAngle(e.PrevRot, ship.Rotation, alpha);
            if (_driver.Prediction is { } prediction && prediction.TryGetPose(ship.Id, out var pose))
                (x, z, rot) = (pose.X, pose.Y, pose.Rotation);
            UpdateMotion(e, (float)x, (float)z, (float)rot, (float)delta, gameDelta);
            _wakes.Track(ship.Id, new Vector2((float)x, (float)z), (float)rot, e.Length, e.Speed, e.Turn);
            if (!ViewDetail.Sees((float)x, (float)z, OffscreenMargin) && !ViewDetail.Turn(ship.Id)) continue;
            var bob = (float)Math.Sin(_time * 1.7 + ship.Id) * 0.03f * rough;
            var roll = (float)Math.Sin(_time * 1.3 + ship.Id * 2) * 0.04f * rough + e.Heel;
            var pitch = (float)Math.Sin(_time * 1.55 + ship.Id * 3) * 0.075f * sea; // the bow climbs the swell in rough sea only
            e.Root.Position = new Vector3((float)x, TerrainHeights.WaterLevel + bob + 0.02f, (float)z);
            // Sim rotation: 0 = +X, counter-clockwise towards +Y (= world +Z) → negative Godot yaw.
            e.Root.Rotation = new Vector3(roll, -(float)rot, pitch);
            LightLantern(e, lamps);
            TrimSails(e, (float)rot - view, (float)delta);
            if (e.WhiteFlag is { } flag && flag.Visible != ship.IsSurrendered(Sim.State.Tick)) flag.Visible = !flag.Visible;
        }
        _remove.Clear();
        foreach (var id in _entries.Keys)
            if (!Sim.State.Ships.ContainsKey(id)) _remove.Add(id);
        foreach (var id in _remove)
        {
            _entries[id].Root.QueueFree();
            _entries.Remove(id);
        }
        if (_remove.Count > 0) _wakes.Forget(_entries.ContainsKey);
        _wakes.Build();
    }

    /// <summary>Speed and turn over ground, and the hull that leans out of a turn and swings back like a pendulum.</summary>
    private static void UpdateMotion(Entry e, float x, float z, float rot, float delta, float gameDelta)
    {
        if (gameDelta > 0f)
        {
            var follow = 1f - Mathf.Exp(-gameDelta * 6f);
            e.Speed = Mathf.Lerp(e.Speed, Mathf.Min(new Vector2(x - e.LastX, z - e.LastZ).Length() / gameDelta, 5f), follow);
            e.Turn = Mathf.Lerp(e.Turn, Mathf.Clamp(Mathf.AngleDifference(e.LastRot, rot) / gameDelta, -3f, 3f), follow);
        }
        (e.LastX, e.LastZ, e.LastRot) = (x, z, rot);
        const float swing = 4.2f, damping = 0.38f;
        var target = gameDelta > 0f ? Mathf.Clamp(-e.Turn * (0.035f + 0.030f * e.Speed), -MaxHeel, MaxHeel) : 0f;
        var step = Mathf.Min(delta, 0.05f);
        e.HeelSpeed += ((target - e.Heel) * swing * swing - 2f * damping * swing * e.HeelSpeed) * step;
        e.Heel += e.HeelSpeed * step;
    }

    /// <summary>The crew hauls the yards around so that the sails show their face to the viewer: square sails that point edge-on
    /// would leave a ship without its outline. Presentation only.</summary>
    /// <param name="angle">Heading relative to the direction of view.</param>
    private static void TrimSails(Entry e, float angle, float delta)
    {
        var fresh = float.IsNaN(e.TrimSet.X);
        float side = Mathf.Sin(2f * angle), tack = Mathf.Sin(angle);
        if (Mathf.Abs(side) > 0.12f || fresh) e.TrimSide = side < 0 ? -1f : 1f;
        if (Mathf.Abs(tack) > 0.10f || fresh) e.TackSide = tack < 0 ? -1f : 1f;
        e.Trim = Mathf.MoveToward(e.Trim, e.TrimSide * ShipKit.Brace, fresh ? 9f : delta * 0.7f);
        e.Tack = Mathf.MoveToward(e.Tack, e.TackSide, fresh ? 9f : delta * 1.4f);
        var set = new Vector2(e.Trim, e.Tack);
        if (!fresh && set.IsEqualApprox(e.TrimSet)) return;
        e.TrimSet = set;
        e.Hull.SetInstanceShaderParameter("trim", set);
    }

    /// <summary>Art lab: ships as dark outlines, so only their shape tells them apart.</summary>
    public static bool Silhouette { get; set; }
    private static ShaderMaterial SilhouetteMaterial => Materials.ForShip("#000000");

    /// <summary>Tiles around the view in which ships still move smoothly.</summary>
    private const float OffscreenMargin = 12f;

    /// <summary>Strongest lean in a turn, in radians.</summary>
    private const float MaxHeel = 0.15f;

    /// <summary>Set by the game root; null in previews.</summary>
    public Atmosphere? Air { get; set; }

    private static readonly ArrayMesh LanternMesh = BuildLanternMesh();

    /// <summary>Two planes that the shader places: the reflection on the water and the glow around the lantern.</summary>
    private static ArrayMesh BuildLanternMesh()
    {
        ReadOnlySpan<Vector2> corners = [new(0, 0), new(1, 0), new(1, 1), new(0, 0), new(1, 1), new(0, 1)];
        var (uv, part) = (new Vector2[12], new Vector2[12]);
        for (var i = 0; i < 12; i++) (uv[i], part[i]) = (corners[i % 6], new Vector2(i / 6, 0));
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[12];
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.TexUV2] = part;
        var mesh = new ArrayMesh { CustomAabb = new Aabb(new Vector3(-2.2f, -2f, -2.2f), new Vector3(4.4f, 3f, 4.4f)) };
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>At night the stern lantern glows and throws a trail of warm strokes on the water, which stays level while the ship rolls.</summary>
    private static void LightLantern(Entry e, bool lit)
    {
        if (!lit)
        {
            if (e.Lantern is { Visible: true } off) off.Visible = false;
            return;
        }
        if (e.Lantern is null)
        {
            e.Lantern = new MeshInstance3D { Name = "LanternLight", Mesh = LanternMesh, MaterialOverride = Materials.LampPool, TopLevel = true, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            e.Root.AddChild(e.Lantern);
        }
        e.Lantern.Visible = true;
        e.Lantern.GlobalTransform = new Transform3D(Basis.Identity, e.Root.Transform * e.LanternAt);
    }

    private Entry Create(int id, int ownerId, string defId)
    {
        var root = new Node3D { Name = $"Ship_{id}" };
        var model = ShipModels.Get(Sim.Content.FindShip(defId)?.VisualId ?? "");
        var mesh = new MeshInstance3D { Mesh = model.Mesh, MaterialOverride = Silhouette ? SilhouetteMaterial : null };
        var whiteFlag = new MeshInstance3D { Name = "WhiteFlag", Mesh = WhiteFlag, Position = model.MastTop, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        mesh.AddChild(whiteFlag);
        root.AddChild(mesh);
        AddChild(root);
        var entry = new Entry { Root = root, Hull = mesh, MastTop = model.MastTop, WhiteFlag = whiteFlag, Length = model.Length, LanternAt = model.Lantern, Pirate = model.Pirate };
        ApplyOwner(entry, ownerId);
        return entry;
    }

    /// <summary>Sails in the owner's colour; pirates (DD-069) also fly a black skull flag on the main mast.</summary>
    private void ApplyOwner(Entry e, int ownerId)
    {
        e.OwnerId = ownerId;
        var isPlayer = Sim.State.Players.TryGetValue(ownerId, out var owner);
        var color = isPlayer ? owner!.Color
            : ownerId == 0 ? "#e6c36a"
            : PirateRules.CrewDefinition(Sim, ownerId)?.Color ?? "#202020";
        e.Hull.SetSurfaceOverrideMaterial(1, Materials.ForShip(color));

        var skull = !isPlayer && ownerId != 0 && !e.Pirate; // pirate ships show who they are on their sails
        if (skull && e.SkullFlag is null)
        {
            e.SkullFlag = new MeshInstance3D { Name = "SkullFlag", Mesh = SkullFlag, Position = e.MastTop, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            e.Hull.AddChild(e.SkullFlag);
        }
        else if (e.SkullFlag is { } flag) flag.Visible = skull;
    }

    private static readonly ArrayMesh SkullFlag = BuildFlag(ArtStyle.Tarred.On(Surface.Cloth), true);
    private static readonly ArrayMesh WhiteFlag = BuildFlag(ArtStyle.PlasterWhite.On(Surface.Cloth), false);
    /// <summary>Extra flag on a short staff above the main mast (origin = mast top); it flies aft. The skull shows on
    /// both sides.</summary>
    private static ArrayMesh BuildFlag(Paint cloth, bool skull)
    {
        var k = new MeshKit();
        k.Cylinder(new Vector3(0, -0.05f, 0), 0.018f, 0.50f, ArtStyle.WoodDark, 5);
        k.Box(new Vector3(-0.25f, 0.14f, 0), new Vector3(0.46f, 0.30f, 0.02f), cloth);
        if (skull)
            foreach (var z in new[] { -0.014f, 0.014f })
            {
                k.Lump(new Vector3(-0.25f, 0.33f, z), new Vector3(0.060f, 0.055f, 0.012f), ArtStyle.Bone, 0, 0f);
                k.Box(new Vector3(-0.25f, 0.255f, z), new Vector3(0.070f, 0.035f, 0.012f), ArtStyle.Bone);
                k.Box(new Vector3(-0.25f, 0.205f, z), new Vector3(0.24f, 0.026f, 0.012f), ArtStyle.Bone);
            }
        return k.ToMesh(Materials.Painted);
    }

    /// <summary>Own ship closest to a ground point within <paramref name="radius"/> tiles, or 0.</summary>
    public int PickShip(Vector3 ground, int ownerId, float radius = 1.6f)
    {
        var best = 0;
        var bestD = radius * radius;
        foreach (var (id, e) in _entries)
        {
            if (!Sim.State.Ships.TryGetValue(id, out var s) || (ownerId != 0 && s.OwnerId != ownerId)) continue;
            var d = new Vector2(e.Root.Position.X - ground.X, e.Root.Position.Z - ground.Z).LengthSquared();
            if (d < bestD)
            {
                bestD = d;
                best = id;
            }
        }
        return best;
    }
}
