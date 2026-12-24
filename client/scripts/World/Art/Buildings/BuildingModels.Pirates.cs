using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Pirate nest: crooked shacks from driftwood and tarred planks, roofs of upturned hulls, loose boards and patched
/// canvas, a dark skull flag with a pennant in the crew's colour. Shapes lean (<see cref="BuildingKit.Lean"/>), roofs sag,
/// boards end at different lengths. That silhouette tells them from every player building.</summary>
public static partial class BuildingModels
{
    private static readonly Paint TarBoard = S.Tarred.Lightened(0.10f);

    private static void RegisterPirates()
    {
        Add("pirate:pirate_trading_post", PirateCamp);
        Add("pirate:pirate_hideout", PirateHideout);
        Add("pirate:pirate_fortress", PirateFortress);
        Add("pirate:pirate_hut", PirateHut, 3);
        Add("pirate:pirate_fisher", PirateFisher);
        Add("pirate:pirate_woodcutter", PirateWoodcutter);
        Add("pirate:pirate_distillery", PirateDistillery);
        Add("pirate:pirate_forge", PirateForge);
        Add("pirate:pirate_tower", b => PirateTower(b, false));
        Add("pirate:pirate_tower_fortified", b => PirateTower(b, true));
    }

    // ---------------------------------------------------------------- shared parts

    /// <summary>Board walls on a tarred sill, with odd corner posts and boards nailed across. Openings follow with
    /// <see cref="BuildingKit.On(Vector3, float, float, Side, Action)"/>.</summary>
    private static void BoardWalls(BuildingKit b, Vector3 at, float sx, float sz, float wall, Paint? paint = null)
    {
        b.M.Box(at + new Vector3(0, -BuildingKit.Sink, 0), new Vector3(sx + 0.06f, 0.08f + BuildingKit.Sink, sz + 0.06f), TarBoard);
        b.M.Box(at + new Vector3(0, 0.07f, 0), new Vector3(sx, wall - 0.07f, sz), paint ?? S.Driftwood.Lightened(0.06f));
        for (var i = 0; i < 4; i++)
        {
            var side = (Side)i;
            var span = side is Side.Front or Side.Back ? sx : sz;
            b.On(at, sx, sz, side, () =>
            {
                b.CornerPosts(span, 0.05f, wall - 0.05f, TarBoard);
                // Repairs: boards of other wood, slightly askew.
                for (var k = 0; k < 2; k++)
                {
                    var r = TerrainHeights.Hash01(k + i * 3, (int)(sx * 50), 29);
                    var y = 0.12f + (wall - 0.24f) * (k == 0 ? 0.12f : 0.86f);
                    b.Strut(new Vector3((r - 0.5f) * span * 0.5f - 0.16f, y, 0.010f), new Vector3((r - 0.5f) * span * 0.5f + 0.16f, y + 0.05f * (r - 0.4f), 0.010f), 0.050f, k == 0 ? S.WoodLight.Darkened(0.12f) : TarBoard);
                }
            });
        }
    }

