using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Side of a building part. The default camera sees <see cref="Front"/> (+Z) and <see cref="Right"/> (+X);
/// buildings and camera rotate, so every side needs openings.</summary>
public enum Side { Front, Right, Back, Left }

/// <summary>Construction kit for all buildings: houses with stone base, plaster or timber walls and steep tiled roofs,
/// openings, chimneys and props in one scale and palette. Guide: <c>docs/art-direction/asset-production-guide.md</c>.
/// Coordinates: tiles, centred on the unrotated footprint, ground y = 0, front = +Z. Everything has to stay inside
/// <see cref="W"/> x <see cref="H"/>, waving flags included. No ground slabs: the terrain shader paints the yard.</summary>
public sealed partial class BuildingKit(int width, int height, int variant)
{
    /// <summary>Walls and posts start this far below ground, so nothing floats on slopes and beaches.</summary>
    public const float Sink = 0.14f;

    /// <summary>Main mesh.</summary>
    public MeshKit M { get; } = new();
    /// <summary>Accent mesh: white cloth, tinted with the owner's colour.</summary>
    public MeshKit A { get; } = new();
    public int W { get; } = width;
    public int H { get; } = height;
    /// <summary>Which of the model's variants to build (see <see cref="BuildingModels.Variants"/>).</summary>
    public int Variant { get; } = variant;

    /// <summary>Picks one of the values by variant.</summary>
    public T Pick<T>(params T[] values) => values[Variant % values.Length];

    /// <summary>Builds with a local origin and turn (radians, counter-clockwise from above).</summary>
    public void At(Vector3 origin, float yaw, Action build) => At(new Transform3D(new Basis(Vector3.Up, yaw), origin), build);

    private void At(Transform3D transform, Action build) => M.Placed(transform, () => A.Placed(transform, build));

    // ---------------------------------------------------------------- houses

    /// <summary>A built house volume; add openings with <see cref="On"/> and roof parts with the roof methods.</summary>
    public readonly record struct House(Vector3 At, float Sx, float Sz, float Wall, float Roof, bool RidgeX, Paint RoofPaint)
    {
        /// <summary>Height of the ridge.</summary>
        public float Ridge => At.Y + Wall + Roof;
        /// <summary>Roof height above a point; <paramref name="across"/> is the distance from the ridge line.</summary>
        public float RoofAt(float across) => Ridge - Mathf.Abs(across) / ((RidgeX ? Sz : Sx) / 2f) * Roof;
    }

    /// <summary>House with stone base, walls and a gable roof with eaves. <paramref name="wall"/> is the wall height,
    /// <paramref name="roof"/> the ridge height above it (steep: at least 0.45 x depth). <paramref name="gable"/> is
    /// the paint of the gable ends (boards or timber frame above plaster).</summary>
    public House AddHouse(Vector3 at, float sx, float sz, float wall, float roof, Paint walls, Paint roofPaint, bool ridgeX = true, Paint? gable = null, float eave = 0.09f, float stoneBase = 0.10f)
    {
        Walls(at, sx, sz, wall, walls, stoneBase);
        GableRoof(at + new Vector3(0, wall, 0), sx, sz, roof, roofPaint, gable ?? walls, ridgeX, eave);
        return new House(at, sx, sz, wall, roof, ridgeX, roofPaint);
    }

    /// <summary>House with a hipped roof (richer and official buildings).</summary>
    public House AddHipHouse(Vector3 at, float sx, float sz, float wall, float roof, Paint walls, Paint roofPaint, float eave = 0.09f, float stoneBase = 0.10f, float flat = 0f)
    {
        Walls(at, sx, sz, wall, walls, stoneBase);
        HipRoof(at + new Vector3(0, wall, 0), sx, sz, roof, roofPaint, eave, flat);
        return new House(at, sx, sz, wall, roof, sx >= sz, roofPaint);
    }

    /// <summary>Walls on a stone base that reaches below ground.</summary>
    public void Walls(Vector3 at, float sx, float sz, float wall, Paint walls, float stoneBase = 0.10f)
    {
        if (stoneBase > 0)
            M.Box(at + new Vector3(0, -Sink, 0), new Vector3(sx + 0.05f, stoneBase + Sink, sz + 0.05f), S.StoneDark, S.Stone);
        M.Box(at + new Vector3(0, stoneBase, 0), new Vector3(sx, wall - stoneBase, sz), walls);
    }

