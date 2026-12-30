using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>What shots have done to a ship (DD-157): holes in the hull with torn boards, broken rails and flames on deck. One mesh per
/// state, shared by all ships of the type with the same <see cref="Shown.Pattern"/>. Soot and torn sails: <c>painted_body.gdshaderinc</c>,
/// smoke: <see cref="ShipFigure.Smoke"/>.</summary>
public static class ShipDamage
{
    /// <summary>Share of the health that is lost when the first hole, smoke and fire appear.</summary>
    public const float FirstHole = 0.25f, FirstSmoke = 0.50f, FirstFire = 0.75f;
    public const int MaxHoles = 8, MaxFlames = 3, Patterns = 4;
    /// <summary>Budget of all holes of a ship.</summary>
    public const int MaxTriangles = 1500;

    /// <summary>Visible stage of the damage.</summary>
    public readonly record struct Shown(int Holes, int Flames, int Pattern)
    {
        public static Shown Of(float damage, int pattern) => new(
            damage < FirstHole ? 0 : Math.Clamp(1 + (int)((damage - FirstHole) / 0.09f), 1, MaxHoles),
            damage <= FirstFire ? 0 : Math.Clamp(1 + (int)((damage - FirstFire) / 0.08f), 1, MaxFlames),
            damage < FirstHole ? 0 : pattern);
    }

    private static readonly Dictionary<(ShipModels.Model, int Holes, int Pattern), ArrayMesh> Holes = [];
    private static readonly Dictionary<(ShipModels.Model, int Flames, int Pattern), ArrayMesh> Fires = [];

    /// <summary>Places on the hull: along the ship and up the side (0 waterline, 1 rail), starboard and port in turns. They keep clear of
    /// the gun ports.</summary>
    public static IEnumerable<(float X, float V, float Side)> Places(ShipModels.Model model, int pattern)
    {
        float[] along = [0.02f, -0.24f, 0.26f, -0.38f];
        for (var i = 0; i < MaxHoles; i++)
        {
            var (row, side) = (i / 2, (i + pattern) % 2 == 0 ? 1f : -1f);
            var x = model.Hull.Middle + model.Length * (along[(row + pattern) % 4] + 0.05f * (Hash(i, pattern, 3) - 0.5f));
            // The widest gap between two ports nearby.
            var best = x;
            var room = -1f;
            for (var step = -4; step <= 4; step++)
            {
                var at = x + step * 0.03f;
                var gap = model.Guns.Count == 0 ? 1f : model.Guns.Min(g => Mathf.Abs(g.At.X - at));
                if (Mathf.Min(gap, 0.13f) <= room + 0.001f) continue;
                (best, room) = (at, Mathf.Min(gap, 0.13f));
            }
            yield return (best, 0.46f + 0.30f * Hash(i, pattern, 5), side);
        }
    }

    public static ArrayMesh? HolesOf(ShipModels.Model model, Shown shown)
    {
        if (shown.Holes == 0) return null;
        if (Holes.TryGetValue((model, shown.Holes, shown.Pattern), out var mesh)) return mesh;
        var b = new BuildingKit(0, 0, 0);
        var i = 0;
        foreach (var (x, v, side) in Places(model, shown.Pattern).Take(shown.Holes))
        {
            Hole(b.M, model.Hull, x, v, side, i * 16 + shown.Pattern);
            if (i is 1 or 2 or 5) BrokenRail(b.M, model.Hull, model.Hull.Middle + model.Length * (0.04f + 0.10f * (i - 2.5f) / 2.5f), side, i * 16 + shown.Pattern);
            i++;
        }
        return Holes[(model, shown.Holes, shown.Pattern)] = b.M.ToMesh(Materials.Ship);
    }

    public static ArrayMesh? FlamesOf(ShipModels.Model model, Shown shown)
    {
        if (shown.Flames == 0) return null;
        if (Fires.TryGetValue((model, shown.Flames, shown.Pattern), out var mesh)) return mesh;
        var tongues = new List<(Vector3 Foot, float Size, float Seed)>();
        for (var i = 0; i < shown.Flames; i++)
        {
            var (at, size) = (Seat(model, i, shown.Pattern), 0.36f - 0.05f * i);
            tongues.Add((at, size, Hash(i, shown.Pattern, 41)));
            tongues.Add((at + new Vector3(0.10f, 0f, 0.05f), size * 0.66f, Hash(i, shown.Pattern, 42)));
            tongues.Add((at + new Vector3(-0.09f, 0f, 0.04f), size * 0.55f, Hash(i, shown.Pattern, 43)));
        }
        return Fires[(model, shown.Flames, shown.Pattern)] = EffectMeshes.Tongues(tongues);
    }

