using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Watchtower, castles, walls and gates: warm grey masonry on dark bases, crenellations with light caps, slate on
/// towers and long banners in the owner's colour. Castle, large castle and fortress grow from a keep with a yard over a
/// curtain wall with corner towers to a bastioned fort with guns.
/// Wall pieces do not know their neighbours, and one drag gives the same rotation to both legs of an L. All 1 x 1 pieces
/// therefore fill their tile and look the same from four sides: every run, corner and junction closes by itself. The watchtower
/// stands on a bastion with the top and the merlons of the wall, so a wall runs into it from any side (DD-158).</summary>
public static partial class BuildingModels
{
    /// <summary>Walk of the stone wall (DD-158): about the eaves of a settler house, so a wall hides people but no roofs. Towers and
    /// gates are built around it.</summary>
    public const float WallTop = 1.00f;
    /// <summary>Corner merlons of a wall tile and their distance from the tile centre. Two neighbours make one wide merlon.</summary>
    private const float WallPier = 0.21f, WallPierAt = 0.5f - WallPier / 2f;

    private static void RegisterMilitary()
    {
        Add("building_watchtower", Watchtower);
        Add("building_castle", Castle);
        Add("building_large_castle", LargeCastle);
        Add("building_fortress", Fortress);
        Add("building_wall", Wall, 7);
        Add("building_gate", StoneGate);
        Add("building_city_gate", CityGate);
        Add("building_palisade", Palisade, 6);
        Add("building_wooden_gate", WoodenGate);
        Add("ruin_wall", WallRuin, 3);
        Add("ruin_palisade", PalisadeRuin, 3);
    }

    // ---------------------------------------------------------------- shared parts

    /// <summary>Curtain wall between two points, outer side to the right of the direction (front wall: from -X to +X).</summary>
    private static void Curtain(BuildingKit b, Vector2 from, Vector2 to, float height, float thick)
    {
        var d = to - from;
        var length = d.Length();
        b.At(new Vector3((from.X + to.X) / 2f, 0, (from.Y + to.Y) / 2f), -Mathf.Atan2(d.Y, d.X), () =>
        {
            b.M.Box(new Vector3(0, -BuildingKit.Sink, 0), new Vector3(length, 0.11f + BuildingKit.Sink, thick + 0.06f), S.StoneDark, S.Stone);
            b.M.Box(new Vector3(0, 0.10f, 0), new Vector3(length, height - 0.10f, thick), S.Stone, S.Cobble);
            b.M.Box(new Vector3(0, height - 0.055f, thick / 2f), new Vector3(length, 0.045f, 0.045f), S.StoneLight.On(Surface.Plain));
            var z = thick / 2f - 0.05f;
            b.Battlement(new Vector3(-length / 2f, height, z), new Vector3(length / 2f, height, z));
            var n = Mathf.RoundToInt(length / 0.62f);
            for (var i = 0; i < n; i++) b.At(new Vector3(((i + 0.5f) / n - 0.5f) * length, 0, thick / 2f), 0, () => b.Loophole(0, height * 0.42f, height * 0.28f));
        });
    }

    /// <summary>Corbelled top of a square tower with battlements; <paramref name="roof"/> &gt; 0 adds a slate hip roof
    /// on a smaller storey behind them.</summary>
    private static void Crown(BuildingKit b, Vector3 at, float sx, float sz, float roof = 0f, float storey = 0.24f, Paint? roofPaint = null)
    {
        b.M.TaperedBox(at + new Vector3(0, -0.12f, 0), new Vector2(sx, sz), new Vector2(sx + 0.14f, sz + 0.14f), 0.10f, S.StoneDark.On(Surface.Plain));
        b.M.Box(at + new Vector3(0, -0.02f, 0), new Vector3(sx + 0.15f, 0.06f, sz + 0.15f), S.StoneLight.On(Surface.Plain), S.Cobble);
        float x = sx / 2f + 0.025f, z = sz / 2f + 0.025f;
        var y = at.Y + 0.04f;
        b.Battlement(new Vector3(at.X - x - 0.05f, y, at.Z + z), new Vector3(at.X + x + 0.05f, y, at.Z + z));
        b.Battlement(new Vector3(at.X - x - 0.05f, y, at.Z - z), new Vector3(at.X + x + 0.05f, y, at.Z - z));
        b.Battlement(new Vector3(at.X + x, y, at.Z - z + 0.05f), new Vector3(at.X + x, y, at.Z + z - 0.05f));
        b.Battlement(new Vector3(at.X - x, y, at.Z - z + 0.05f), new Vector3(at.X - x, y, at.Z + z - 0.05f));
        if (roof <= 0) return;
        b.M.Box(at, new Vector3(sx * 0.72f, storey + 0.04f, sz * 0.72f), S.Stone);
        b.HipRoof(at + new Vector3(0, storey + 0.04f, 0), sx * 0.72f, sz * 0.72f, roof, roofPaint ?? S.RoofSlate, 0.08f);
    }

