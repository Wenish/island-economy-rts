using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>One ship as a node: hull, load, damage, flags and lantern, with bobbing, heeling, turning yards and sinking. Knows nothing about the
/// match: <see cref="ShipRenderer"/> and the debug preview tell it what to show (DD-126).</summary>
public sealed partial class ShipFigure : Node3D
{
    /// <summary>Seconds of game time until a sunk ship is gone.</summary>
    public const float SinkSeconds = 3.2f;
    /// <summary>Strongest lean of a light ship in a turn, in radians.</summary>
    private const float MaxHeel = 0.15f;

    private readonly MeshInstance3D _hull = new() { Name = "Hull" };
    private readonly MeshInstance3D _load = new() { Name = "Load" };
    private MeshInstance3D? _whiteFlag, _skullFlag, _lantern, _holes, _fire;
    private ShipLoad.Shown _shown;
    private string _colour = "#ffffff";
    /// <summary>1 for the small trader, less for heavy ships: they roll slower and less.</summary>
    private readonly float _slow, _calm;
    private float _heel, _heelSpeed;
    /// <summary>Angle of the yards and the side to which they are hauled; side of the triangular sails.</summary>
    private float _trim, _trimSide = 1f, _tack, _tackSide = 1f;
    private Vector2 _trimSet = new(float.NaN, 0);

    public ShipFigure(string visualId, bool rigged = true)
    {
        Model = ShipModels.Get(visualId, rigged);
        _slow = Slowness(Model);
        _calm = 1f / Mathf.Pow(Model.Weight, 0.7f);
        _hull.Mesh = Model.Mesh;
        AddChild(_hull);
        _hull.AddChild(_load);
        if (Silhouette) _hull.MaterialOverride = _load.MaterialOverride = Materials.ForShip("#000000");
    }

    public ShipModels.Model Model { get; }

    /// <summary>Art lab and preview: new ships are dark outlines, so only their shape tells them apart.</summary>
    public static bool Silhouette { get; set; }

    /// <summary>Owner's colour (#rrggbb). <paramref name="skull"/> = owned by pirates: ships without dark sails of their own get a flag.</summary>
    public void SetOwner(string colour, bool skull)
    {
        _colour = colour;
        if (Model.Mesh.GetSurfaceCount() > 1) _hull.SetSurfaceOverrideMaterial(1, Materials.ForShip(colour));
        TintLoad();
        skull &= !Model.Pirate;
        if (skull && _skullFlag is null) _hull.AddChild(_skullFlag = Flag("SkullFlag", SkullFlag));
        if (_skullFlag is not null) _skullFlag.Visible = skull;
    }

    /// <summary>Goods, guns and soldiers on deck; cheap when nothing changed.</summary>
    public void SetLoad(float cargoShare, int guns, int troops)
    {
        var shown = ShipLoad.Shown.Of(Model, cargoShare, guns, troops);
        if (shown == _shown) return;
        _shown = shown;
        _load.Mesh = ShipLoad.Get(Model, shown);
        TintLoad();
    }

    public ShipLoad.Shown Shown => _shown;

    private void TintLoad()
    {
        if (_load.Mesh is { } mesh && mesh.GetSurfaceCount() > 1) _load.SetSurfaceOverrideMaterial(1, Materials.ForShip(_colour));
    }

    public void SetWhiteFlag(bool visible)
    {
        if (_whiteFlag is null && !visible) return;
        if (_whiteFlag is null) _hull.AddChild(_whiteFlag = Flag("WhiteFlag", WhiteFlag));
        if (_whiteFlag.Visible != visible) _whiteFlag.Visible = visible;
    }

    private MeshInstance3D Flag(string name, Mesh mesh) =>
        new() { Name = name, Mesh = mesh, Position = Model.MastTop, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };

    // ---------------------------------------------------------------- damage (DD-157)

    private ShipDamage.Shown _wounds;
    private float _damage = -1f, _damageSet, _smokeWait;
    private int _pattern, _smokes;
    private bool _trail;

    /// <summary>Damage as shown: 0 = whole, 1 = about to sink. It follows the match within a second.</summary>
    public float Damage => Mathf.Max(_damage, 0f);
    public ShipDamage.Shown Wounds => _wounds;