    /// <summary>Swaybacked gable roof of single boards with ragged eaves, ridge along X. <paramref name="at"/> is the middle
    /// of the wall tops.</summary>
    private static void BoardRoof(BuildingKit b, Vector3 at, float sx, float sz, float height, float sag = 0.07f, int seed = 0, Paint? gable = null, float eave = 0.11f, float verge = 0.09f)
    {
        var span = sx + verge * 2f;
        var n = Mathf.RoundToInt(span / 0.135f);
        var slope = height / (sz / 2f);
        float Ridge(float x) => at.Y + height - sag * (1f - Mathf.Pow(x / (span / 2f), 2f));
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.TriFacing(at + new Vector3(-sx / 2f, 0, sz / 2f), at + new Vector3(-sx / 2f, 0, -sz / 2f), new Vector3(at.X - sx / 2f, Ridge(-sx / 2f), at.Z), gable ?? S.Driftwood, Vector3.Left);
            b.M.TriFacing(at + new Vector3(sx / 2f, 0, sz / 2f), at + new Vector3(sx / 2f, 0, -sz / 2f), new Vector3(at.X + sx / 2f, Ridge(sx / 2f), at.Z), gable ?? S.Driftwood, Vector3.Right);
            for (var i = 0; i < n; i++)
            {
                float R(int k) => TerrainHeights.Hash01(i + seed * 19, k + (s > 0 ? 50 : 0), 37);
                float w = span / n, x = at.X - span / 2f + (i + 0.5f) * w, hw = w * 0.48f;
                float ridge = Ridge(x - at.X), lift = 0.035f + 0.022f * R(1), run = sz / 2f + eave * (0.55f + 0.65f * R(2));
                float fall = (ridge - at.Y) / (sz / 2f) * run;
                var skew = (R(3) - 0.5f) * 0.05f;
                var paint = R(4) switch { < 0.30f => TarBoard.Lightened(0.04f), < 0.62f => S.Driftwood.Lightened(0.05f), < 0.86f => S.Driftwood.Lightened(0.18f), _ => S.WoodLight.Darkened(0.12f) };
                Vector3 a = new(x - hw, ridge, at.Z), c = new(x + hw, ridge, at.Z), d = new(x + hw + skew, ridge - fall, at.Z + s * run), e = new(x - hw + skew, ridge - fall, at.Z + s * run);
                var up = Vector3.Up * lift;
                var mid = (a + c + d + e) / 4f + up / 2f;
                b.M.Quad(a + up, c + up, d + up, e + up, paint, mid);
                b.M.Quad(a, c, d, e, S.Tarred, mid);
                b.M.Quad(e, d, d + up, e + up, paint.Lightened(0.12f), mid);
                b.M.Quad(a, e, e + up, a + up, paint.Darkened(0.1f), mid);
                b.M.Quad(c, d, d + up, c + up, paint.Darkened(0.1f), mid);
            }
        }
        // Ridge pole in two pieces and crossed gable poles that stick out above it.
        var l = new Vector3(at.X - span / 2f - 0.03f, Ridge(-span / 2f) + 0.055f, at.Z);
        var m = new Vector3(at.X, Ridge(0) + 0.055f, at.Z);
        var r2 = new Vector3(at.X + span / 2f + 0.03f, Ridge(span / 2f) + 0.055f, at.Z);
        b.Strut(l, m, 0.055f, TarBoard);
        b.Strut(m, r2, 0.055f, TarBoard);
        foreach (var x in new[] { -span / 2f + 0.03f, span / 2f - 0.03f })
            foreach (var s in new[] { -1f, 1f })
                b.Strut(new Vector3(at.X + x, Ridge(x) + 0.05f - slope * sz * 0.42f, at.Z + s * sz * 0.42f), new Vector3(at.X + x, Ridge(x) + 0.05f + slope * 0.13f, at.Z - s * 0.13f), 0.042f, S.Driftwood.Lightened(0.08f));
    }

    /// <summary>Canvas patch sewn over a <see cref="BoardRoof"/>. <paramref name="s"/> = slope (+1 front), <paramref name="down"/>
    /// 0 = ridge, 1 = wall top. <paramref name="crew"/> uses the crew's colour.</summary>
    private static void RoofPatch(BuildingKit b, Vector3 at, float sz, float height, float s, float x, float down, float w, float l, bool crew = false, float sag = 0.05f)
    {
        var dir = new Vector3(0, -height, s * sz / 2f);
        var normal = new Vector3(0, sz / 2f, s * height).Normalized();
        var c = at + new Vector3(x, height - sag, 0) + dir * down + normal * 0.075f;
        var (v, u) = (dir.Normalized() * l / 2f, new Vector3(w / 2f, 0.012f, 0));
        var mesh = crew ? b.A : b.M;
        var cloth = crew ? S.Cloth : S.PatchCanvas;
        mesh.QuadFacing(c - u - v, c + u - v * 0.9f, c + u * 0.94f + v, c - u * 1.05f + v * 0.95f, cloth, normal);
        foreach (var p in new[] { -u - v, u - v * 0.9f, u * 0.94f + v, -u * 1.05f + v * 0.95f })
            b.M.Box(c + p * 0.86f - new Vector3(0, 0.012f, 0), Vector3.One * 0.030f, S.Tarred.On(Surface.Plain));
    }

    /// <summary>Upturned boat or ship's hull as a roof: planked strakes, keel on top, bow at local +X, flat stern at -X.
    /// <paramref name="at"/> is the middle of its rail. Without <paramref name="band"/> one strake has the crew's colour.</summary>
    private static void HullRoof(BuildingKit b, Vector3 at, float yaw, float length, float beam, float height, Paint? band = null, bool gap = true) => b.At(at, yaw, () =>
    {
        const int stations = 9, rings = 5;
        Vector3 P(int i, float a, float s, float grow = 0f)
        {
            var t = i / (stations - 1f);
            var wide = t > 0.45f ? 1f - Mathf.Pow((t - 0.45f) / 0.55f, 2.3f) : 0.84f + 0.16f * Mathf.Sin(t / 0.45f * Mathf.Pi / 2f);
            var deep = height * (1f - 0.22f * Mathf.Pow(Mathf.Max(0, (t - 0.5f) / 0.5f), 2f));
            var ang = a * Mathf.Pi / 2f;
            return new Vector3((t - 0.5f) * length - (t > 0.7f ? a * 0.30f * (t - 0.7f) / 0.3f * height : 0), deep * Mathf.Pow(Mathf.Sin(ang), 0.92f) + grow - 0.03f * t, s * (beam / 2f * Mathf.Max(wide, 0.02f) * Mathf.Pow(Mathf.Max(Mathf.Cos(ang), 0f), 0.72f) + grow));
        }
        foreach (var s in new[] { -1f, 1f })
        for (var r = 0; r < rings; r++)
        for (var i = 0; i < stations - 1; i++)
        {
            float a0 = r / (float)rings, a1 = (r + 1) / (float)rings;
            var hole = gap && s > 0 && r == 2 && (i == 2 || i == 3);
            // Whole strakes in one tone, single planks replaced.
            var worn = TerrainHeights.Hash01(r * 5 + (s > 0 ? 40 : 0), (i + r) / 3, 61);
            var paint = r == 1 ? (band ?? S.Cloth.On(Surface.Wood)).Darkened(0.06f * worn) : (r % 2 == 0 ? TarBoard.Lightened(0.06f) : S.Driftwood.Lightened(0.08f)).Lightened(worn > 0.8f ? 0.14f : 0.05f * worn);
            var step = 0.012f * (rings - 1 - r); // clinker: every strake laps over the one above it
            var outward = new Vector3(0, 0.4f, s);
            if (hole) b.M.QuadFacing(P(i, a0, s) + Vector3.Down * 0.03f, P(i + 1, a0, s) + Vector3.Down * 0.03f, P(i + 1, a1, s) + Vector3.Down * 0.03f, P(i, a1, s) + Vector3.Down * 0.03f, S.Char.Lightened(0.06f).On(Surface.Plain), outward);
            else (r == 1 && band is null ? b.A : b.M).QuadFacing(P(i, a0, s, step), P(i + 1, a0, s, step), P(i + 1, a1, s, step), P(i, a1, s, step), paint, outward);
            if (r > 0) b.M.QuadFacing(P(i, a0, s, step), P(i + 1, a0, s, step), P(i + 1, a0, s, step + 0.012f), P(i, a0, s, step + 0.012f), S.Tarred, Vector3.Up + new Vector3(0, 0, s));
            if (r > 0) b.M.QuadFacing(P(i, a0, s, step), P(i + 1, a0, s, step), P(i + 1, a0, s, step + 0.012f), P(i, a0, s, step + 0.012f), S.Tarred, Vector3.Down + new Vector3(0, 0, -s));
            if (r == 0) b.M.QuadFacing(P(i, 0, s, step), P(i + 1, 0, s, step), P(i + 1, 0, s * 0.05f), P(i, 0, s * 0.05f), S.Tarred, Vector3.Down);
        }
        if (gap) foreach (var i in new[] { 2, 3, 4 }) b.Strut(P(i, 0.38f, 1f) + Vector3.Up * 0.01f, P(i, 0.62f, 1f) + Vector3.Up * 0.02f, 0.040f, S.Driftwood.Lightened(0.15f));
        // Stern board, rail and keel.
        for (var r = 0; r < rings; r++)
        {
            float a0 = r / (float)rings, a1 = (r + 1) / (float)rings;
            (r == 1 && band is null ? b.A : b.M).QuadFacing(P(0, a0, -1, 0.03f), P(0, a0, 1, 0.03f), P(0, a1, 1, 0.03f), P(0, a1, -1, 0.03f), r == 1 ? band ?? S.Cloth.On(Surface.Wood) : S.Driftwood.Lightened(0.05f * (r % 2)), Vector3.Left);
        }
        for (var i = 0; i < stations - 1; i++)
        {
            b.Strut(P(i, 1f, 1, 0.02f) * new Vector3(1, 1, 0), P(i + 1, 1f, 1, 0.02f) * new Vector3(1, 1, 0), 0.060f, S.Driftwood.Lightened(0.12f));
            foreach (var s in new[] { -1f, 1f }) b.Strut(P(i, 0f, s, 0.045f), P(i + 1, 0f, s, 0.045f), 0.050f, S.Driftwood.Lightened(0.10f));
        }
        b.Strut(P(stations - 1, 1f, 1, 0.02f) * new Vector3(1, 1, 0), P(stations - 1, 0f, 1, 0.03f) * new Vector3(1, 1, 0), 0.065f, S.Driftwood.Lightened(0.12f));
    });

    /// <summary>Tent of sewn canvas pieces over a ridge pole along local X, open at +X. One or two pieces have the crew's
    /// colour.</summary>
    private static void PatchTent(BuildingKit b, Vector3 at, float yaw, float length, float width, float height, int seed) => b.At(at, yaw, () =>
    {
        const int nu = 4, nv = 3;
        Vector3 P(int i, int j, float s, float inset = 0f)
        {
            float u = i / (float)nu, v = j / (float)nv;
            var x = (u - 0.5f) * length;
            var y = height * (1f - v) - 0.13f * height * Mathf.Sin(v * Mathf.Pi) - 0.09f * height * Mathf.Sin(u * Mathf.Pi) * (1f - v) - 0.02f * v;
            return new Vector3(x, y - inset, s * (width / 2f * v + 0.015f - inset * v));
        }
        Paint Piece(int i, int j, float s) => TerrainHeights.Hash01(i + seed * 5, j + (s > 0 ? 9 : 0), 43) switch
        {
            < 0.25f => S.PatchCanvas.Lightened(0.22f), < 0.55f => S.PatchCanvas.Lightened(0.08f), < 0.80f => S.PatchCanvas, _ => S.PatchCanvas.Darkened(0.16f),
        };
        foreach (var s in new[] { -1f, 1f })
        {
            for (var i = 0; i < nu; i++)
            for (var j = 0; j < nv; j++)
            {
                var crew = (i, j) == (1 + (s < 0 ? 1 : 0), 1);
                (crew ? b.A : b.M).QuadFacing(P(i, j, s), P(i + 1, j, s), P(i + 1, j + 1, s), P(i, j + 1, s), crew ? S.Cloth : Piece(i, j, s), new Vector3(0, 0.6f, s));
                b.M.QuadFacing(P(i, j, s, 0.02f), P(i + 1, j, s, 0.02f), P(i + 1, j + 1, s, 0.02f), P(i, j + 1, s, 0.02f), S.PatchCanvas.Darkened(0.45f), new Vector3(0, -0.6f, -s));
            }
            // Door flap tied to the side, pegs and guy ropes.
            b.M.TriFacing(P(nu, 0, s), P(nu, nv, s), P(nu, nv, s) * new Vector3(1, 1, 0.35f) + new Vector3(0.05f, 0, 0), S.PatchCanvas.Lightened(0.10f), Vector3.Right);
            foreach (var i in new[] { 1, 3 })
            {
                var hem = P(i, nv, s);
                b.M.Box(hem + new Vector3(0, -0.03f, s * 0.03f), new Vector3(0.030f, 0.085f, 0.030f), S.WoodLight);
            }
        }
        for (var j = 0; j < nv; j++)
        {
            b.M.QuadFacing(P(0, j, -1), P(0, j, 1), P(0, j + 1, 1), P(0, j + 1, -1), S.PatchCanvas.Darkened(0.05f * j), Vector3.Left);
            var o = new Vector3(-length * 0.30f, 0, 0);
            b.M.QuadFacing(P(nu, j, -1, 0.03f) + o, P(nu, j, 1, 0.03f) + o, P(nu, j + 1, 1, 0.03f) + o, P(nu, j + 1, -1, 0.03f) + o, S.Tarred.On(Surface.Plain), Vector3.Right);
        }
        b.Strut(new Vector3(-length / 2f - 0.05f, height + 0.005f, 0), new Vector3(length / 2f + 0.05f, height + 0.005f, 0), 0.036f, S.Driftwood.Lightened(0.1f));
        foreach (var x in new[] { -length / 2f, length / 2f })
            foreach (var s in new[] { -1f, 1f }) b.Strut(new Vector3(x, -0.05f, s * width * 0.30f), new Vector3(x, height + 0.10f, -s * 0.055f), 0.034f, S.Driftwood);
    });

    /// <summary>Landing stage of wreck planks: uneven ends, a missing board, leaning piles with rope.</summary>
    private static void WreckPier(BuildingKit b, float x0, float x1, float z0, float z1, float top)
    {
        foreach (var z in new[] { z0 + 0.14f, z1 - 0.24f }) b.M.Box(new Vector3((x0 + x1) / 2f, top - 0.12f, z), new Vector3(x1 - x0 - 0.08f, 0.07f, 0.08f), S.Tarred);
        var n = Mathf.RoundToInt((x1 - x0) / 0.15f);
        for (var i = 0; i < n; i++)
        {
            float r = TerrainHeights.Hash01(i, 3, 47), q = TerrainHeights.Hash01(i, 8, 47);
            if (i == n / 3 || i == n - 3) continue;
            var end = z1 - 0.20f * r;
            var paint = q switch { < 0.3f => TarBoard, < 0.8f => S.Driftwood.Lightened(0.12f * r), _ => S.WoodLight.Darkened(0.14f) };
            b.At(new Vector3(x0 + (i + 0.5f) * (x1 - x0) / n, top - 0.045f - 0.012f * q, (z0 + end) / 2f), (q - 0.5f) * 0.05f, () => b.M.Box(Vector3.Zero, new Vector3((x1 - x0) / n * 0.86f, 0.045f, end - z0), paint));
        }
        var k = 0;
        foreach (var (x, z, h) in new[] { (x0 + 0.09f, z1 - 0.12f, 0.34f), (x0 + 0.09f, z0 + 0.12f, 0.16f), (-0.10f, z1 - 0.12f, 0.20f), (x1 - 0.09f, z1 - 0.12f, 0.26f), (x1 - 0.09f, z0 + 0.12f, 0.18f) })
        {
            var lean = 0.08f * (TerrainHeights.Hash01(k, 1, 53) - 0.5f);
            b.Lean(new Vector3(x, top, z), 0, lean, lean, () =>
            {
                b.M.Cylinder(new Vector3(0, -S.HarbourDepth, 0), 0.050f, S.HarbourDepth + h, TarBoard, 6, 0.045f, S.Driftwood);
                b.M.Cylinder(new Vector3(0, h * 0.35f, 0), 0.058f, 0.050f, S.PatchCanvas.On(Surface.Plain), 6);
            });
            k++;
        }
        b.Skull(new Vector3(x0 + 0.09f, top + 0.33f, z1 - 0.12f), 1.15f, 0.6f);
    }

    /// <summary>Raised camp level with the island (DD-095): cribwork of logs filled with sand over the whole footprint, its
    /// front row standing in the water. The logs start below the water line, tarred posts hold the front.</summary>
    private static void CribQuay(BuildingKit b, float top, Paint? fill = null)
    {
        b.M.Box(new Vector3(0, -S.HarbourDepth, 0), new Vector3(2.86f, S.HarbourDepth + top - 0.015f, 2.86f), S.Tarred, fill ?? S.DirtPatch.Darkened(0.12f));
        var low = -S.HarbourWater - 0.12f;
        for (var y = low; y < top - 0.02f; y += 0.11f)
            b.M.LogX(new Vector3(0, y, 1.41f), 0.055f, 2.88f, S.Driftwood.Darkened(0.06f * (Mathf.RoundToInt(y * 9f) & 1)), 6);
        for (var y = low; y < top - 0.02f; y += 0.11f)
            foreach (var x in new[] { -1.41f, 1.41f }) b.At(new Vector3(x, y, 0), Mathf.Pi / 2f, () => b.M.LogX(Vector3.Zero, 0.052f, 2.84f, S.Driftwood, 6));
        foreach (var x in new[] { -1.40f, -0.70f, 0f, 0.70f, 1.40f }) b.M.Cylinder(new Vector3(x, -S.HarbourDepth, 1.43f), 0.04f, S.HarbourDepth + 0.03f + top, TarBoard, 6, 0.036f, S.Driftwood);
        foreach (var z in new[] { 0.72f, 0f, -0.72f }) foreach (var x in new[] { -1.43f, 1.43f })
            b.M.Cylinder(new Vector3(x, -S.HarbourDepth, z), 0.04f, S.HarbourDepth + top - 0.02f, TarBoard, 6, 0.036f, S.Driftwood);
    }

    private static void ShackDoor(BuildingKit b, float x, float w = 0.21f, float h = 0.34f)
    {
        b.M.Box(new Vector3(x, 0.02f, 0.004f), new Vector3(w + 0.08f, h + 0.03f, 0.034f), TarBoard);
        b.M.Box(new Vector3(x, 0.02f, 0.014f), new Vector3(w, h, 0.034f), S.Door.Darkened(0.05f));
        b.Strut(new Vector3(x - w * 0.42f, 0.08f, 0.036f), new Vector3(x + w * 0.42f, h - 0.04f, 0.036f), 0.034f, S.Driftwood.Lightened(0.1f));
        b.M.Box(new Vector3(x, -0.08f, 0.07f), new Vector3(w + 0.10f, 0.105f, 0.12f), S.Driftwood);
    }

    private static void ShackWindow(BuildingKit b, float x, float y, float size = 0.15f)
    {
        b.M.Box(new Vector3(x, y, 0.006f), new Vector3(size, size, 0.03f), S.WindowFrameDark);
        b.M.Box(new Vector3(x + size * 0.72f, y - 0.02f, 0.012f), new Vector3(size * 0.40f, size * 1.12f, 0.026f), TarBoard);
        b.Strut(new Vector3(x - size * 0.7f, y - 0.018f, 0.018f), new Vector3(x + size * 0.7f, y - 0.004f, 0.018f), 0.034f, S.Driftwood.Lightened(0.12f));
    }

    /// <summary>Two crossed bones, about 0.2 long, in the local XY plane.</summary>
    private static void CrossedBones(BuildingKit b, float x, float y, float z, float size = 1f)
    {
        foreach (var s in new[] { -1f, 1f })
        {
            Vector3 p = new(x - 0.10f * size, y - s * 0.055f * size, z), q = new(x + 0.10f * size, y + s * 0.055f * size, z);
            b.Strut(p, q, 0.017f * size, S.Bone.Darkened(0.06f));
            foreach (var e in new[] { p, q }) b.M.Lump(e, Vector3.One * 0.016f * size, S.Bone, 0, 0f);
        }
    }

    private static void RumStack(BuildingKit b, float x, float z, float yaw, float size = 1f, float y = 0f) => b.At(new Vector3(x, y, z), yaw, () =>
    {
        foreach (var d in new[] { -0.10f, 0.10f }) b.Cask(new Vector3(0, 0.10f, d) * size, size);
        b.Cask(new Vector3(0.02f, 0.27f, 0) * size, size);
        foreach (var d in new[] { -0.21f, 0.21f }) b.M.Box(new Vector3(0, -0.01f, d) * size, new Vector3(0.22f, 0.05f, 0.04f) * size, S.Tarred);
    });

    private static void StovePipe(BuildingKit b, Vector3 from, float height)
    {
        var knee = from + new Vector3(0.02f, height * 0.6f, 0);
        var end = knee + new Vector3(0.07f, height * 0.4f, 0.01f);
        b.Strut(from, knee, 0.070f, S.Iron);
        b.Strut(knee, end, 0.070f, S.Iron.Lightened(0.06f));
        b.M.Pyramid(end + new Vector3(0, 0.03f, 0), 0.13f, 0.13f, 0.06f, S.RoofBrown.On(Surface.Plain));
        b.M.AddSmoke(end + new Vector3(0, 0.08f, 0), SmokeKind.WoodFire);
    }

    // ---------------------------------------------------------------- nest: camp, hideout, fortress

    /// <summary>First stage: patched tents and an upturned boat around a fire, treasure, the crew's flag.</summary>
    private static void PirateCamp(BuildingKit b)
    {
        const float y = 0.10f;
        CribQuay(b, y);
        PatchTent(b, new Vector3(-0.72f, y, -0.72f), -Mathf.Pi / 2f + 0.10f, 1.10f, 1.12f, 0.92f, 1);
        PatchTent(b, new Vector3(0.28f, y, -1.02f), -Mathf.Pi / 2f - 0.12f, 0.68f, 0.72f, 0.60f, 4);
        // Upturned boat on trestles: stores in the dry.
        foreach (var x in new[] { 0.72f, 1.16f }) foreach (var z in new[] { -0.92f, -0.44f }) b.M.Box(new Vector3(x, y - 0.05f, z), new Vector3(0.05f, 0.30f, 0.05f), S.Driftwood);
        b.Crate(0.95f, -0.58f, 0.21f, 0.3f, y);
        b.Barrel(0.82f, -0.80f, 1f, y);
        b.Barrel(1.08f, -0.84f, 1f, y);
        HullRoof(b, new Vector3(0.95f, y + 0.27f, -0.70f), Mathf.Pi / 2f + 0.08f, 1.16f, 0.66f, 0.32f, S.ShutterRed);
        b.Campfire(0.30f, -0.20f, 1.15f, true, y);
        b.At(new Vector3(0, y, 0), 0, () => { b.M.LogX(new Vector3(0.30f, 0.05f, 0.14f), 0.055f, 0.42f, S.Driftwood); b.Chest(-0.28f, 0.10f, 0.35f, 1.1f); });
        RumStack(b, -1.16f, 0.12f, 0.5f, 0.95f, y);
        b.Skull(new Vector3(0.02f, y, -0.45f), 1f, 0.5f);
        WreckPier(b, -1.44f, 1.44f, 0.48f, 1.45f, y);
        b.Crate(0.42f, 0.80f, 0.22f, 0.3f, y);
        b.Crate(0.64f, 0.88f, 0.18f, -0.4f, y);
        b.Sack(0.20f, 0.92f, 1.1f, S.PatchCanvas, y);
        b.RopeCoil(-0.55f, 0.86f, 1.1f, y);
        b.At(new Vector3(0, y, 0), 0, () => b.Anchor(1.08f, 1.08f, 0.5f, 1.1f));
        b.SkullFlag(new Vector3(-0.12f, y, -1.30f), 1.72f, 0.56f);
    }

    /// <summary>Second stage: a longhouse under the hull of a whole ship, a lookout mast and stakes around the back.</summary>
    private static void PirateHideout(BuildingKit b)
    {
        const float y = 0.10f;
        CribQuay(b, y);
        b.Stakes(new Vector3(-1.36f, y, -1.38f), new Vector3(1.36f, y, -1.38f), 0.62f);
        b.Stakes(new Vector3(-1.36f, y, -1.26f), new Vector3(-1.36f, y, 0.30f), 0.62f);
        b.Stakes(new Vector3(1.36f, y, -1.26f), new Vector3(1.36f, y, -0.10f), 0.55f);
        var at = new Vector3(-0.30f, y, -0.72f);
        const float sx = 1.62f, sz = 0.92f, wall = 0.76f;
        b.Lean(at, 0, 0.05f, 0.02f, () =>
        {
            BoardWalls(b, Vector3.Zero, sx, sz, wall);
            b.On(Vector3.Zero, sx, sz, Side.Front, () =>
            {
                ShackDoor(b, 0.10f, 0.28f, 0.42f);
                ShackWindow(b, -0.44f, 0.30f, 0.18f);
                ShackWindow(b, 0.54f, 0.30f, 0.18f);
                b.Banner(-0.16f, 0.58f, 0.14f, 0.26f);
            });
            b.On(Vector3.Zero, sx, sz, Side.Right, () => ShackWindow(b, 0, 0.28f, 0.18f));
            b.On(Vector3.Zero, sx, sz, Side.Left, () => ShackWindow(b, 0, 0.28f, 0.18f));
            b.On(Vector3.Zero, sx, sz, Side.Back, () => { ShackWindow(b, -0.35f, 0.28f); ShackWindow(b, 0.35f, 0.28f); });
            HullRoof(b, new Vector3(0.05f, wall - 0.01f, 0), 0.02f, 2.10f, 1.08f, 0.76f);
            // Stern windows of the old ship in the gable.
            b.At(new Vector3(-1.04f, wall, 0), -Mathf.Pi / 2f, () => { b.Window(0, 0.16f, 0.18f, 0.20f, null, S.WindowFrameDark); });
            StovePipe(b, new Vector3(-0.52f, wall + 0.55f, -0.18f), 0.46f);
        });
        b.On(at, sx, sz, Side.Front, () => { b.Skull(new Vector3(0.14f, 0.55f, 0.09f), 1.5f); CrossedBones(b, 0.14f, 0.50f, 0.07f, 1.7f); });
        // Lookout: a mast with ratlines and a crow's nest from half a barrel.
        var mast = new Vector3(1.00f, y, -0.86f);
        b.M.Cylinder(mast + Vector3.Down * 0.1f, 0.070f, 1.75f, S.Driftwood.Lightened(0.08f), 7, 0.050f);
        b.M.Cylinder(mast + new Vector3(0, 1.36f, 0), 0.17f, 0.05f, TarBoard, 9, 0.24f);
        b.M.Cylinder(mast + new Vector3(0, 1.40f, 0), 0.23f, 0.20f, S.Wood.Lerp(S.Driftwood.Color, 0.5f), 9, 0.26f, S.Tarred);
        b.M.Cylinder(mast + new Vector3(0, 1.52f, 0), 0.262f, 0.03f, S.Iron, 9);
        foreach (var (x, z) in new[] { (0.32f, 0.28f), (-0.26f, 0.34f), (0.30f, -0.34f) }) b.Strut(mast + new Vector3(x, 0, z), mast + new Vector3(0, 1.34f, 0), 0.034f, TarBoard);
        for (var i = 0; i < 6; i++)
        {
            var t = 0.10f + i * 0.14f;
            b.Strut(mast + new Vector3(0.32f * (1 - t), 1.34f * t, 0.28f * (1 - t)), mast + new Vector3(-0.26f * (1 - t), 1.34f * t, 0.34f * (1 - t)), 0.022f, S.PatchCanvas.On(Surface.Plain));
        }
        b.SkullFlag(mast + new Vector3(0, 1.60f, 0), 0.88f, 0.44f, 0.12f);
        // Yard and pier.
        b.Campfire(0.70f, -0.02f, 1.05f, false, y);
        RumStack(b, -1.02f, 0.10f, 0.1f, 1f, y);
        b.Chest(0.18f, 0.22f, 0.2f, 1.05f, true, y);
        b.Barrel(1.14f, 0.16f, 1.1f, y);
        b.Barrel(1.26f, 0.00f, 1f, y);
        WreckPier(b, -1.44f, 1.44f, 0.48f, 1.45f, y);
        b.At(new Vector3(0, y, 0), 0, () => b.Cannon(0.86f, 0.92f, -1.4f, 0.95f, S.Iron.Lightened(0.05f)));
        b.CannonBalls(0.52f, 0.84f, 1.1f, y);
        b.Crate(-0.62f, 0.80f, 0.23f, 0.2f, y);
        b.Crate(-0.40f, 0.90f, 0.19f, -0.4f, y);
        b.Sack(-0.86f, 0.90f, 1.1f, S.PatchCanvas, y);
        b.RopeCoil(0.05f, 0.94f, 1.1f, y);
    }

    /// <summary>Last stage: rough stone walls topped with stakes, a keep that wears a warship's hull, a round tower with a
    /// tarred cone and guns over the pier.</summary>
    private static void PirateFortress(BuildingKit b)
    {
        const float y = 0.12f;
        CribQuay(b, y, S.Cobble.Darkened(0.18f));
        var rough = S.StoneDark.Lightened(0.05f);
        // Walls with stakes instead of battlements.
        foreach (var (x, z, sx, sz) in new[] { (0f, -1.31f, 2.76f, 0.22f), (-1.28f, -0.44f, 0.22f, 1.60f), (1.28f, -0.44f, 0.22f, 1.60f) })
        {
            b.M.TaperedBox(new Vector3(x, y - 0.05f, z), new Vector2(sx + 0.06f, sz + 0.06f), new Vector2(sx, sz), 0.62f, rough, S.Stone.On(Surface.Cobble));
            var along = sx > sz ? new Vector3(sx / 2f - 0.05f, 0, 0) : new Vector3(0, 0, sz / 2f - 0.05f);
            b.Stakes(new Vector3(x, y + 0.56f, z) - along, new Vector3(x, y + 0.56f, z) + along, 0.24f, 0.052f);
        }
        // Keep.
        var at = new Vector3(-0.34f, y, -0.68f);
        const float kx = 1.36f, kz = 0.92f, wall = 1.02f;
        b.M.TaperedBox(at + new Vector3(0, -0.05f, 0), new Vector2(kx + 0.14f, kz + 0.14f), new Vector2(kx + 0.04f, kz + 0.04f), 0.22f, S.StoneDark.Darkened(0.12f), S.Stone);
        b.M.Box(at + new Vector3(0, 0.16f, 0), new Vector3(kx, wall - 0.16f, kz), rough);
        b.M.Box(at + new Vector3(0, wall - 0.30f, 0), new Vector3(kx + 0.12f, 0.30f, kz + 0.10f), S.Driftwood.Lightened(0.04f));
        b.M.Box(at + new Vector3(0, wall - 0.32f, 0), new Vector3(kx + 0.16f, 0.055f, kz + 0.14f), TarBoard);
        b.On(at, kx, kz, Side.Front, () =>
        {
            b.M.Box(new Vector3(0.08f, 0, 0.012f), new Vector3(0.44f, 0.50f, 0.05f), TarBoard);
            b.M.Box(new Vector3(0.08f, 0, 0.024f), new Vector3(0.34f, 0.44f, 0.05f), S.Door);
            foreach (var h in new[] { 0.10f, 0.32f }) b.M.Box(new Vector3(0.08f, h, 0.045f), new Vector3(0.34f, 0.035f, 0.02f), S.Iron);
            CrossedBones(b, 0.08f, 0.58f, 0.07f, 2.1f);
            b.Skull(new Vector3(0.08f, 0.64f, 0.07f), 1.8f);
            b.Banner(-0.42f, 0.98f, 0.20f, 0.52f);
            b.At(new Vector3(0, 0, 0.05f), 0, () => ShackWindow(b, 0.50f, 0.78f, 0.17f));
        });
        b.On(at, kx, kz, Side.Right, () => { b.Loophole(0, 0.36f, 0.24f); b.At(new Vector3(0, 0, 0.06f), 0, () => ShackWindow(b, 0, 0.78f, 0.17f)); });
        b.On(at, kx, kz, Side.Left, () => { b.Loophole(0, 0.36f, 0.24f); b.At(new Vector3(0, 0, 0.06f), 0, () => ShackWindow(b, 0, 0.78f, 0.17f)); });
        b.On(at, kx, kz, Side.Back, () => { b.Loophole(-0.3f, 0.36f, 0.24f); b.Loophole(0.3f, 0.36f, 0.24f); });
        HullRoof(b, at + new Vector3(0.05f, wall, 0), 0.02f, 1.78f, 1.16f, 0.72f);
        // Round tower.
        var t = new Vector3(0.98f, y, -0.86f);
        b.M.Cylinder(t + Vector3.Down * 0.05f, 0.42f, 0.24f, S.StoneDark.Darkened(0.12f), 11, 0.38f);
        b.M.Cylinder(t + new Vector3(0, 0.18f, 0), 0.355f, 1.20f, rough, 11, 0.325f);
        b.M.Cylinder(t + new Vector3(0, 1.32f, 0), 0.32f, 0.08f, TarBoard, 11, 0.42f);
        b.M.Cylinder(t + new Vector3(0, 1.40f, 0), 0.40f, 0.26f, S.Driftwood, 11, 0.40f);
        b.M.Cylinder(t + new Vector3(0, 1.64f, 0), 0.49f, 0.62f, TarBoard, 11, 0f);
        for (var i = 0; i < 11; i++)
        {
            var a = Mathf.Tau * (i + 0.5f) / 11f;
            b.At(t + new Vector3(0, 0, 0), a, () => b.M.Box(new Vector3(0, i % 3 == 0 ? 1.48f : 1.40f, 0.385f), new Vector3(0.075f, i % 3 == 0 ? 0.12f : 0.26f, 0.03f), i % 3 == 0 ? S.Char.On(Surface.Plain) : S.Driftwood.Lightened(0.12f)));
        }
        foreach (var a in new[] { 0f, 0.5f, 1.5f }) b.At(t, a * Mathf.Pi, () => b.At(new Vector3(0, 0, 0.342f), 0, () => b.Loophole(0, 0.62f, 0.24f)));
        b.At(t, 0, () => b.At(new Vector3(0, 0, 0.35f), 0, () => b.Banner(0, 1.26f, 0.16f, 0.36f)));
        b.SkullFlag(t + new Vector3(0, 2.18f, 0), 0.82f, 0.54f, Mathf.Pi);
        b.SkullFlag(new Vector3(-1.22f, y + 0.5f, 0.26f), 0.98f, 0.40f, 0.1f);
        // Guns behind gabions, shot, plunder.
        void Gun(float x, float z) => b.At(new Vector3(x, y, z), 0, () => b.Cannon(0, 0, -Mathf.Pi / 2f, 1f, S.Iron.Lightened(0.05f)));
        Gun(0.98f, 0.10f);
        Gun(-0.86f, 0.12f);
        foreach (var x in new[] { 0.72f, 1.24f, -1.12f, -0.60f })
            b.M.Cylinder(new Vector3(x, y - 0.02f, 0.30f), 0.095f, 0.22f, S.Reed.Darkened(0.18f), 8, 0.105f, S.SoilPatch);
        b.CannonBalls(0.60f, 0.02f, 1.1f, y);
        b.Chest(0.16f, 0.22f, 0.15f, 1.15f, true, y);
        WreckPier(b, -1.44f, 1.44f, 0.48f, 1.45f, y);
        RumStack(b, 0.50f, 0.86f, 1.2f, 1f, y);
        b.Crate(-0.52f, 0.80f, 0.23f, 0.2f, y);
        b.Crate(-0.30f, 0.90f, 0.19f, -0.4f, y);
        b.RopeCoil(-0.78f, 0.92f, 1.1f, y);
        b.At(new Vector3(0, y, 0), 0, () => b.Anchor(1.02f, 1.02f, 0.5f, 1.1f));
    }

    // ---------------------------------------------------------------- homes and work

    /// <summary>Crew shack in three looks: loose boards, an upturned longboat or patched canvas for a roof.</summary>
    private static void PirateHut(BuildingKit b)
    {
        var at = new Vector3(-0.20f, 0, -0.26f);
        float sx = b.Pick(1.02f, 0.84f, 0.98f), sz = b.Pick(0.84f, 1.06f, 0.80f), wall = b.Pick(0.48f, 0.42f, 0.50f);
        var lean = b.Pick(0.09f, -0.06f, 0.07f);
        b.Lean(at, b.Pick(0.03f, -0.04f, 0.05f), lean, 0.03f, () =>
        {
            BoardWalls(b, Vector3.Zero, sx, sz, wall);
            b.On(Vector3.Zero, sx, sz, Side.Front, () => { ShackDoor(b, b.Pick(0.20f, 0.02f, -0.18f)); if (b.Variant != 1) ShackWindow(b, b.Pick(-0.22f, 0, 0.18f), 0.20f); });
            b.On(Vector3.Zero, sx, sz, Side.Right, () => { ShackWindow(b, b.Pick(0.05f, 0.24f, 0.05f), 0.18f); if (b.Variant == 1) ShackWindow(b, -0.22f, 0.18f); });
            b.On(Vector3.Zero, sx, sz, Side.Left, () => ShackWindow(b, 0.02f, 0.20f));
            b.On(Vector3.Zero, sx, sz, Side.Back, () => ShackWindow(b, 0.08f, 0.20f));
            var top = new Vector3(0, wall, 0);
            switch (b.Variant)
            {
                case 0:
                    BoardRoof(b, top, sx, sz, 0.58f, 0.08f, 1);
                    RoofPatch(b, top, sz, 0.58f, 1f, 0.20f, 0.55f, 0.32f, 0.30f, true);
                    RoofPatch(b, top, sz, 0.58f, 1f, -0.24f, 0.34f, 0.24f, 0.22f);
                    RoofPatch(b, top, sz, 0.58f, -1f, -0.10f, 0.50f, 0.34f, 0.30f);
                    StovePipe(b, new Vector3(-0.30f, wall + 0.30f, -0.16f), 0.46f);
                    break;
                case 1:
                    HullRoof(b, top + new Vector3(0, -0.01f, -0.03f), Mathf.Pi / 2f, 1.32f, 1.04f, 0.60f);
                    b.On(Vector3.Zero, sx, 1.30f, Side.Front, () => { CrossedBones(b, 0, wall + 0.24f, 0.09f, 1.2f); b.Skull(new Vector3(0, wall + 0.19f, 0.08f), 1.25f); });
                    StovePipe(b, new Vector3(0.18f, wall + 0.42f, -0.22f), 0.42f);
                    break;
                default:
                    BoardRoof(b, top, sx, sz, 0.54f, 0.07f, 5);
                    RoofPatch(b, top, sz, 0.54f, 1f, -0.18f, 0.50f, 0.46f, 0.40f);
                    RoofPatch(b, top, sz, 0.54f, 1f, 0.28f, 0.62f, 0.26f, 0.28f, true);
                    RoofPatch(b, top, sz, 0.54f, -1f, 0.12f, 0.50f, 0.40f, 0.36f);
                    StovePipe(b, new Vector3(0.28f, wall + 0.28f, -0.16f), 0.46f);
                    break;
            }
        });
        // Yard: washing line, fire, rum.
        b.Rack(0.60f, 0.12f, 0.62f, 0.44f, Mathf.Pi / 2f + 0.1f, () =>
        {
            b.Drape(-0.17f, 0.40f, 0.17f, 0.20f, S.PatchCanvas.Lightened(0.2f));
            b.Drape(0.03f, 0.40f, 0.13f, 0.24f, S.Cloth, true);
            b.Drape(0.19f, 0.40f, 0.12f, 0.16f, S.ShutterRed.On(Surface.Cloth));
        });
        b.Campfire(b.Pick(0.18f, 0.24f, 0.22f), 0.62f, 1f, true);
        b.Barrel(-0.62f, 0.44f, 1.1f);
        b.Barrel(-0.78f, 0.34f);
        if (b.Variant == 1) b.Cask(new Vector3(-0.46f, 0.09f, 0.66f), 1f, 0.5f);
        else b.Crate(-0.50f, 0.62f, 0.18f, 0.5f);
        b.SkullFlag(new Vector3(-0.86f, 0, b.Pick(0.76f, 0.80f, 0.72f)), 0.98f, 0.32f);
    }

    /// <summary>Stilt hut under a rowing boat, nets and fish on a pole.</summary>
    private static void PirateFisher(BuildingKit b)
    {
        foreach (var x in new[] { -0.33f, 0.07f }) foreach (var z in new[] { -0.33f, 0.07f }) b.M.Cylinder(new Vector3(x, -BuildingKit.Sink, z), 0.028f, 0.24f + BuildingKit.Sink, TarBoard, 5);
        b.M.Box(new Vector3(-0.13f, 0.085f, -0.10f), new Vector3(0.54f, 0.035f, 0.60f), S.Driftwood.Lightened(0.10f));
        b.Lean(new Vector3(-0.13f, 0.11f, -0.15f), 0, 0.06f, 0.02f, () =>
        {
            b.M.Box(Vector3.Zero, new Vector3(0.40f, 0.27f, 0.42f), S.Driftwood.Lightened(0.06f));
            b.On(Vector3.Zero, 0.40f, 0.42f, Side.Front, () => { b.CornerPosts(0.40f, 0, 0.27f, TarBoard); b.M.Box(new Vector3(-0.02f, 0, 0.008f), new Vector3(0.15f, 0.21f, 0.03f), S.Door.Darkened(0.1f)); });
            b.On(Vector3.Zero, 0.40f, 0.42f, Side.Right, () => { b.CornerPosts(0.42f, 0, 0.27f, TarBoard); ShackWindow(b, 0, 0.10f, 0.11f); });
            b.On(Vector3.Zero, 0.40f, 0.42f, Side.Left, () => ShackWindow(b, 0, 0.10f, 0.11f));
            HullRoof(b, new Vector3(0, 0.255f, -0.01f), Mathf.Pi / 2f, 0.61f, 0.54f, 0.30f, S.ShutterRed, false);
        });
        // Net over a pole, fish.
        b.Rack(0.33f, -0.16f, 0.40f, 0.36f, Mathf.Pi / 2f, () =>
        {
            b.Drape(0.06f, 0.33f, 0.22f, 0.24f, S.CopperGreen.On(Surface.Cloth).Darkened(0.22f), false, 0, 1.15f);
            for (var i = 0; i < 3; i++) b.M.Lump(new Vector3(-0.14f + i * 0.055f, 0.26f, 0.02f), new Vector3(0.016f, 0.050f, 0.024f), S.Steel.On(Surface.Plain), 0, 0f);
        });
        // Front half over the water (DD-095): a bulkhead of wreck boards between tarred posts, a ladder down to a landing just
        // above the water.
        const float face = 0.12f;
        var water = -S.HarbourWater;
        var landing = water + 0.14f;
        b.M.Box(new Vector3(0, -S.HarbourDepth, face - 0.10f), new Vector3(0.94f, S.HarbourDepth + 0.01f, 0.10f), S.Tarred, S.Driftwood.Darkened(0.08f));
        // Ground of the hut: the whole tile is open water (ShoreDocks).
        b.M.Box(new Vector3(0, -S.HarbourDepth, (face - 0.63f) / 2f), new Vector3(0.94f, S.HarbourDepth, face + 0.33f), S.Tarred, S.DirtPatch.Darkened(0.12f));
        // Boards (the wood paint draws them), wet below, two tarred planks between.
        b.M.Box(new Vector3(0, water - 0.16f, face - 0.02f), new Vector3(0.92f, 0.46f, 0.04f), S.Driftwood.Darkened(0.25f));
        b.M.Box(new Vector3(0, water + 0.30f, face - 0.02f), new Vector3(0.92f, -water - 0.30f, 0.04f), S.Driftwood.Lightened(0.05f));
        foreach (var y in new[] { water + 0.52f, -0.36f }) b.M.Box(new Vector3(0.01f, y, face + 0.002f), new Vector3(0.92f, 0.09f, 0.012f), TarBoard);
        foreach (var x in new[] { -0.44f, 0.44f }) b.M.Cylinder(new Vector3(x, -S.HarbourDepth, face + 0.02f), 0.035f, S.HarbourDepth + 0.08f, TarBoard, 5, 0.030f, S.Driftwood);
        for (var i = 0; i < 3; i++)
        {
            var paint = i == 1 ? TarBoard : S.Driftwood.Lightened(0.12f * TerrainHeights.Hash01(i, 4, 61));
            b.M.Box(new Vector3(-0.33f + i * 0.28f, landing - 0.04f, 0.30f + 0.01f * i), new Vector3(0.26f, 0.04f, 0.30f - 0.03f * (i % 2)), paint);
        }
        foreach (var x in new[] { -0.44f, 0.42f }) b.M.Cylinder(new Vector3(x, -S.HarbourDepth, 0.43f), 0.033f, S.HarbourDepth + landing + 0.16f, TarBoard, 5, 0.028f, S.Driftwood);
        foreach (var x in new[] { 0.16f, 0.30f }) b.M.Box(new Vector3(x, landing, face + 0.06f), new Vector3(0.025f, -landing + 0.16f, 0.025f), S.Driftwood);
        for (var y = landing + 0.20f; y < 0.12f; y += 0.26f) b.M.Box(new Vector3(0.23f, y, face + 0.06f), new Vector3(0.14f, 0.018f, 0.020f), S.Driftwood.Lightened(0.08f));
        b.Barrel(-0.16f, 0.34f, 0.72f, landing);
        b.SkullFlag(new Vector3(-0.42f, landing, 0.40f), 0.66f, 0.22f);
    }

    /// <summary>Patched tent beside sawn wreck wood: logs, stumps, a saw horse.</summary>
    private static void PirateWoodcutter(BuildingKit b)
    {
        PatchTent(b, new Vector3(-0.34f, 0, -0.34f), -Mathf.Pi / 2f + 0.12f, 0.98f, 1.02f, 0.86f, 7);
        // Log pile between posts.
        foreach (var z in new[] { -0.72f, -0.18f }) b.M.Box(new Vector3(0.62f, -BuildingKit.Sink, z), new Vector3(0.05f, 0.42f + BuildingKit.Sink, 0.05f), TarBoard);
        b.At(new Vector3(0.62f, 0, -0.45f), 0, () =>
        {
            for (var r = 0; r < 3; r++) for (var i = 0; i < 4 - r; i++) b.M.LogX(new Vector3(0.02f * (i % 2), 0.055f + r * 0.10f, (i - (3 - r) / 2f) * 0.118f), 0.060f, 0.54f, S.Driftwood.Lightened(0.05f * ((i + r) % 3)), 7);
        });
        // Saw horse with a half-cut trunk.
        b.At(new Vector3(0.40f, 0, 0.42f), -0.35f, () =>
        {
            foreach (var x in new[] { -0.17f, 0.17f }) foreach (var s in new[] { -1f, 1f }) b.Strut(new Vector3(x, -0.05f, s * 0.11f), new Vector3(x, 0.27f, -s * 0.05f), 0.036f, S.Driftwood);
            b.M.LogX(new Vector3(0.05f, 0.24f, 0), 0.062f, 0.66f, S.Wood, 8);
            b.M.Box(new Vector3(0.08f, 0.22f, 0), new Vector3(0.012f, 0.13f, 0.34f), S.Steel);
            foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(0.08f, 0.25f, s * 0.19f), new Vector3(0.034f, 0.09f, 0.034f), S.WoodDark);
        });
        foreach (var (x, z, s) in new[] { (-0.24f, 0.58f, 1.2f), (0.80f, 0.12f, 0.9f), (0.02f, 0.82f, 0.8f) }) b.M.Cylinder(new Vector3(x, -0.06f, z), 0.090f * s, 0.06f + 0.11f * s, S.Wood, 8, 0.078f * s, S.WoodLight.Lightened(0.08f));
        b.Strut(new Vector3(-0.24f, 0.12f, 0.58f), new Vector3(-0.40f, 0.34f, 0.60f), 0.026f, S.WoodLight);
        b.M.Box(new Vector3(-0.24f, 0.115f, 0.58f), new Vector3(0.07f, 0.075f, 0.024f), S.Steel);
        b.Planks(0.52f, 0.78f, 0.50f, 2, 0.1f);
        b.SkullFlag(new Vector3(-0.82f, 0, 0.56f), 1.02f, 0.34f);
    }

    /// <summary>Rum still: a big copper pot under a canvas roof, its coil in a barrel, casks everywhere.</summary>
    private static void PirateDistillery(BuildingKit b)
    {
        var at = new Vector3(-0.31f, 0, -0.42f);
        const float sx = 0.92f, sz = 0.80f, wall = 0.50f;
        b.Lean(at, 0.02f, -0.06f, 0.03f, () =>
        {
            BoardWalls(b, Vector3.Zero, sx, sz, wall);
            b.On(Vector3.Zero, sx, sz, Side.Front, () => { ShackDoor(b, -0.16f); ShackWindow(b, 0.20f, 0.20f); });
            b.On(Vector3.Zero, sx, sz, Side.Left, () => ShackWindow(b, 0, 0.20f));
            b.On(Vector3.Zero, sx, sz, Side.Back, () => ShackWindow(b, 0, 0.20f));
            BoardRoof(b, new Vector3(0, wall, 0), sx, sz, 0.56f, 0.08f, 9);
            RoofPatch(b, new Vector3(0, wall, 0), sz, 0.56f, 1f, -0.20f, 0.50f, 0.32f, 0.32f, true);
            RoofPatch(b, new Vector3(0, wall, 0), sz, 0.56f, -1f, 0.15f, 0.50f, 0.36f, 0.32f);
        });
        // Still on a stone hearth.
        var p = new Vector3(0.52f, 0, -0.26f);
        b.M.Cylinder(p + Vector3.Down * BuildingKit.Sink, 0.28f, 0.22f + BuildingKit.Sink, S.StoneDark, 10, 0.26f, S.Stone.On(Surface.Plain));
        foreach (var a in new[] { 0f, Mathf.Pi / 2f }) b.At(p, a, () => { b.M.Box(new Vector3(0, 0.03f, 0.255f), new Vector3(0.17f, 0.13f, 0.03f), S.Char.On(Surface.Plain)); b.M.Box(new Vector3(0, 0.03f, 0.262f), new Vector3(0.12f, 0.065f, 0.03f), S.Ember); });
        b.M.Cylinder(p + new Vector3(0, 0.21f, 0), 0.20f, 0.10f, S.Copper, 12, 0.255f);
        b.M.Cylinder(p + new Vector3(0, 0.31f, 0), 0.255f, 0.14f, S.Copper, 12, 0.235f);
        b.M.Cylinder(p + new Vector3(0, 0.45f, 0), 0.235f, 0.15f, S.Copper.Lightened(0.06f), 12, 0.085f);
        b.M.Cylinder(p + new Vector3(0, 0.36f, 0), 0.258f, 0.03f, S.Iron, 12);
        b.M.Cylinder(p + new Vector3(0, 0.59f, 0), 0.075f, 0.16f, S.Copper, 9, 0.095f);
        b.M.Cylinder(p + new Vector3(0, 0.75f, 0), 0.095f, 0.07f, S.Copper.Lightened(0.06f), 9, 0.02f);
        var tub = new Vector3(0.52f, 0, 0.40f);
        b.Strut(p + new Vector3(0, 0.74f, 0.04f), tub + new Vector3(0, 0.52f, -0.06f), 0.050f, S.Copper);
        b.Strut(tub + new Vector3(0, 0.53f, -0.07f), tub + new Vector3(0, 0.22f, -0.03f), 0.045f, S.Copper);
        b.M.Cylinder(tub + Vector3.Down * 0.05f, 0.17f, 0.35f, S.Wood.Lerp(S.Driftwood.Color, 0.4f), 10, 0.19f, S.Pool);
        foreach (var y in new[] { 0.04f, 0.21f }) b.M.Cylinder(tub + new Vector3(0, y, 0), 0.186f, 0.028f, S.Iron, 10);
        b.M.AddSmoke(p + new Vector3(0, 0.86f, 0), SmokeKind.Boiler);
        // Rum.
        RumStack(b, -0.10f, 0.60f, 1.35f, 1.1f);
        b.Barrel(-0.52f, 0.40f, 1.15f);
        b.Barrel(-0.68f, 0.52f, 1.05f);
        b.Barrel(0.24f, 0.80f, 1f);
        CaneBundle(b, 0.80f, 0.70f, 0f, 1.3f);
        b.Skull(new Vector3(-0.52f, 0.23f, 0.40f), 0.9f, 0.5f);
        b.SkullFlag(new Vector3(-0.86f, 0, 0.78f), 1.00f, 0.34f);
    }

    /// <summary>Forge under an open board roof: rough furnace, anvil, guns taken from ships.</summary>
    private static void PirateForge(BuildingKit b)
    {
        var at = new Vector3(-0.16f, 0, -0.40f);
        const float sx = 1.30f, sz = 0.86f, post = 0.68f;
        // Furnace against the back left corner, chimney through the roof.
        b.M.Box(at + new Vector3(-0.30f, -BuildingKit.Sink, -0.08f), new Vector3(0.58f, 0.40f + BuildingKit.Sink, 0.62f), S.StoneDark, S.Stone.On(Surface.Plain));
        b.M.Box(at + new Vector3(-0.30f, 0.10f, 0.225f), new Vector3(0.30f, 0.22f, 0.03f), S.Char.On(Surface.Plain));
        b.M.Box(at + new Vector3(-0.30f, 0.10f, 0.234f), new Vector3(0.22f, 0.13f, 0.03f), S.Ember);
        b.M.Lump(at + new Vector3(-0.30f, 0.41f, 0.08f), new Vector3(0.17f, 0.05f, 0.11f), S.Ember, 0, 0.2f);
        b.Chimney(at + new Vector3(-0.34f, 0.36f, -0.24f), 1.50f, S.StoneDark, true, 0.22f, kind: SmokeKind.Forge);
        b.Lean(at, 0, 0.05f, 0.02f, () =>
        {
            foreach (var x in new[] { -sx / 2f + 0.03f, 0.10f, sx / 2f - 0.03f }) foreach (var z in new[] { -sz / 2f + 0.03f, sz / 2f - 0.03f }) b.M.Cylinder(new Vector3(x, -BuildingKit.Sink, z), 0.040f, post + BuildingKit.Sink, S.Driftwood.Lightened(0.05f), 6, 0.034f);
            foreach (var z in new[] { -sz / 2f + 0.03f, sz / 2f - 0.03f }) b.M.Box(new Vector3(0, post - 0.06f, z), new Vector3(sx, 0.06f, 0.055f), TarBoard);
            b.M.Box(new Vector3(0, 0.03f, -sz / 2f + 0.03f), new Vector3(sx, post - 0.12f, 0.035f), S.Driftwood);
            BoardRoof(b, new Vector3(0, post, 0), sx, sz, 0.50f, 0.08f, 13);
            RoofPatch(b, new Vector3(0, post, 0), sz, 0.50f, 1f, 0.36f, 0.52f, 0.34f, 0.32f, true);
            RoofPatch(b, new Vector3(0, post, 0), sz, 0.50f, 1f, 0.02f, 0.34f, 0.24f, 0.22f);
            RoofPatch(b, new Vector3(0, post, 0), sz, 0.50f, -1f, 0.30f, 0.50f, 0.36f, 0.32f);
        });
        b.Anvil(0.22f, 0.24f);
        b.M.Cylinder(new Vector3(-0.12f, 0, 0.26f), 0.085f, 0.15f, S.Wood, 8, 0.095f, S.Pool);
        // Gun barrels on bearers, one on its carriage, shot.
        foreach (var z in new[] { 0.32f, 0.66f }) b.M.Box(new Vector3(0.62f, -0.02f, z), new Vector3(0.44f, 0.065f, 0.06f), S.Tarred);
        foreach (var x in new[] { 0.50f, 0.64f, 0.78f }) b.At(new Vector3(x, 0.095f, 0.76f), Mathf.Pi / 2f, () => b.CannonBarrel(Vector3.Zero, 0.54f, x > 0.7f ? S.Bronze : S.Iron.Lightened(0.06f)));
        b.Cannon(-0.40f, 0.62f, -0.55f, 0.95f, S.Iron.Lightened(0.06f));
        b.CannonBalls(0.10f, 0.74f, 1.25f);
        b.Heap(0.74f, -0.42f, 0.65f, S.Coal.Lightened(0.06f), 3);
        b.SkullFlag(new Vector3(-0.86f, 0, 0.30f), 1.10f, 0.34f);
    }

    /// <summary>Gun tower. Plain: leaning legs with cross braces. Fortified: a stone drum, a timber storey and four guns
    /// instead of two.</summary>
    private static void PirateTower(BuildingKit b, bool fortified)
    {
        var top = fortified ? 1.62f : 1.28f;
        var deck = fortified ? 1.34f : 1.10f;
        if (fortified)
        {
            b.M.Cylinder(new Vector3(0, -BuildingKit.Sink, 0), 0.80f, 0.20f + BuildingKit.Sink, S.StoneDark.Darkened(0.1f), 12, 0.76f, S.Stone.On(Surface.Plain));
            b.M.Cylinder(new Vector3(0, 0.18f, 0), 0.72f, 0.72f, S.StoneDark.Lightened(0.06f), 12, 0.63f, S.StoneDark.Lightened(0.10f).On(Surface.Plain));
            b.M.Box(new Vector3(0, 0.88f, 0), new Vector3(0.84f, top - 0.88f, 0.84f), S.Driftwood.Lightened(0.04f));
            foreach (var side in new[] { Side.Front, Side.Right, Side.Back, Side.Left }) b.On(new Vector3(0, 0.88f, 0), 0.84f, 0.84f, side, () => { b.CornerPosts(0.84f, 0, top - 0.88f, TarBoard); ShackWindow(b, 0, 0.30f, 0.17f); });
            b.At(new Vector3(0, 0, 0.70f), 0, () => { ShackDoor(b, 0, 0.26f, 0.44f); b.Skull(new Vector3(0, 0.60f, -0.01f), 1.6f); CrossedBones(b, 0, 0.535f, 0.03f, 1.8f); });
            b.At(new Vector3(0.70f, 0, 0), Mathf.Pi / 2f, () => b.At(new Vector3(0, 0, -0.03f), 0, () => b.Loophole(0, 0.40f, 0.24f)));
            foreach (var (x, z) in new[] { (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f) }) b.Strut(new Vector3(x * 0.38f, 1.22f, z * 0.38f), new Vector3(x * 0.60f, top, z * 0.60f), 0.055f, TarBoard);
            b.Stones(-0.74f, 0.70f, 1.2f);
        }
        else
        {
            foreach (var (x, z) in new[] { (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f) })
                b.Strut(new Vector3(x * 0.56f, -BuildingKit.Sink, z * 0.56f), new Vector3(x * 0.42f, top, z * 0.42f), 0.115f, x * z > 0 ? S.Driftwood.Lightened(0.06f) : TarBoard);
            for (var i = 0; i < 4; i++)
                b.At(Vector3.Zero, i * Mathf.Pi / 2f, () =>
                {
                    b.Strut(new Vector3(-0.54f, 0.14f, 0.55f), new Vector3(0.46f, 0.86f, 0.46f), 0.055f, S.Driftwood.Lightened(0.14f));
                    b.Strut(new Vector3(0.54f, 0.14f, 0.56f), new Vector3(-0.46f, 0.86f, 0.47f), 0.055f, S.Driftwood);
                    b.Strut(new Vector3(-0.49f, 0.92f, 0.47f), new Vector3(0.49f, 0.90f, 0.47f), 0.060f, TarBoard);
                });
            // Store under the platform.
            RumStack(b, -0.06f, -0.10f, 0.2f, 1f);
            b.Crate(0.26f, 0.22f, 0.20f, 0.3f);
        }
        // Ladder up the front.
        var foot = new Vector3(fortified ? 0.42f : 0.16f, -0.05f, fortified ? 0.90f : 0.80f);
        var head = new Vector3(foot.X, top + 0.10f, fortified ? 0.66f : 0.53f);
        if (!fortified)
        {
            foreach (var s in new[] { -0.075f, 0.075f }) b.Strut(foot + new Vector3(s, 0, 0), head + new Vector3(s, 0, 0), 0.034f, S.WoodLight.Darkened(0.05f));
            for (var i = 1; i < 10; i++) b.M.Box(foot.Lerp(head, i / 10f), new Vector3(0.16f, 0.024f, 0.028f), S.WoodLight);
        }
        // Platform of loose boards with a parapet of stakes and gun gaps in the middle of the armed sides.
        b.M.Box(new Vector3(0, top - 0.03f, 0), new Vector3(deck - 0.08f, 0.06f, deck - 0.08f), S.Tarred);
        var n = Mathf.RoundToInt(deck / 0.14f);
        for (var i = 0; i < n; i++)
        {
            var r = TerrainHeights.Hash01(i, fortified ? 2 : 1, 59);
            b.M.Box(new Vector3((i + 0.5f) / n * deck - deck / 2f, top + 0.02f, 0.03f * (r - 0.5f)), new Vector3(deck / n * 0.92f, 0.04f, deck + 0.10f * r), r < 0.4f ? TarBoard : S.Driftwood.Lightened(0.14f * r));
        }
        for (var i = 0; i < 4; i++)
        {
            var armed = fortified || i < 2;
            b.At(new Vector3(0, top + 0.05f, 0), i * Mathf.Pi / 2f, () =>
            {
                var (e, z) = (deck / 2f - 0.05f, deck / 2f - 0.05f);
                if (armed)
                {
                    b.Stakes(new Vector3(-e, 0, z), new Vector3(-0.17f, 0, z), 0.24f, 0.050f);
                    b.Stakes(new Vector3(0.17f, 0, z), new Vector3(e, 0, z), 0.24f, 0.050f);
                    b.At(new Vector3(0, 0, z - 0.12f), 0, () => b.Cannon(0, 0, -Mathf.Pi / 2f, 0.72f, S.Iron.Lightened(0.06f)));
                }
                else b.Stakes(new Vector3(-e, 0, z), new Vector3(e, 0, z), 0.24f, 0.050f);
            });
        }
        b.On(new Vector3(0, 0, 0), deck, deck, Side.Front, () => b.At(new Vector3(-deck * 0.32f, 0, 0.0f), 0, () => b.Banner(0, top + 0.02f, 0.17f, 0.34f)));
        b.On(new Vector3(0, 0, 0), deck, deck, Side.Right, () => b.At(new Vector3(deck * 0.32f, 0, 0.0f), 0, () => b.Banner(0, top + 0.02f, 0.17f, 0.34f)));
        b.SkullFlag(new Vector3(-0.05f, top + 0.06f, -0.05f), fortified ? 1.20f : 1.05f, fortified ? 0.56f : 0.46f);
        b.CannonBalls(-deck * 0.27f, -deck * 0.26f, 0.9f, top + 0.05f);
    }
}