    /// <summary>Upper storey that juts out over the walls below, on visible beam ends.</summary>
    public void Jetty(Vector3 at, float sx, float sz, float height, Paint walls, float outward = 0.05f)
    {
        M.Box(at + new Vector3(0, -0.045f, 0), new Vector3(sx + outward, 0.05f, sz + outward), S.TimberFrame);
        M.Box(at, new Vector3(sx + outward * 2, height, sz + outward * 2), walls);
        M.Box(at + new Vector3(0, -0.005f, 0), new Vector3(sx + outward * 2.4f, 0.045f, sz + outward * 2.4f), S.TimberFrame);
    }

    /// <summary>Gable roof: two thick slopes, overhanging eaves and verges, ridge tiles, gable walls below.</summary>
    public void GableRoof(Vector3 at, float sx, float sz, float height, Paint roof, Paint gable, bool ridgeX = true, float eave = 0.09f, float verge = 0.07f)
    {
        if (!ridgeX)
        {
            At(at, Mathf.Pi / 2f, () => GableRoof(Vector3.Zero, sz, sx, height, roof, gable, true, eave, verge));
            return;
        }
        const float thick = 0.055f;
        var (hx, hz) = (sx / 2f, sz / 2f);
        var drop = height / hz * eave;
        var ridge = at + new Vector3(0, height, 0);
        var lift = new Vector3(0, thick, 0);
        var edge = roof.Surface == Surface.Thatch ? roof.Darkened(0.12f) : S.TimberFrame;
        foreach (var s in new[] { -1f, 1f })
        {
            M.Tri(at + new Vector3(s * hx, 0, -hz), at + new Vector3(s * hx, 0, hz), ridge + new Vector3(s * hx, 0, 0), gable, at);
            // Slope slab: ridge line to the eave line.
            Vector3 r0 = ridge + new Vector3(-hx - verge, 0, 0), r1 = ridge + new Vector3(hx + verge, 0, 0);
            Vector3 e0 = at + new Vector3(-hx - verge, -drop, s * (hz + eave)), e1 = at + new Vector3(hx + verge, -drop, s * (hz + eave));
            var mid = (r0 + r1 + e0 + e1) / 4f + lift * 0.5f;
            M.Quad(r0 + lift, r1 + lift, e1 + lift, e0 + lift, roof, mid);
            M.Quad(r0, r1, e1, e0, edge.Darkened(0.35f), mid);
            M.Quad(e0, e1, e1 + lift, e0 + lift, edge, mid);
            M.Quad(r0, e0, e0 + lift, r0 + lift, edge, mid);
            M.Quad(r1, e1, e1 + lift, r1 + lift, edge, mid);
        }
        var cap = roof.Surface == Surface.Thatch ? roof.Darkened(0.10f) : roof.Lightened(0.10f).On(Surface.Plain);
        M.Box(ridge + new Vector3(0, thick - 0.030f, 0), new Vector3(sx + verge * 2 + 0.01f, 0.050f, 0.075f), cap);
    }

    /// <summary>Hip roof with an eave board; <paramref name="flat"/> &gt; 0 leaves a flat top of that share.</summary>
    public void HipRoof(Vector3 at, float sx, float sz, float height, Paint roof, float eave = 0.09f, float flat = 0f)
    {
        var (hx, hz) = (sx / 2f + eave, sz / 2f + eave);
        var y = -0.02f;
        M.Box(at + new Vector3(0, y - 0.035f, 0), new Vector3(hx * 2 - 0.02f, 0.045f, hz * 2 - 0.02f), S.TimberFrame);
        Vector3 a = at + new Vector3(-hx, y, -hz), b = at + new Vector3(hx, y, -hz), c = at + new Vector3(hx, y, hz), d = at + new Vector3(-hx, y, hz);
        float rx = Mathf.Max(hx - hz, 0f) + flat * Mathf.Min(hx, hz), rz = Mathf.Max(hz - hx, 0f) + flat * Mathf.Min(hx, hz);
        Vector3 ra = at + new Vector3(-rx, height, -rz), rb = at + new Vector3(rx, height, -rz), rc = at + new Vector3(rx, height, rz), rd = at + new Vector3(-rx, height, rz);
        var core = at + new Vector3(0, height * 0.2f, 0);
        Slope(a, b, rb, ra); Slope(b, c, rc, rb); Slope(c, d, rd, rc); Slope(d, a, ra, rd);
        if (flat > 0) M.Quad(ra, rb, rc, rd, roof.Lightened(0.10f).On(Surface.Plain), core);
        else if (rx + rz > 0.02f) M.Box((ra + rc) / 2f + new Vector3(0, -0.025f, 0), new Vector3(rx * 2 + 0.07f, 0.05f, rz * 2 + 0.07f), roof.Lightened(0.10f).On(Surface.Plain));
        void Slope(Vector3 p, Vector3 q, Vector3 r, Vector3 s)
        {
            if (r.DistanceTo(s) < 0.01f) M.Tri(p, q, r, roof, core);
            else M.Quad(p, q, r, s, roof, core);
        }
    }