    /// <summary>Square tower body with a dark base and light corner stones.</summary>
    private static void TowerBody(BuildingKit b, Vector3 at, float sx, float sz, float height)
    {
        b.M.TaperedBox(at + new Vector3(0, -BuildingKit.Sink, 0), new Vector2(sx + 0.12f, sz + 0.12f), new Vector2(sx + 0.05f, sz + 0.05f), 0.20f + BuildingKit.Sink, S.StoneDark, S.Stone);
        b.M.Box(at + new Vector3(0, 0.18f, 0), new Vector3(sx, height - 0.18f, sz), S.Stone);
        for (var i = 0; i < 4; i++)
        {
            var (w, d) = i % 2 == 0 ? (sx, sz) : (sz, sx);
            b.At(at, i * Mathf.Pi / 2f, () => { for (var y = 0.20f; y < height - 0.24f; y += 0.20f) foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(s * (w / 2f - 0.055f), y, d / 2f), new Vector3(0.12f, 0.095f, 0.022f), S.StoneLight.On(Surface.Plain)); });
        }
    }

    /// <summary>Gatehouse with a vaulted passage along local Z, raised portcullis, banners beside the arch.</summary>
    private static void Gatehouse(BuildingKit b, Vector3 at, float yaw, float width, float depth, float height, float open, float roof, bool banners = true) => b.At(at, yaw, () =>
    {
        var spring = 0.40f;
        b.ArchBay(Vector3.Zero, width, height, depth, open, spring, S.Stone);
        foreach (var s in new[] { -1f, 1f })
        {
            var pier = (width - open) / 2f;
            b.M.Box(new Vector3(s * (open + pier) / 2f, -BuildingKit.Sink, 0), new Vector3(pier + 0.03f, 0.13f + BuildingKit.Sink, depth + 0.05f), S.StoneDark, S.Stone);
            if (banners) b.At(new Vector3(s * (open / 2f + pier * 0.52f), 0, depth / 2f), 0, () => b.Banner(0, height - 0.16f, Mathf.Min(0.15f, pier * 0.6f), height * 0.40f));
        }
        b.At(new Vector3(0, 0, depth / 2f - 0.07f), 0, () => b.Portcullis(open, spring + open / 2f, spring + 0.02f));
        Crown(b, new Vector3(0, height, 0), width, depth, roof, 0.20f);
    });

    /// <summary>Flat-topped earthwork with battered stone walls over a convex outline (counter-clockwise or clockwise).</summary>
    private static void Bulwark(BuildingKit b, Vector2[] outline, float height, float batter, Paint top)
    {
        var c = Vector2.Zero;
        foreach (var p in outline) c += p / outline.Length;
        Vector3 At(int i, float y, float inset)
        {
            var p = outline[i % outline.Length];
            p -= (p - c).Normalized() * inset;
            return new Vector3(p.X, y, p.Y);
        }
        var core = new Vector3(c.X, height / 2f, c.Y);
        for (var i = 0; i < outline.Length; i++)
        {
            b.M.Quad(At(i, -BuildingKit.Sink, 0), At(i + 1, -BuildingKit.Sink, 0), At(i + 1, 0.16f, 0.01f), At(i, 0.16f, 0.01f), S.StoneDark, core);
            b.M.Quad(At(i, 0.16f, 0.03f), At(i + 1, 0.16f, 0.03f), At(i + 1, height, batter), At(i, height, batter), S.Stone, core);
            b.M.Quad(At(i, 0.16f, 0.01f), At(i + 1, 0.16f, 0.01f), At(i + 1, 0.16f, 0.03f), At(i, 0.16f, 0.03f), S.Stone, core);
            b.M.QuadFacing(At(i, height, batter), At(i + 1, height, batter), new Vector3(c.X, height, c.Y), new Vector3(c.X, height, c.Y), top, Vector3.Up);
        }
    }

    /// <summary>Thick breastwork with gun embrasures along the top edge of a bastion.</summary>
    private static void Breastwork(BuildingKit b, Vector2 from, Vector2 to, float y, int guns)
    {
        var d = to - from;
        var length = d.Length();
        b.At(new Vector3((from.X + to.X) / 2f, y, (from.Y + to.Y) / 2f), -Mathf.Atan2(d.Y, d.X), () =>
        {
            b.M.Box(new Vector3(0, -0.02f, 0), new Vector3(length, 0.08f, 0.15f), S.Stone.On(Surface.Plain));
            const float gap = 0.16f;
            var part = (length - guns * gap) / (guns + 1);
            for (var i = 0; i <= guns; i++) b.Merlon(new Vector3(-length / 2f + part / 2f + i * (part + gap), 0, 0), part, 0.15f, 0.20f);
        });
    }

    private static void GunOn(BuildingKit b, float x, float y, float z, float yaw, float size = 0.9f) => b.At(new Vector3(x, y, z), yaw, () => b.Cannon(0, 0, 0, size));

    // ---------------------------------------------------------------- watchtower

    /// <summary>Round gun tower on a bastion that fills its four tiles like a wall (DD-158). The bastion carries the wall's walk and
    /// merlons, so a wall may join on any tile of any side, and a tower alone still looks finished.</summary>
    private static void Watchtower(BuildingKit b)
    {
        const float r = 0.56f, high = 2.12f, h = high - WallTop;
        Rampart(b, 2, 2);
        for (var i = 0; i < 4; i++)
        {
            var front = i == 0;
            b.At(Vector3.Zero, i * Mathf.Pi / 2f, () => b.At(new Vector3(0, 0, 0.967f), 0, () =>
            {
                if (front) b.At(new Vector3(-0.5f, 0, -0.015f), 0, () => b.Door(0, 0.25f, 0.46f, null, 0.02f, false));
                else b.Loophole(-0.5f, 0.44f, 0.24f);
                b.Loophole(0.5f, 0.44f, 0.24f);
            }));
        }
        // The tower proper rises from the walk, with a door to it.
        var at = new Vector3(0, WallTop - 0.02f, 0);
        b.RoundTower(at, r, h, 0f, null, 14, 8);
        void OnTower(float yaw, Action build) => b.At(at + new Basis(Vector3.Up, yaw) * new Vector3(0, 0, r * 0.985f), yaw, build);
        for (var i = 0; i < 4; i++)
        {
            var side = i;
            OnTower(i * Mathf.Pi / 2f, () => { b.Banner(0, h - 0.17f, 0.20f, 0.46f); if (side == 2) b.Loophole(0, 0.18f, 0.20f); });
            OnTower((i + 0.5f) * Mathf.Pi / 2f, () => { if (side == 0) b.Door(0, 0.20f, 0.36f, null, 0.02f, false); b.Loophole(0, 0.68f, 0.20f); });
        }
        // Gun platform: two guns between the merlons and a lookout with a slate cap.
        var deck = at.Y + h + 0.04f;
        GunOn(b, at.X + 0.27f, deck, at.Z - 0.10f, -0.27f, 0.88f);
        GunOn(b, at.X - 0.10f, deck, at.Z + 0.27f, -Mathf.Pi / 2f + 0.27f, 0.88f);
        var look = new Vector3(-0.27f, deck, -0.27f);
        b.M.Cylinder(look, 0.23f, 0.50f, S.Stone, 10);
        foreach (var a in new[] { 0f, 0.25f, 0.5f, 1f, 1.5f }) b.At(look + new Basis(Vector3.Up, Mathf.Pi * a) * new Vector3(0, 0, 0.222f), Mathf.Pi * a, () => b.Loophole(0, 0.22f, 0.15f));
        b.Spire(look + new Vector3(0, 0.50f, 0), 0.31f, 0.52f, S.RoofSlate, 10, false);
        b.Flag(look + new Vector3(0, 0.98f, 0), 0.46f, 0.36f);
        // Powder and shot on the walk, in the corners where nobody passes.
        b.CannonBalls(0.67f, -0.67f, 0.85f, WallTop);
        b.Barrel(-0.67f, 0.67f, 0.85f, WallTop);
        b.Barrel(-0.67f, -0.66f, 0.80f, WallTop);
    }

    // ---------------------------------------------------------------- castles

    private static void Castle(BuildingKit b)
    {
        // One strong keep with a stair turret, a low wall around the drill yard.
        var keep = new Vector3(-0.56f, 0, -0.58f);
        const float sx = 1.34f, sz = 1.28f, h = 1.42f;
        TowerBody(b, keep, sx, sz, h);
        Crown(b, keep + new Vector3(0, h, 0), sx, sz, 0.56f, 0.26f);
        b.On(keep, sx, sz, Side.Front, () =>
        {
            b.Door(-0.20f, 0.26f, 0.42f, null, 0.10f);
            b.ArchWindow(-0.20f, 0.74f, 0.15f, 0.24f);
            b.Banner(-0.47f, 1.24f, 0.20f, 0.56f);
            b.Banner(0.10f, 1.24f, 0.20f, 0.56f);
            b.Lantern(0.03f, 0.40f);
        });
        b.On(keep, sx, sz, Side.Right, () => { b.ArchWindow(0.05f, 0.74f, 0.15f, 0.24f); b.ArchWindow(0.40f, 0.74f, 0.15f, 0.24f); b.Loophole(0.22f, 0.36f); });
        foreach (var side in new[] { Side.Back, Side.Left }) b.On(keep, sx, sz, side, () => { foreach (var x in new[] { -0.32f, 0.32f }) { b.ArchWindow(x, 0.74f, 0.15f, 0.24f); b.Loophole(x, 0.36f); } });
        b.RoundTower(new Vector3(0.11f, 0, 0.06f), 0.25f, 1.76f, 0.56f, null, 10, 6);
        b.Flag(new Vector3(keep.X, h + 0.80f, keep.Z), 0.66f, 0.44f, 0f, Vector3.Left);
        // Yard wall with a small gatehouse.
        const float wall = 0.40f, edge = 1.33f, thick = 0.18f;
        Curtain(b, new Vector2(-edge, edge), new Vector2(0.28f, edge), wall, thick);
        Curtain(b, new Vector2(0.90f, edge), new Vector2(edge, edge), wall, thick);
        Curtain(b, new Vector2(edge, edge), new Vector2(edge, -edge), wall, thick);
        Curtain(b, new Vector2(edge, -edge), new Vector2(0.10f, -edge), wall, thick);
        Curtain(b, new Vector2(-edge, 0.02f), new Vector2(-edge, edge), wall, thick);
        foreach (var (x, z) in new[] { (-edge, edge), (edge, edge), (edge, -edge) })
        {
            b.M.Box(new Vector3(x, -BuildingKit.Sink, z), new Vector3(0.28f, wall + 0.12f + BuildingKit.Sink, 0.28f), S.StoneDark);
            b.M.Box(new Vector3(x, wall + 0.12f, z), new Vector3(0.31f, 0.05f, 0.31f), S.StoneLight.On(Surface.Plain));
            b.M.Pyramid(new Vector3(x, wall + 0.17f, z), 0.26f, 0.26f, 0.16f, S.StoneLight.On(Surface.Plain).Darkened(0.05f));
        }
        Gatehouse(b, new Vector3(0.59f, 0, edge - 0.07f), 0, 0.68f, 0.30f, 0.80f, 0.36f, 0f);
        // Training and healing.
        b.StrawDummy(-0.92f, 0.62f, 0.5f);
        b.StrawDummy(-0.48f, 0.76f, 0.7f);
        b.WeaponRack(-0.02f, 0.66f, 0.4f, 0.46f);
        b.ArcheryTarget(1.02f, 0.62f, -0.5f, 0.95f);
        b.Tent(0.74f, -0.68f, 0.35f, 0.60f, 0.66f, 0.50f, true);
        b.Barrel(1.10f, -0.08f, 0.95f);
        b.Hay(0.52f, 0.10f, 0.62f);
    }

    private static void LargeCastle(BuildingKit b)
    {
        const float edge = 1.56f, wall = 0.56f, thick = 0.26f;
        // Curtain wall and four corner towers.
        Curtain(b, new Vector2(-edge, edge), new Vector2(0.10f, edge), wall, thick);
        Curtain(b, new Vector2(0.98f, edge), new Vector2(edge, edge), wall, thick);
        Curtain(b, new Vector2(edge, edge), new Vector2(edge, -edge), wall, thick);
        Curtain(b, new Vector2(edge, -edge), new Vector2(-edge, -edge), wall, thick);
        Curtain(b, new Vector2(-edge, -edge), new Vector2(-edge, edge), wall, thick);
        foreach (var (x, z, h) in new[] { (-edge, edge, 1.00f), (edge, edge, 0.90f), (edge, -edge, 1.12f), (-edge, -edge, 1.22f) })
        {
            b.RoundTower(new Vector3(x, 0, z), 0.34f, h, 0.56f, null, 12, 7);
            foreach (var a in new[] { 0f, 0.5f, 1f, 1.5f }) b.At(new Vector3(x, 0, z) + new Basis(Vector3.Up, Mathf.Pi * a) * new Vector3(0, 0, 0.335f), Mathf.Pi * a, () => b.Loophole(0, h * 0.62f, 0.18f));
        }
        Gatehouse(b, new Vector3(0.54f, 0, edge - 0.03f), 0, 0.92f, 0.46f, 1.02f, 0.46f, 0.36f);
        // Keep: two stages, timber hoarding below the slate roof.
        var keep = new Vector3(-0.52f, 0, -0.60f);
        const float sx = 1.42f, sz = 1.26f, high = 1.62f;
        TowerBody(b, keep, sx, sz, high);
        Hoarding(b, keep + new Vector3(0, high, 0), sx, sz, 0.40f, 0.64f);
        b.On(keep, sx, sz, Side.Front, () =>
        {
            b.Door(0.02f, 0.28f, 0.44f, null, 0.12f);
            foreach (var x in new[] { -0.44f, 0.46f }) b.ArchWindow(x, 0.62f, 0.16f, 0.28f);
            b.Banner(-0.20f, 1.42f, 0.22f, 0.60f);
            b.Banner(0.22f, 1.42f, 0.22f, 0.60f);
        });
        b.On(keep, sx, sz, Side.Right, () => { b.Banner(0, 1.42f, 0.22f, 0.60f); foreach (var x in new[] { -0.36f, 0.36f }) { b.ArchWindow(x, 0.92f, 0.16f, 0.28f); b.Loophole(x, 0.42f); } });
        foreach (var side in new[] { Side.Back, Side.Left }) b.On(keep, sx, sz, side, () => { foreach (var x in new[] { -0.36f, 0.36f }) { b.ArchWindow(x, 0.92f, 0.16f, 0.28f); b.Loophole(x, 0.42f); } });
        b.Flag(new Vector3(keep.X, high + 1.02f, keep.Z), 0.72f, 0.50f, 0f, Vector3.Left);
        // Barracks against the back wall.
        var hall = b.AddHouse(new Vector3(0.76f, 0, -1.00f), 1.02f, 0.62f, 0.50f, 0.48f, S.Stone, S.RoofBrown, true, S.Timbered);
        b.On(hall, Side.Front, () => { b.CornerPosts(hall.Sx, 0.10f, 0.40f); b.Door(-0.26f); b.Window(0.06f, 0.22f); b.Window(0.34f, 0.22f); });
        b.On(hall, Side.Right, () => b.Window(0, 0.22f));
        b.Chimney(hall, 0.28f, 0.12f, 0.14f, S.StoneDark);
        // Drill yard.
        b.Tent(1.02f, 0.02f, -0.35f, 0.62f, 0.74f, 0.52f, true);
        b.StrawDummy(-0.98f, 0.52f, 0.5f);
        b.StrawDummy(-0.60f, 0.70f, 0.6f);
        b.StrawDummy(-0.22f, 0.88f, 0.7f);
        b.WeaponRack(0.20f, 0.42f, 0.5f, 0.52f);
        b.ArcheryTarget(1.10f, 0.86f, -0.6f);
        b.Barrel(-1.10f, 1.02f);
        b.Barrel(-0.92f, 1.12f, 0.95f);
        b.Hay(-1.16f, 0.16f, 0.62f);
    }

    /// <summary>Overhanging timber gallery with a slate hip roof on top of a square tower.</summary>
    private static void Hoarding(BuildingKit b, Vector3 at, float sx, float sz, float height, float roof)
    {
        const float jut = 0.11f;
        for (var i = 0; i < 4; i++)
        {
            var (w, d) = i % 2 == 0 ? (sx, sz) : (sz, sx);
            b.At(at, i * Mathf.Pi / 2f, () =>
            {
                var n = Mathf.RoundToInt(w / 0.26f);
                for (var k = 0; k <= n; k++) b.Strut(new Vector3((k / (float)n - 0.5f) * (w - 0.06f), -0.19f, d / 2f - 0.02f), new Vector3((k / (float)n - 0.5f) * (w - 0.06f), -0.01f, d / 2f + jut - 0.02f), 0.045f, S.TimberFrame);
                for (var k = 0; k < n; k++) b.M.Box(new Vector3(((k + 0.5f) / n - 0.5f) * w, height * 0.42f, d / 2f + jut), new Vector3(0.075f, height * 0.34f, 0.022f), S.Char.On(Surface.Plain));
            });
        }
        b.M.Box(at + new Vector3(0, -0.03f, 0), new Vector3(sx + jut * 2 + 0.05f, 0.055f, sz + jut * 2 + 0.05f), S.TimberFrame);
        b.M.Box(at + new Vector3(0, 0.02f, 0), new Vector3(sx + jut * 2, height - 0.02f, sz + jut * 2), S.WoodLight.Darkened(0.10f));
        b.HipRoof(at + new Vector3(0, height, 0), sx + jut * 2, sz + jut * 2, roof, S.RoofSlate, 0.05f);
    }

    private static void Fortress(BuildingKit b)
    {
        // Low, thick walls and four pointed bastions with guns around an inner court.
        const float high = 0.66f, line = 1.46f, thick = 0.50f;
        foreach (var (sx, sz) in new[] { (1f, 1f), (1f, -1f), (-1f, 1f), (-1f, -1f) })
        {
            Vector2[] outline = [new(sx * 1.02f, sz * 1.02f), new(sx * 0.94f, sz * 2.12f), new(sx * 2.44f, sz * 2.44f), new(sx * 2.12f, sz * 0.94f)];
            Bulwark(b, outline, high + 0.06f, 0.09f, S.Cobble);
            // Breastworks follow the two outer faces.
            Vector2 tip = new(sx * 2.27f, sz * 2.27f), front = new(sx * 1.04f, sz * 2.00f), side = new(sx * 2.00f, sz * 1.04f);
            if (sx * sz > 0) { Breastwork(b, front, tip, high + 0.06f, 2); Breastwork(b, tip, side, high + 0.06f, 2); }
            else { Breastwork(b, tip, front, high + 0.06f, 2); Breastwork(b, side, tip, high + 0.06f, 2); }
            var yawZ = sz > 0 ? -Mathf.Pi / 2f : Mathf.Pi / 2f;
            var yawX = sx > 0 ? 0f : Mathf.Pi;
            GunOn(b, sx * 1.46f, high + 0.06f, sz * 1.90f, yawZ + sx * sz * 0.21f, 0.92f);
            GunOn(b, sx * 1.90f, high + 0.06f, sz * 1.46f, yawX - sx * sz * 0.21f, 0.92f);
            if (sx + sz >= 0) b.CannonBalls(sx * 1.52f, sz * 1.44f, 0.9f, high + 0.06f);
        }
        Curtain(b, new Vector2(-1.04f, line), new Vector2(-0.30f, line), high, thick);
        Curtain(b, new Vector2(0.86f, line), new Vector2(1.04f, line), high, thick);
        Curtain(b, new Vector2(line, 1.04f), new Vector2(line, -1.04f), high, thick);
        Curtain(b, new Vector2(1.04f, -line), new Vector2(-1.04f, -line), high, thick);
        Curtain(b, new Vector2(-line, -1.04f), new Vector2(-line, 1.04f), high, thick);
        Gatehouse(b, new Vector3(0.28f, 0, line + 0.05f), 0, 1.20f, 0.66f, 1.14f, 0.54f, 0.46f);
        foreach (var s in new[] { -1f, 1f }) b.LampPost(0.28f + s * 0.46f, 2.02f, 0.50f);
        // Donjon.
        var keep = new Vector3(-0.60f, 0, -0.62f);
        const float w = 1.12f, h = 2.05f;
        TowerBody(b, keep, w, w, h);
        Crown(b, keep + new Vector3(0, h, 0), w, w, 0.66f, 0.32f);
        for (var i = 0; i < 4; i++)
        {
            var n = i;
            b.On(keep, w, w, (Side)i, () =>
            {
                if (n < 2) { b.Banner(-0.27f, 1.86f, 0.22f, 0.70f); b.Banner(0.27f, 1.86f, 0.22f, 0.70f); b.ArchWindow(0, 1.36f, 0.17f, 0.30f); }
                else foreach (var x in new[] { -0.26f, 0.26f }) b.ArchWindow(x, 1.36f, 0.16f, 0.28f);
                b.ArchWindow(0, 0.78f, 0.17f, 0.28f);
                if (n == 0) b.Door(0, 0.28f, 0.44f, null, 0.12f);
            });
        }
        b.Flag(new Vector3(keep.X, h + 0.96f, keep.Z), 0.86f, 0.62f, 0f, Vector3.Left);
        // Barracks and armoury.
        var hall = b.AddHouse(new Vector3(0.62f, 0, -0.80f), 1.10f, 0.66f, 0.62f, 0.54f, S.PlasterWarm, S.RoofBrown, true, S.Timbered);
        b.On(hall, Side.Front, () => { b.CornerPosts(hall.Sx, 0.10f, 0.52f); b.Door(-0.28f); b.Window(0.04f, 0.24f, 0.17f, 0.21f, S.ShutterRed); b.Window(0.36f, 0.24f, 0.17f, 0.21f, S.ShutterRed); });
        b.On(hall, Side.Right, () => b.Window(0, 0.24f, 0.17f, 0.21f, S.ShutterRed));
        b.Dormer(hall, Side.Front, -0.24f, 0.26f, 0.34f, S.PlasterWarm);
        b.Dormer(hall, Side.Front, 0.24f, 0.26f, 0.34f, S.PlasterWarm);
        b.Chimney(hall, 0.40f, -0.12f, 0.15f, S.StoneDark);
        // Court.
        b.Tent(0.92f, 0.12f, -0.30f, 0.60f, 0.72f, 0.52f, true);
        b.StrawDummy(-0.92f, 0.34f, 0.5f);
        b.StrawDummy(-0.52f, 0.46f, 0.6f);
        b.StrawDummy(-0.12f, 0.34f, 0.7f);
        b.WeaponRack(0.34f, 0.10f, 0.45f, 0.52f);
        b.ArcheryTarget(-0.88f, 0.86f, 0.8f);
        b.Barrel(-0.42f, 0.92f);
        b.Barrel(-0.24f, 0.98f, 0.95f);
    }

    // ---------------------------------------------------------------- walls and gates

    /// <summary>Solid masonry over a rectangle of tiles: dark foot, buttresses, a light course below the walk and merlons in the corners
    /// of every tile along the edge. Walls, the tower's bastion and the flanks of the city gate share it, so their feet, courses, walks and
    /// merlons meet.</summary>
    private static void Rampart(BuildingKit b, int tilesX, int tilesZ)
    {
        const float foot = 0.14f, course = 0.055f;
        float halfX = tilesX / 2f, halfZ = tilesZ / 2f;
        b.M.Box(new Vector3(0, -BuildingKit.Sink, 0), new Vector3(tilesX, foot + BuildingKit.Sink, tilesZ), S.StoneDark, S.Stone);
        b.M.Box(new Vector3(0, foot, 0), new Vector3(tilesX - 0.07f, WallTop - foot - course, tilesZ - 0.07f), S.Stone);
        b.M.Box(new Vector3(0, WallTop - course, 0), new Vector3(tilesX, course, tilesZ), S.StoneLight.On(Surface.Plain), S.Cobble);
        for (var tz = 0; tz < tilesZ; tz++)
        for (var tx = 0; tx < tilesX; tx++)
            foreach (var sx in new[] { -1f, 1f })
            foreach (var sz in new[] { -1f, 1f })
            {
                float x = tx + 0.5f - halfX + sx * WallPierAt, z = tz + 0.5f - halfZ + sz * WallPierAt;
                if (Mathf.Abs(x) < halfX - WallPier && Mathf.Abs(z) < halfZ - WallPier) continue; // inside a bastion
                b.M.Box(new Vector3(x, foot, z), new Vector3(WallPier, WallTop - foot - course, WallPier), S.Stone.Darkened(0.03f));
                WallMerlon(b, x, z);
            }
    }

    private static void WallMerlon(BuildingKit b, float x, float z)
    {
        b.M.Box(new Vector3(x, WallTop, z), new Vector3(WallPier, 0.18f, WallPier), S.Stone.On(Surface.Plain));
        b.M.Box(new Vector3(x, WallTop + 0.18f, z), new Vector3(WallPier, 0.035f, WallPier), S.StoneLight.On(Surface.Plain));
    }

    /// <summary>Stone wall that fills its tile. Piers with merlons stand in the four corners, so two neighbours make one
    /// wide merlon and the walk on top stays open in every direction.</summary>
    private static void Wall(BuildingKit b)
    {
        Rampart(b, 1, 1);
        for (var i = 0; i < 4; i++) b.At(new Vector3(0, 0, 0), i * Mathf.Pi / 2f, () => b.At(new Vector3(0, 0, 0.468f), 0, () => b.Loophole(0, 0.44f, 0.24f)));
        // Small differences along a run: pennant, shot, moss, a bucket.
        switch (b.Variant)
        {
            case 1:
                b.Flag(new Vector3(0, WallTop, 0), 0.56f, 0.32f);
                break;
            case 2:
                b.CannonBalls(0.02f, -0.04f, 0.8f, WallTop);
                break;
            case 3:
                b.Barrel(0.05f, 0.03f, 0.85f, WallTop);
                break;
        }
    }

    /// <summary>DD-159 breach in a wall or stone gate: stumps of masonry in the corners, rubble no higher than a knee between them, so
    /// that units walk through in every direction.</summary>
    private static void WallRuin(BuildingKit b)
    {
        float R(int i, int k) => TerrainHeights.Hash01(i * 7 + b.Variant * 31, k * 13 + b.W, 83);
        b.M.Box(new Vector3(0, -BuildingKit.Sink, 0), new Vector3(b.W - 0.02f, 0.035f + BuildingKit.Sink, b.H - 0.02f), S.StoneDark, S.Stone.Darkened(0.14f));
        var n = 0;
        foreach (var sx in new[] { -1f, 1f })
        foreach (var sz in new[] { -1f, 1f })
        {
            n++;
            // Broken courses, every one shorter than the one below.
            float w = 0.24f, y = 0.03f, high = 0.10f + 0.34f * R(n, 1);
            for (var row = 0; y < high; row++, w -= 0.045f)
            {
                var size = new Vector3(w, 0.105f, w * (0.80f + 0.2f * R(n + row, 2)));
                b.M.Box(new Vector3(sx * (b.W / 2f - 0.02f - size.X / 2f), y, sz * (b.H / 2f - 0.02f - size.Z / 2f)), size, S.Stone.Darkened(0.10f * R(n + row, 3)), S.StoneLight.On(Surface.Plain).Darkened(0.12f));
                y += 0.10f;
            }
        }
        for (var tz = 0; tz < b.H; tz++)
        for (var tx = 0; tx < b.W; tx++)
        {
            float cx = tx + 0.5f - b.W / 2f, cz = tz + 0.5f - b.H / 2f;
            var k = tx * 23 + tz * 47;
            // Mortar and earth between the blocks hide the even foot of the wall.
            for (var i = 0; i < 4; i++)
                b.M.Lump(new Vector3(cx + (R(k + i, 9) - 0.5f) * 0.46f, 0.02f, cz + (R(k + i, 10) - 0.5f) * 0.46f), new Vector3(0.20f + 0.05f * R(k + i, 11), 0.045f + 0.02f * R(k + i, 12), 0.18f + 0.05f * R(k + i, 13)), S.StoneDark.On(Surface.Rock).Lightened(0.10f), 1, 0.12f, k + i);
            for (var i = 0; i < 19; i++)
            {
                float x = cx + (R(k + i, 4) - 0.5f) * 0.72f, z = cz + (R(k + i, 5) - 0.5f) * 0.72f, s = 0.040f + 0.060f * R(k + i, 6);
                var paint = S.Stone.On(Surface.Plain).Darkened(0.16f * R(k + i, 7));
                if (i % 3 == 0) b.M.Stone(new Vector3(x, 0.05f + s * 0.3f, z), new Vector3(s * 1.2f, s, s), paint, k + i);
                else b.At(new Vector3(x, 0.035f, z), R(k + i, 8) * 3.1f, () => b.M.Box(Vector3.Zero, new Vector3(s * 2f, s * 1.1f, s * 1.4f), paint, paint.Lightened(0.08f)));
            }
        }
    }

    /// <summary>DD-159 breach in a palisade or wooden gate: splintered stumps of the stakes along the edge and fallen logs.</summary>
    private static void PalisadeRuin(BuildingKit b)
    {
        float R(int i, int k) => TerrainHeights.Hash01(i * 7 + b.Variant * 31, k * 13, 89);
        const float r = 0.0715f, line = 0.5f - r;
        b.M.Box(new Vector3(0, -BuildingKit.Sink, 0), new Vector3(0.84f, 0.02f + BuildingKit.Sink, 0.84f), S.WoodDark, S.WoodDark.Darkened(0.12f));
        for (var i = 0; i < 4; i++)
        for (var k = -3; k < 3; k++)
        {
            var along = k * line / 3f;
            var (x, z) = i switch { 0 => (along, line), 1 => (line, -along), 2 => (-along, -line), _ => (-line, along) };
            var id = i * 6 + k + 3;
            // Stumps stand higher in the corners, in the middle of a side one steps over them.
            var top = Mathf.Abs(k) >= 2 ? 0.10f + 0.30f * R(id, 1) : 0.03f + 0.04f * R(id, 1);
            b.M.Cylinder(new Vector3(x, -BuildingKit.Sink, z), r * 0.98f, top + BuildingKit.Sink, S.Wood.Darkened(0.10f * R(id, 2)), 6, r * 0.90f, S.WoodLight);
            if (top > 0.15f) b.M.Cylinder(new Vector3(x + 0.02f * (R(id, 3) - 0.5f), top, z), r * 0.55f, 0.08f, S.WoodLight.Darkened(0.06f), 5, 0f);
        }
        for (var i = 0; i < 4; i++)
        {
            var yaw = R(i, 4) * 3.1f;
            b.At(new Vector3((R(i, 5) - 0.5f) * 0.30f, 0.055f + 0.022f * i, (R(i, 6) - 0.5f) * 0.30f), yaw, () =>
                b.M.LogX(Vector3.Zero, 0.048f, 0.40f + 0.16f * R(i, 7), S.Wood.Darkened(0.14f * R(i, 8)), 6));
        }
    }

    /// <summary>Gate tower with an arch on all four sides: whichever two the wall covers, the other two are the way through.</summary>
    private static void StoneGate(BuildingKit b)
    {
        const float h = 1.38f, open = 0.50f;
        for (var i = 0; i < 4; i++)
            b.At(Vector3.Zero, i * Mathf.Pi / 2f, () => b.At(new Vector3(0, 0, 0.41f), 0, () =>
            {
                b.ArchBay(Vector3.Zero, 0.96f, h, 0.10f, open, 0.52f, S.Stone, 6, 0.045f);
                b.Portcullis(open, 0.76f, 0.57f, -0.02f);
            }));
        const float pier = 0.23f, at = 0.5f - pier / 2f;
        foreach (var x in new[] { -at, at })
        foreach (var z in new[] { -at, at })
        {
            b.M.Box(new Vector3(x, -BuildingKit.Sink, z), new Vector3(pier, 0.12f + BuildingKit.Sink, pier), S.StoneDark, S.Stone);
            b.M.Box(new Vector3(x, 0.12f, z), new Vector3(pier - 0.01f, h - 0.12f, pier - 0.01f), S.Stone.Darkened(0.03f));
        }
        b.M.Box(new Vector3(0, h - 0.26f, 0), new Vector3(0.80f, 0.05f, 0.80f), S.WoodDark);
        b.M.Box(new Vector3(0, h - 0.02f, 0), new Vector3(1f, 0.06f, 1f), S.StoneLight.On(Surface.Plain), S.Cobble);
        foreach (var x in new[] { -at, at })
        foreach (var z in new[] { -at, at }) b.Merlon(new Vector3(x * 1.02f, h + 0.04f, z * 1.02f), 0.19f, 0.19f, 0.17f);
        b.M.Box(new Vector3(0, h + 0.02f, 0), new Vector3(0.60f, 0.22f, 0.60f), S.Stone);
        b.HipRoof(new Vector3(0, h + 0.24f, 0), 0.60f, 0.60f, 0.44f, S.RoofSlate, 0.07f);
        b.Flag(new Vector3(0, h + 0.64f, 0), 0.46f, 0.34f);
    }

    /// <summary>Opening of the city gate, height of its imposts and half the depth of its gatehouse. The leaves hang in the same arch.</summary>
    private const float CityOpen = 0.80f, CitySpring = 0.65f, CityHalf = 0.74f;

    /// <summary>DD-161 town gate, 3 x 2: the road runs along Z exactly through the middle tile. Both flanks are pieces of the wall two tiles
    /// deep, so a wall joins them on every outer side; the gatehouse stands between them with two towers beside the arch.</summary>
    private static void CityGate(BuildingKit b)
    {
        const float h = 1.52f, body = 1.24f;
        foreach (var s in new[] { -1f, 1f }) b.At(new Vector3(s, 0, 0), 0, () => Rampart(b, 1, 2));

        // Gatehouse over the road, deep enough for a vault.
        b.ArchBay(Vector3.Zero, body, h, CityHalf * 2f, CityOpen, CitySpring, S.Stone, 8, 0.06f);
        foreach (var s in new[] { -1f, 1f })
            b.M.Box(new Vector3(s * 0.47f, -BuildingKit.Sink, 0), new Vector3(0.13f, 0.14f + BuildingKit.Sink, CityHalf * 2f + 0.05f), S.StoneDark, S.Stone);
        foreach (var z in new[] { CityHalf - 0.10f, 0.10f - CityHalf }) b.At(new Vector3(0, 0, z), 0, () => b.Portcullis(CityOpen, 1.02f, 0.80f));
        b.M.Box(new Vector3(0, h - 0.05f, 0), new Vector3(body + 0.09f, 0.075f, CityHalf * 2f + 0.09f), S.StoneLight.On(Surface.Plain), S.Cobble);

        // Guard room with a steep slate roof, reached from the walk on both sides.
        var hall = new Vector3(0, h + 0.025f, 0);
        const float hallX = 1.16f, hallZ = 1.24f, hallH = 0.42f;
        b.M.Box(hall, new Vector3(hallX, hallH, hallZ), S.Timbered);
        b.GableRoof(hall + new Vector3(0, hallH, 0), hallX, hallZ, 0.66f, S.RoofSlate, S.Timbered);
        foreach (var side in new[] { Side.Front, Side.Back }) b.On(hall, hallX, hallZ, side, () => b.Windows(3, 0.98f, 0.12f, 0.15f, 0.20f));
        foreach (var side in new[] { Side.Left, Side.Right })
        {
            b.On(new Vector3(0, WallTop, 0), body, CityHalf * 2f, side, () => { b.Door(0, 0.19f, 0.34f, S.Wood, 0.01f, false); b.Loophole(0.42f, 0.12f, 0.20f); b.Loophole(-0.42f, 0.12f, 0.20f); });
            b.On(hall, hallX, hallZ, side, () => b.Window(0, 0.14f, 0.15f, 0.20f));
        }

        // Towers beside the road towards the field, buttresses with banners towards the town.
        foreach (var s in new[] { -1f, 1f })
        {
            var tower = new Vector3(s * 0.83f, 0, 0.60f);
            b.RoundTower(tower, 0.29f, 2.02f, 0.62f, null, 12, 7);
            b.At(tower + new Vector3(0, 0, 0.29f), 0, () => { b.Banner(0, 1.74f, 0.18f, 0.58f); b.Loophole(0, 0.46f, 0.24f); });
            b.At(tower + new Vector3(s * 0.29f, 0, 0), s * Mathf.Pi / 2f, () => b.Loophole(0, 1.40f, 0.20f));
            b.At(new Vector3(s * 0.60f, 0, -CityHalf), Mathf.Pi, () => b.Banner(0, 1.44f, 0.16f, 0.46f));
            b.At(new Vector3(s, 0, -0.968f), Mathf.Pi, () => b.Loophole(0, 0.44f, 0.24f));
            b.At(new Vector3(s * 1.468f, 0, -0.5f), s * Mathf.Pi / 2f, () => b.Loophole(0, 0.44f, 0.24f));
            b.At(new Vector3(s * 1.468f, 0, 0.5f), s * Mathf.Pi / 2f, () => b.Loophole(0, 0.44f, 0.24f));
        }
        b.CannonBalls(1.08f, -0.42f, 0.8f, WallTop);
        b.Barrel(-1.10f, -0.50f, 0.85f, WallTop);
        b.Barrel(-1.00f, -0.32f, 0.75f, WallTop);
        b.Flag(new Vector3(0, h + hallH + 0.64f, 0), 0.54f, 0.42f);
    }

    /// <summary>Timber rampart that fills its tile: tall stakes at the corners, short ones between them, planks on top.</summary>
    private static void Palisade(BuildingKit b)
    {
        const float walk = 0.62f, r = 0.0715f, line = 0.5f - r;
        b.M.Box(new Vector3(0, -BuildingKit.Sink, 0), new Vector3(0.84f, walk + BuildingKit.Sink - 0.01f, 0.84f), S.WoodDark);
        b.M.Box(new Vector3(0, walk - 0.02f, 0), new Vector3(0.80f, 0.035f, 0.80f), S.WoodLight.Darkened(0.05f));
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Box(new Vector3(s * 0.45f, walk - 0.02f, 0), new Vector3(0.10f, 0.035f, 0.40f), S.WoodLight.Darkened(0.05f));
            b.M.Box(new Vector3(0, walk - 0.02f, s * 0.45f), new Vector3(0.40f, 0.035f, 0.10f), S.WoodLight.Darkened(0.05f));
        }
        for (var i = 0; i < 4; i++)
        for (var k = -3; k < 3; k++)
        {
            // The last log of each side is the first of the next one.
            var along = k * line / 3f;
            var (x, z) = i switch { 0 => (along, line), 1 => (line, -along), 2 => (-along, -line), _ => (-line, along) };
            var tall = Mathf.Abs(k) >= 2;
            var rnd = TerrainHeights.Hash01(i * 7 + k, b.Variant, 17);
            var top = tall ? 0.88f + 0.10f * rnd : walk - 0.03f;
            var wood = S.Wood.Lightened(0.10f * TerrainHeights.Hash01(k, i, 5 + b.Variant));
            b.M.Cylinder(new Vector3(x, -BuildingKit.Sink, z), r, top + BuildingKit.Sink, wood, 6, r * (tall ? 0.96f : 1f), S.WoodLight);
            if (tall) b.M.Cylinder(new Vector3(x, top, z), r * 0.96f, 0.13f, S.WoodLight, 6, 0f);
        }
        if (b.Variant == 1) b.Flag(new Vector3(0, walk, 0), 0.60f, 0.30f);
        if (b.Variant == 2) b.Barrel(0.02f, 0, 0.85f, walk + 0.01f);
    }

    /// <summary>Timber gate tower, open to four sides like <see cref="StoneGate"/>.</summary>
    private static void WoodenGate(BuildingKit b)
    {
        const float h = 1.02f, lintel = 0.72f, r = 0.075f, line = 0.5f - r;
        foreach (var x in new[] { -1f, 1f })
        foreach (var z in new[] { -1f, 1f })
        {
            foreach (var (dx, dz) in new[] { (0f, 0f), (-0.15f, 0f), (0f, -0.15f) })
                b.M.Cylinder(new Vector3(x * (line + dx), -BuildingKit.Sink, z * (line + dz)), r, h + BuildingKit.Sink, S.Wood.Lightened(dx == 0 ? 0.05f : 0f), 6);
        }
        for (var i = 0; i < 4; i++)
            b.At(Vector3.Zero, i * Mathf.Pi / 2f, () => b.At(new Vector3(0, 0, line), 0, () =>
            {
                b.M.Box(new Vector3(0, h - 0.07f, 0), new Vector3(0.98f, 0.10f, 0.12f), S.TimberFrame);
                // Boarded up between the passage and the platform.
                b.M.Box(new Vector3(0, lintel, 0), new Vector3(0.60f, 0.08f, 0.11f), S.TimberFrame);
                for (var k = -2; k <= 2; k++) b.M.Box(new Vector3(k * 0.10f, lintel + 0.07f, 0), new Vector3(0.092f, h - lintel - 0.12f, 0.07f), S.WoodLight.Darkened(0.05f + 0.04f * (k & 1)));
                foreach (var s in new[] { -1f, 1f }) b.Strut(new Vector3(s * 0.24f, lintel - 0.18f, 0), new Vector3(s * 0.10f, lintel + 0.02f, 0), 0.045f, S.TimberFrame);
                b.Portcullis(0.50f, lintel + 0.02f, lintel - 0.13f, -0.03f, S.WoodLight);
            }));
        b.M.Box(new Vector3(0, h + 0.01f, 0), new Vector3(0.99f, 0.045f, 0.99f), S.WoodLight.Darkened(0.05f));
        // Lookout under a shingle roof, stakes as breastwork in the corners.
        foreach (var x in new[] { -1f, 1f })
        foreach (var z in new[] { -1f, 1f })
        {
            foreach (var (dx, dz) in new[] { (0f, 0f), (-0.14f, 0f), (0f, -0.14f) })
            {
                b.M.Cylinder(new Vector3(x * (line + dx), h + 0.05f, z * (line + dz)), r * 0.88f, 0.13f, S.Wood, 6);
                b.M.Cylinder(new Vector3(x * (line + dx), h + 0.18f, z * (line + dz)), r * 0.88f, 0.10f, S.WoodLight, 6, 0f);
            }
            b.M.Box(new Vector3(x * 0.27f, h + 0.04f, z * 0.27f), new Vector3(0.050f, 0.36f, 0.050f), S.TimberFrame);
        }
        b.HipRoof(new Vector3(0, h + 0.40f, 0), 0.60f, 0.60f, 0.38f, S.RoofShingle, 0.09f);
        b.Flag(new Vector3(0, h + 0.74f, 0), 0.42f, 0.32f);
    }

    // ---------------------------------------------------------------- closed gates

    private static readonly Dictionary<string, ArrayMesh?> ClosedGates = new(StringComparer.Ordinal);

    /// <summary>What drops into the passages of a closed gate (DD-071): timber leaves with a red and white bar before them. Null
    /// if the model is no gate. The renderer lowers it from <see cref="GateLintel"/>.</summary>
    public static ArrayMesh? ClosedGate(string visualId)
    {
        if (ClosedGates.TryGetValue(visualId, out var mesh)) return mesh;
        var b = new BuildingKit(2, 2, 0);
        switch (visualId)
        {
            case "building_gate":
                for (var i = 0; i < 4; i++) b.At(Vector3.Zero, i * Mathf.Pi / 2f, () => Leaves(b, 0.50f, 0.77f, 0.41f, 0.483f, 0.60f));
                break;
            case "building_wooden_gate":
                for (var i = 0; i < 4; i++) b.At(Vector3.Zero, i * Mathf.Pi / 2f, () => Leaves(b, 0.44f, 0.72f, 0.425f, 0.483f, 0.60f));
                break;
            case "building_city_gate":
                for (var i = 0; i < 2; i++) b.At(Vector3.Zero, i * Mathf.Pi, () => Leaves(b, CityOpen, 1.05f, CityHalf - 0.04f, CityHalf + 0.035f, 0.92f));
                break;
            default:
                return ClosedGates[visualId] = null;
        }
        return ClosedGates[visualId] = b.M.ToMesh(Materials.Painted);
    }

    /// <summary>Height from which the leaves of a closed gate come down.</summary>
    public static float GateLintel(string visualId) => visualId switch { "building_city_gate" => 1.05f, "building_wooden_gate" => 0.72f, _ => 0.77f };

    private static void Leaves(BuildingKit b, float width, float height, float z, float barZ, float barWidth)
    {
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Box(new Vector3(s * width / 4f, 0, z), new Vector3(width / 2f - 0.008f, height, 0.05f), S.WoodLight.Darkened(0.06f));
            foreach (var y in new[] { 0.10f, height * 0.62f }) b.M.Box(new Vector3(s * width / 4f, y, z), new Vector3(width / 2f - 0.02f, 0.035f, 0.064f), S.Iron);
        }
        const int parts = 5;
        for (var i = 0; i < parts; i++)
            b.M.Box(new Vector3(((i + 0.5f) / parts - 0.5f) * barWidth, height * 0.36f, barZ), new Vector3(barWidth / parts, 0.095f, 0.024f), (i % 2 == 0 ? S.FireRed : S.PlasterWhite).On(Surface.Plain));
    }
}