    /// <summary>Shows how much of her health a ship has lost: soot, holes, torn sails, flames and a list. The first call shows it at once
    /// (loaded game), later ones by and by.</summary>
    /// <param name="seed">Id of the ship: where she is damaged, the same for all players and after loading.</param>
    /// <param name="burns">False once the water has reached the deck.</param>
    public void SetDamage(float damage, int seed, float gameDelta, bool burns = true)
    {
        damage = Mathf.Clamp(damage, 0f, 1f);
        _pattern = Mathf.PosMod(seed, ShipDamage.Patterns);
        _damage = _damage < 0f ? damage : Mathf.MoveToward(_damage, damage, gameDelta * 0.55f);
        if (_damage == 0f && _damageSet == 0f) return;
        if (Mathf.Abs(_damage - _damageSet) > 0.004f || _damage == 0f && _damageSet != 0f)
        {
            _damageSet = _damage;
            _hull.SetInstanceShaderParameter("damage", new Vector2(_damage, TerrainHeights.Hash01(seed, 7, 57)));
        }
        var wounds = ShipDamage.Shown.Of(_damage, _pattern);
        if (!burns) wounds = wounds with { Flames = 0 };
        if (wounds == _wounds) return;
        if (wounds.Holes != _wounds.Holes || wounds.Pattern != _wounds.Pattern) Show(ref _holes, "Holes", ShipDamage.HolesOf(Model, wounds));
        if (wounds.Flames != _wounds.Flames || wounds.Pattern != _wounds.Pattern) Show(ref _fire, "Fire", ShipDamage.FlamesOf(Model, wounds));
        _wounds = wounds;

        void Show(ref MeshInstance3D? node, string name, ArrayMesh? mesh)
        {
            if (node is null)
            {
                if (mesh is null) return;
                _hull.AddChild(node = new MeshInstance3D { Name = name, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            }
            (node.Mesh, node.Visible) = (mesh, mesh is not null);
        }
    }

    /// <summary>A badly damaged ship smokes: thin and grey at half health, thick and dark on fire. Whoever comes into view already has her
    /// trail.</summary>
    public void Smoke(ImpactRenderer? impacts, float gameDelta)
    {
        if (impacts is null) return;
        var seen = ViewDetail.Sees(Position.X, Position.Z, 2f) && !ViewDetail.Smoke.Gone;
        var fresh = !_trail && seen;
        _trail = seen;
        if (!seen || _damage < ShipDamage.FirstSmoke) return;
        var dark = Mathf.SmoothStep(ShipDamage.FirstSmoke, 0.88f, _damage);
        var gap = Mathf.Lerp(0.34f, 0.15f, dark);
        if (fresh)
        {
            var age = impacts.StartAge;
            for (impacts.StartAge = 0f; impacts.StartAge < 2.8f; impacts.StartAge += gap) Puff();
            impacts.StartAge = age;
            _smokeWait = gap;
        }
        // At most a few at once, after a hitch or at high speed.
        _smokeWait -= Mathf.Min(gameDelta, gap * 4f);
        for (; _smokeWait <= 0f; _smokeWait += gap) Puff();

        void Puff()
        {
            var seats = Math.Max(1, _wounds.Flames);
            impacts.ShipSmoke(GlobalTransform * (ShipDamage.Seat(Model, _smokes++ % seats, _pattern) + new Vector3(0, 0.10f + 0.12f * dark, 0)), dark);
        }
    }

    // ---------------------------------------------------------------- motion

    /// <summary>The hull leans out of a turn and swings back like a pendulum.</summary>
    public void Lean(float speed, float turn, bool running, float delta)
    {
        const float damping = 0.38f;
        var swing = 4.2f * _slow;
        var most = MaxHeel * _calm;
        var target = running ? Mathf.Clamp(-turn * (0.035f + 0.030f * speed) * _calm, -most, most) : 0f;
        var step = Mathf.Min(delta, 0.05f);
        _heelSpeed += ((target - _heel) * swing * swing - 2f * damping * swing * _heelSpeed) * step;
        _heel += _heelSpeed * step;
    }

    /// <summary>A ball strikes this side (1 = starboard, -1 = port) and rolls her away from it; heavy ships barely notice.</summary>
    /// <param name="x">Place along the ship.</param>
    /// <param name="v">Height on the side: 0 = waterline, 1 = rail.</param>
    public void Strike(ImpactRenderer? impacts, float x, float side, float v, Color owner)
    {
        var hull = Model.Hull;
        x = Mathf.Clamp(x, hull.Stern + 0.12f * hull.Length, hull.Bow - 0.12f * hull.Length);
        var (at, normal) = (hull.Side(x, v), hull.Normal(x, v));
        (at.Z, normal.Z) = (at.Z * side, normal.Z * side);
        impacts?.Ship(GlobalTransform * at, GlobalBasis * normal, owner);
        _heelSpeed = Mathf.Clamp(_heelSpeed - side * 0.62f * _calm, -1.1f, 1.1f);
    }

    /// <summary>Rising and falling on the waves in radians: sine 1 = highest. The rings on the water keep time with it.</summary>
    public static double Bobbing(ShipModels.Model model, double time, int seed) => time * 1.7 * Slowness(model) + seed;

    private static float Slowness(ShipModels.Model model) => 1f / Mathf.Sqrt(model.Weight);

    /// <summary>Places the ship. <paramref name="heading"/> = simulation angle, <paramref name="sea"/> = 0 calm to 1 storm,
    /// <paramref name="seed"/> keeps neighbours out of step.</summary>
    public void Pose(Vector2 at, float heading, double time, float sea, int seed)
    {
        var rough = (1f + sea * 1.8f) * _calm;
        var bob = (float)Math.Sin(Bobbing(Model, time, seed)) * 0.03f * rough;
        var roll = (float)Math.Sin(time * 1.3 * _slow + seed * 2) * 0.04f * rough + _heel;
        var pitch = (float)Math.Sin(time * 1.55 * _slow + seed * 3) * (0.008f + 0.075f * sea) * _calm; // the bow climbs the swell in rough sea
        // A ship close to sinking lies deeper and leans to one side.
        var full = Mathf.SmoothStep(0.62f, 1f, Damage);
        roll += (_pattern % 2 == 0 ? 0.075f : -0.075f) * full;
        bob -= 0.045f * full;
        // Sim rotation: 0 = +X, counter-clockwise towards +Y (= world +Z), so the Godot yaw is negative.
        // One write for both: each one moves every child node.
        Transform = new Transform3D(Basis.FromEuler(new Vector3(roll, -heading, pitch)), new Vector3(at.X, TerrainHeights.WaterLevel + bob + 0.02f, at.Y));
    }

    /// <summary>Goes down over the stern: first she leans over, then she slides under. <paramref name="progress"/> 0 to 1.</summary>
    public void Sink(Vector3 from, float heading, float side, float progress)
    {
        var lean = Mathf.SmoothStep(0f, 0.7f, progress);
        var down = progress * progress * (3f - 2f * progress);
        Transform = new Transform3D(Basis.FromEuler(new Vector3(side * 0.75f * lean, -heading, 0.38f * lean)), from + new Vector3(0, -(Model.Height + 0.35f) * down, 0));
    }

    /// <summary>The crew hauls the yards around so that the sails show their face to the viewer: square sails that point edge-on would
    /// leave a ship without its outline.</summary>
    /// <param name="angle">Heading relative to the direction of view.</param>
    public void TrimSails(float angle, float delta)
    {
        var fresh = float.IsNaN(_trimSet.X);
        float side = Mathf.Sin(2f * angle), tack = Mathf.Sin(angle);
        if (Mathf.Abs(side) > 0.12f || fresh) _trimSide = side < 0 ? -1f : 1f;
        if (Mathf.Abs(tack) > 0.10f || fresh) _tackSide = tack < 0 ? -1f : 1f;
        _trim = Mathf.MoveToward(_trim, _trimSide * ShipKit.Brace, fresh ? 9f : delta * 0.7f * _slow);
        _tack = Mathf.MoveToward(_tack, _tackSide, fresh ? 9f : delta * 1.4f * _slow);
        var set = new Vector2(_trim, _tack);
        if (!fresh && set.IsEqualApprox(_trimSet)) return;
        _trimSet = set;
        _hull.SetInstanceShaderParameter("trim", set);
    }

    // ---------------------------------------------------------------- guns

    /// <summary>Guns that can fire at a world position (on that side), and whether there are any.</summary>
    public int GunsTowards(Vector3 target)
    {
        var starboard = (GlobalTransform.AffineInverse() * target).Z >= 0;
        return starboard ? (_shown.Guns + 1) / 2 : _shown.Guns / 2;
    }

    /// <summary>World position of the muzzle of gun <paramref name="n"/> on the side of the target, and its direction.</summary>
    public (Vector3 At, Vector3 Out) Muzzle(Vector3 target, int n)
    {
        var starboard = (GlobalTransform.AffineInverse() * target).Z >= 0;
        var count = GunsTowards(target);
        if (count == 0) return (GlobalTransform * new Vector3(0, 0.45f, 0), Vector3.Zero);
        var (at, dir) = ShipLoad.Gun(Model, n % count * 2 + (starboard ? 0 : 1));
        return (GlobalTransform * (at + dir * (ShipLoad.Barrel + 0.02f)), GlobalBasis * dir);
    }

    // ---------------------------------------------------------------- lantern and flags

    /// <summary>At night the stern lantern glows and throws a trail of warm strokes on the water, which stays level while the ship rolls.</summary>
    public void LightLantern(bool lit)
    {
        if (!lit)
        {
            if (_lantern is { Visible: true } off) off.Visible = false;
            return;
        }
        if (_lantern is null)
        {
            _lantern = new MeshInstance3D { Name = "LanternLight", Mesh = LanternMesh, MaterialOverride = Materials.LampPool, TopLevel = true, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(_lantern);
        }
        _lantern.Visible = true;
        _lantern.GlobalTransform = new Transform3D(Basis.Identity, Transform * Model.Lantern);
    }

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

    private static readonly ArrayMesh SkullFlag = BuildFlag(ArtStyle.Tarred.On(Surface.Cloth), true);
    private static readonly ArrayMesh WhiteFlag = BuildFlag(ArtStyle.PlasterWhite.On(Surface.Cloth), false);

    /// <summary>Extra flag on a short staff above the main mast (origin = mast top); it flies aft. The skull shows on both sides.</summary>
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
        return k.ToMesh(Materials.Creature);
    }
}