    /// <summary>Single slope against a wall behind it (-Z side high), for sheds and porches.</summary>
    public void LeanRoof(Vector3 at, float sx, float sz, float rise, Paint roof)
    {
        const float thick = 0.045f;
        var lift = new Vector3(0, thick, 0);
        Vector3 a = at + new Vector3(-sx / 2, rise, -sz / 2), b = at + new Vector3(sx / 2, rise, -sz / 2), c = at + new Vector3(sx / 2, 0, sz / 2), d = at + new Vector3(-sx / 2, 0, sz / 2);
        var mid = (a + b + c + d) / 4f + lift / 2f;
        M.Quad(a + lift, b + lift, c + lift, d + lift, roof, mid);
        M.Quad(a, b, c, d, S.TimberFrame.Darkened(0.3f), mid);
        M.Quad(d, c, c + lift, d + lift, S.TimberFrame, mid);
        M.Quad(a, d, d + lift, a + lift, S.TimberFrame, mid);
        M.Quad(b, c, c + lift, b + lift, S.TimberFrame, mid);
        M.Quad(a, b, b + lift, a + lift, S.TimberFrame, mid);
    }

    /// <summary>Pointed roof of a round or square tower (<paramref name="segments"/> 4 = square, turned to the walls).</summary>
    public void Spire(Vector3 at, float radius, float height, Paint roof, int segments = 8, bool knob = true)
    {
        void Build()
        {
            var r = segments == 4 ? radius * Mathf.Sqrt2 : radius;
            M.Cylinder(new Vector3(0, -0.03f, 0), r * 0.97f, 0.045f, S.TimberFrame, segments);
            M.Cylinder(new Vector3(0, 0.01f, 0), r, height, roof, segments, 0f);
        }
        At(at, segments == 4 ? Mathf.Pi / 4f : 0f, Build);
        if (!knob) return;
        M.Cylinder(at + new Vector3(0, height - 0.03f, 0), 0.014f, 0.12f, S.Iron, 4);
        M.Lump(at + new Vector3(0, height + 0.10f, 0), Vector3.One * 0.030f, S.Gold, 0, 0f);
    }

    // ---------------------------------------------------------------- walls: openings (local x along the wall, y up, +z outwards)

    /// <summary>Builds on one side of a house: x runs along the wall (0 = centre), y is the height above its ground,
    /// z = 0 is the wall surface.</summary>
    public void On(House h, Side side, Action build) => On(h.At, h.Sx, h.Sz, side, build);

    public void On(Vector3 at, float sx, float sz, Side side, Action build)
    {
        var yaw = (int)side * Mathf.Pi / 2f;
        var out_ = new Basis(Vector3.Up, yaw) * Vector3.Back;
        At(at + out_ * (side is Side.Front or Side.Back ? sz / 2f : sx / 2f), yaw, build);
    }

    /// <summary>Window with frame, sill and optional shutters; <paramref name="y"/> is its lower edge.</summary>
    public void Window(float x, float y, float w = 0.17f, float h = 0.21f, Paint? shutters = null, Paint? frame = null, bool flowers = false)
    {
        M.Box(new Vector3(x, y, 0.006f), new Vector3(w, h, 0.03f), frame ?? S.WindowFrame);
        M.Box(new Vector3(x, y - 0.028f, 0.020f), new Vector3(w + 0.05f, 0.030f, 0.055f), S.WoodLight);
        if (shutters is { } paint)
            foreach (var s in new[] { -1f, 1f })
                M.Box(new Vector3(x + s * (w / 2 + 0.040f), y - 0.005f, 0.010f), new Vector3(0.072f, h + 0.01f, 0.024f), paint);
        if (flowers) FlowerBox(x, y - 0.03f, w + 0.04f);
    }

    /// <summary>Evenly spread row of windows over a wall of length <paramref name="span"/>.</summary>
    public void Windows(int count, float span, float y, float w = 0.17f, float h = 0.21f, Paint? shutters = null, Paint? frame = null, bool flowers = false)
    {
        for (var i = 0; i < count; i++) Window(((i + 0.5f) / count - 0.5f) * span, y, w, h, shutters, frame, flowers);
    }