    /// <summary>Seat of fire <paramref name="i"/> on the deck, also the place where smoke rises.</summary>
    public static Vector3 Seat(ShipModels.Model model, int i, int pattern)
    {
        float[] along = [0.13f, -0.10f, 0.27f];
        var x = model.Hull.Middle + model.Length * along[(i + pattern) % 3];
        var side = (i + pattern) % 2 == 0 ? 1f : -1f;
        var rail = model.Hull.Side(x, 1f);
        return new Vector3(x, rail.Y - 0.09f, side * rail.Z * 0.50f);
    }

    /// <summary>Raw torn wood with a dark gap in it, painted on the curve of the hull, and boards that stick out.</summary>
    private static void Hole(MeshKit k, ShipHull hull, float x, float v, float side, int seed)
    {
        const int corners = 9;
        var wide = 0.085f + 0.045f * Hash(seed, 1, 7);
        var high = 0.055f + 0.025f * Hash(seed, 2, 7);
        var perV = 1f / hull.Rail(x);

        (Vector3 At, Vector3 Normal) On(float along, float up, float lift)
        {
            var (px, pv) = (Mathf.Clamp(x + along, hull.Stern + 0.03f, hull.Bow - 0.03f), Mathf.Clamp(v + up * perV, 0.08f, 0.96f));
            var (at, n) = (hull.Side(px, pv), hull.Normal(px, pv));
            at += n * lift;
            return (at with { Z = at.Z * side }, n with { Z = n.Z * side });
        }

        void Star(float size, float lift, Paint paint, int salt)
        {
            MeshKit.Corner3 Corner(int i)
            {
                // Boards break lengthwise: long points fore and aft, short ones up and down.
                var angle = i % corners * Mathf.Tau / corners;
                var r = size * (i % corners % 2 == 0 ? 1.12f : 0.70f) * (0.85f + 0.30f * Hash(seed, i % corners, salt));
                var (at, n) = On(Mathf.Cos(angle) * wide * r, Mathf.Sin(angle) * high * r, lift);
                return new MeshKit.Corner3(at, n, Vector2.Zero);
            }
            var (middle, normal) = On(0f, 0f, lift);
            for (var i = 0; i < corners; i++) k.Sheet(new MeshKit.Corner3(middle, normal, Vector2.Zero), Corner(i), Corner(i + 1), paint, Vector2.Zero, 9);
        }

        Star(1.55f, 0.012f, S.WoodDust, 11);
        Star(1.0f, 0.018f, S.Char.On(Surface.Plain), 12);
        Paint[] boards = [S.WoodLight, S.WoodDark, S.Wood, S.WoodLight];
        for (var i = 0; i < 4; i++)
        {
            var angle = (i + Hash(seed, i, 21)) * Mathf.Tau / 4f;
            var (at, n) = On(Mathf.Cos(angle) * wide * 0.95f, Mathf.Sin(angle) * high * 0.95f, 0f);
            var along = new Vector3(-Mathf.Cos(angle), -0.35f * Mathf.Sin(angle), 0f);
            Shard(k, at, (n * 0.9f + along * 0.8f).Normalized(), 0.07f + 0.06f * Hash(seed, i, 22), boards[i]);
        }
    }

    /// <summary>A piece shot out of the rail: burnt gap and splinters that point up.</summary>
    private static void BrokenRail(MeshKit k, ShipHull hull, float x, float side, int seed)
    {
        var (from, to) = (hull.Side(x - 0.09f, 1f), hull.Side(x + 0.09f, 1f));
        var middle = (from + to) / 2f;
        k.Box(new Vector3(middle.X, middle.Y - 0.028f, side * (middle.Z - 0.005f)), new Vector3(0.17f, 0.054f, 0.080f), S.Char.On(Surface.Plain));
        for (var i = 0; i < 4; i++)
        {
            var t = i / 3f;
            var at = from.Lerp(to, t);
            Shard(k, at with { Z = at.Z * side }, new Vector3((t - 0.5f) * -1.2f, 0.9f, side * (0.5f - Hash(seed, i, 31))).Normalized(), 0.06f + 0.06f * Hash(seed, i, 32), i % 2 == 0 ? S.WoodLight : S.Wood);
        }
    }

    /// <summary>Pointed piece of a board.</summary>
    private static void Shard(MeshKit k, Vector3 foot, Vector3 along, float length, Paint paint)
    {
        var x = (Mathf.Abs(along.Y) > 0.9f ? Vector3.Right : Vector3.Up).Cross(along).Normalized();
        k.Placed(new Transform3D(new Basis(x, along, x.Cross(along)), foot - along * 0.02f),
            () => k.TaperedBox(Vector3.Zero, new Vector2(0.040f, 0.016f), new Vector2(0.008f, 0.010f), length + 0.02f, paint));
    }

    private static float Hash(int a, int b, int salt) => TerrainHeights.Hash01(a, b, salt);
}