    /// <summary>Tall window with a pointed or round head (churches, halls).</summary>
    public void ArchWindow(float x, float y, float w = 0.14f, float h = 0.36f, Paint? frame = null)
    {
        M.Box(new Vector3(x, y - 0.02f, 0.004f), new Vector3(w + 0.06f, h + 0.02f, 0.022f), S.StoneLight);
        M.GableRoof(new Vector3(x, y + h, 0.004f), w + 0.06f, 0.022f, w * 0.65f, S.StoneLight, false, 0f, S.StoneLight);
        M.Box(new Vector3(x, y, 0.012f), new Vector3(w, h, 0.022f), frame ?? S.WindowFrameDark);
        M.GableRoof(new Vector3(x, y + h, 0.012f), w, 0.022f, w * 0.5f, S.WindowFrameDark.On(Surface.Plain).Darkened(0.45f), false, 0f, S.WindowFrameDark.On(Surface.Plain).Darkened(0.45f));
    }

    /// <summary>Door with timber frame, lintel and a stone step down to the ground (<paramref name="step"/> off for loft hatches and doors
    /// onto a terrace).</summary>
    public void Door(float x, float w = 0.20f, float h = 0.36f, Paint? paint = null, float y = 0.02f, bool step = true)
    {
        M.Box(new Vector3(x, y, 0.004f), new Vector3(w + 0.07f, h + 0.035f, 0.034f), S.TimberFrame);
        M.Box(new Vector3(x, y, 0.014f), new Vector3(w, h, 0.034f), paint ?? S.Door);
        M.Box(new Vector3(x + w * 0.30f, y + h * 0.45f, 0.035f), new Vector3(0.022f, 0.022f, 0.02f), S.Bronze);
        if (step) M.Box(new Vector3(x, -0.06f, 0.055f), new Vector3(w + 0.12f, 0.06f + y + 0.02f, 0.11f), S.StoneLight.On(Surface.Plain));
    }

    /// <summary>Double gate of barns and workshops, with diagonal braces.</summary>
    public void Gate(float x, float w = 0.42f, float h = 0.44f, Paint? paint = null, bool open = false)
    {
        M.Box(new Vector3(x, 0, 0.004f), new Vector3(w + 0.08f, h + 0.05f, 0.034f), S.TimberFrame);
        if (open)
        {
            M.Box(new Vector3(x, 0.01f, 0.012f), new Vector3(w, h, 0.032f), S.Char.On(Surface.Plain).Darkened(0.2f));
            return;
        }
        foreach (var s in new[] { -1f, 1f })
            M.Box(new Vector3(x + s * w / 4f, 0.01f, 0.014f), new Vector3(w / 2f - 0.012f, h, 0.034f), paint ?? S.Wood);
        M.Box(new Vector3(x, h * 0.22f, 0.036f), new Vector3(w * 0.94f, 0.035f, 0.02f), S.WoodDark);
        M.Box(new Vector3(x, h * 0.74f, 0.036f), new Vector3(w * 0.94f, 0.035f, 0.02f), S.WoodDark);
    }

    /// <summary>Horizontal beam across the wall (storey line).</summary>
    public void Beam(float span, float y, float thickness = 0.05f) =>
        M.Box(new Vector3(0, y, 0.004f), new Vector3(span + 0.03f, thickness, 0.030f), S.TimberFrame);

    /// <summary>Vertical posts at both ends of the wall.</summary>
    public void CornerPosts(float span, float y, float height, Paint? paint = null)
    {
        foreach (var s in new[] { -1f, 1f })
            M.Box(new Vector3(s * (span / 2f - 0.02f), y, 0.004f), new Vector3(0.060f, height, 0.030f), paint ?? S.TimberFrame);
    }

    public void FlowerBox(float x, float y, float w)
    {
        M.Box(new Vector3(x, y - 0.045f, 0.045f), new Vector3(w, 0.055f, 0.065f), S.WoodDark);
        M.Lump(new Vector3(x, y + 0.018f, 0.045f), new Vector3(w * 0.48f, 0.034f, 0.036f), S.Leaf, 0);
        for (var i = 0; i < 3; i++)
            M.Pyramid(new Vector3(x + (i - 1) * w * 0.30f, y + 0.032f, 0.055f), 0.034f, 0.034f, 0.026f, i == 1 ? S.Canvas.On(Surface.Plain) : S.Flower);
    }

    /// <summary>Striped awning in the owner's colour on two poles.</summary>
    public void Awning(float x, float y, float w, float depth = 0.26f, bool poles = false)
    {
        var drop = depth * 0.42f;
        Vector3 a = new(x - w / 2, y, 0.01f), b = new(x + w / 2, y, 0.01f), c = new(x + w / 2, y - drop, depth), d = new(x - w / 2, y - drop, depth);
        A.QuadFacing(a, b, c, d, S.Awning, Vector3.Up);
        A.QuadFacing(a, b, c, d, S.Awning.Darkened(0.35f), Vector3.Down);
        var hem = new Vector3(0, -0.05f, 0);
        A.QuadFacing(d, c, c + hem, d + hem, S.Awning, Vector3.Back);
        A.QuadFacing(d, c, c + hem, d + hem, S.Awning.Darkened(0.2f), Vector3.Forward);
        if (!poles) return;
        foreach (var s in new[] { -1f, 1f })
            M.Box(new Vector3(x + s * (w / 2 - 0.02f), -Sink, depth - 0.02f), new Vector3(0.026f, y - drop + Sink, 0.026f), S.Wood);
    }

    /// <summary>Hanging trade sign on an iron arm: wooden shield with a coloured emblem.</summary>
    public void Sign(float x, float y, Paint emblem)
    {
        M.Box(new Vector3(x, y, 0.10f), new Vector3(0.020f, 0.020f, 0.22f), S.Iron);
        M.Box(new Vector3(x, y - 0.17f, 0.13f), new Vector3(0.030f, 0.16f, 0.15f), S.WoodLight);
        M.Box(new Vector3(x, y - 0.135f, 0.13f), new Vector3(0.042f, 0.09f, 0.085f), emblem);
    }

    public void Lantern(float x, float y)
    {
        M.Box(new Vector3(x, y + 0.075f, 0.035f), new Vector3(0.055f, 0.018f, 0.075f), S.Iron);
        M.Box(new Vector3(x, y, 0.045f), new Vector3(0.042f, 0.075f, 0.042f), S.Lantern);
    }

    // ---------------------------------------------------------------- roof parts

    /// <summary>Chimney on a gable roof. <paramref name="along"/> runs along the ridge, <paramref name="across"/> away
    /// from it (sign = side). Smoke rises from it when <paramref name="smoke"/> is set,
    /// <paramref name="kind"/> says what burns below.</summary>
    public void Chimney(House h, float along, float across, float above = 0.16f, Paint? paint = null, bool smoke = true, float size = 0.13f, SmokeKind kind = SmokeKind.Hearth)
    {
        var x = h.At.X + (h.RidgeX ? along : across);
        var z = h.At.Z + (h.RidgeX ? across : along);
        Chimney(new Vector3(x, h.RoofAt(Mathf.Abs(across) + size) - 0.04f, z), h.Ridge + above, paint, smoke, size, kind);
    }

    /// <summary>Free-standing chimney or stack from <paramref name="from"/> up to <paramref name="top"/>.</summary>
    public void Chimney(Vector3 from, float top, Paint? paint = null, bool smoke = true, float size = 0.13f, SmokeKind kind = SmokeKind.Hearth)
    {
        var body = paint ?? S.Stone;
        M.TaperedBox(from, new Vector2(size * 1.08f, size * 1.08f), new Vector2(size * 0.92f, size * 0.92f), top - from.Y, body);
        M.Box(new Vector3(from.X, top - 0.005f, from.Z), new Vector3(size * 1.28f, 0.035f, size * 1.28f), body.Lightened(0.10f));
        M.Box(new Vector3(from.X, top + 0.030f, from.Z), new Vector3(size * 0.58f, 0.045f, size * 0.58f), S.RoofBrown.On(Surface.Plain));
        if (smoke) M.AddSmoke(new Vector3(from.X, top + 0.08f, from.Z), kind);
    }

    /// <summary>Dormer with its own small gable on the slope of a ridge-along-X or -Z roof.
    /// <paramref name="side"/> has to be a slope side of the roof.</summary>
    public void Dormer(House h, Side side, float along, float width = 0.26f, float up = 0.30f, Paint? wall = null)
    {
        var depth = (h.RidgeX ? h.Sz : h.Sx) / 2f;
        var from = depth * (1f - up); // distance of the dormer's front from the ridge line
        var y = h.RoofAt(from) - h.At.Y;
        On(h, side, () => At(new Vector3(along, y, -(depth - from)), 0, () =>
        {
            var deep = from * 0.95f;
            var high = 0.20f;
            M.Box(new Vector3(0, -0.02f, -deep / 2f), new Vector3(width, high + 0.02f, deep), wall ?? S.Plaster);
            GableRoof(new Vector3(0, high, -deep / 2f), width, deep, width * 0.52f, h.RoofPaint, wall ?? S.Plaster, false, 0.05f, 0.04f);
            Window(0, 0.045f, width * 0.55f, high * 0.72f);
        }));
    }
}
