using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Citizens: two solid storeys of stone and brick under red tiles, with a small walled front yard.</summary>
public static partial class BuildingModels
{
    private static readonly Paint CitizenRoof = S.RoofTile;
    private static readonly Paint CitizenBrick = S.Brick.Lightened(0.10f);

    private static void CitizenResidence(BuildingKit b) => Look(b, CitizenStairs, CitizenArches, CitizenTerrace, CitizenOriel, CitizenTower);

    /// <summary>Stone ground floor, brick above, light corner stones and a storey line. <paramref name="low"/> is the height of the ground floor.</summary>
    private static BuildingKit.House CitizenHouse(BuildingKit b, Vector3 at, float sx, float sz, float roof, bool ridgeX, float low = 0.54f, float wall = 1.04f)
    {
        b.Walls(at, sx, sz, low, S.Stone);
        b.M.Box(at + new Vector3(0, low, 0), new Vector3(sx, wall - low, sz), CitizenBrick);
        b.GableRoof(at + new Vector3(0, wall, 0), sx, sz, roof, CitizenRoof, CitizenBrick, ridgeX);
        var h = new BuildingKit.House(at, sx, sz, wall, roof, ridgeX, CitizenRoof);
        b.Course(h, low - 0.02f);
        b.Quoins(h, low + 0.02f, wall);
        return h;
    }

    /// <summary>The living rooms are upstairs, a wide flight of stone steps leads there.</summary>
    private static void CitizenStairs(BuildingKit b)
    {
        var h = CitizenHouse(b, new Vector3(0, 0, -0.32f), 1.50f, 1.06f, 0.74f, true);
        b.OutsideStairs(new Vector3(-0.78f, 0, 0.36f), 0.72f, 0.42f, 0.30f, 0.50f);
        b.On(h, Side.Front, () =>
        {
            b.Door(-0.12f, 0.22f, 0.38f, S.ShutterGreen, 0.52f, false);
            b.Lantern(0.08f, 0.80f);
            b.Window(-0.52f, 0.64f, 0.19f, 0.24f);
            b.Window(0.32f, 0.64f, 0.18f, 0.24f, null, null, true);
            b.Window(0.60f, 0.64f, 0.18f, 0.24f, null, null, true);
            b.Gate(0.52f, 0.28f, 0.34f, S.Wood);
        });
        foreach (var side in new[] { Side.Right, Side.Left })
            b.On(h, side, () => { b.Windows(2, 0.86f, 0.19f, 0.18f, 0.20f); b.Windows(2, 0.86f, 0.64f, 0.19f, 0.24f); b.Window(0, 1.20f, 0.18f, 0.22f); });
        b.On(h, Side.Back, () => { b.Windows(3, 1.3f, 0.19f, 0.18f, 0.20f); b.Windows(3, 1.3f, 0.64f, 0.19f, 0.24f); });
        b.Dormer(h, Side.Front, 0.32f, 0.29f, 0.32f, S.Plaster);
        b.Dormer(h, Side.Front, -0.32f, 0.29f, 0.32f, S.Plaster);
        b.Chimney(h, -0.50f, -0.20f, 0.14f, S.Brick);
        b.Chimney(h, 0.52f, -0.20f, 0.10f, S.Brick, false);
        b.StoneWall(new Vector2(-0.94f, 0.92f), new Vector2(-0.10f, 0.92f), 0.13f);
        b.Bush(-0.78f, 0.74f, 0.8f);
        b.Bush(-0.46f, 0.74f, 0.7f, S.LeafSun);
        b.Barrel(0.86f, 0.40f);
        b.Tree(0.72f, 0.70f, 0.72f);
    }

    /// <summary>Gable to the street above an open hall with round arches.</summary>
    private static void CitizenArches(BuildingKit b)
    {
        var at = new Vector3(0, 0, -0.16f);
        var h = CitizenHouse(b, at, 1.36f, 1.24f, 0.80f, false);
        // Hall in front of the ground floor, the upper floor reaches out over it.
        for (var i = 0; i < 3; i++) b.ArchBay(new Vector3((i - 1) * 0.445f, 0, 0.72f), 0.445f, 0.52f, 0.09f, 0.29f, 0.28f, S.Stone, 6, 0.04f);
        foreach (var s in new[] { -1f, 1f }) b.At(new Vector3(s * 0.623f, 0, 0.58f), Mathf.Pi / 2f, () => b.ArchBay(Vector3.Zero, 0.30f, 0.52f, 0.09f, 0.18f, 0.32f, S.Stone, 6, 0.03f));
        b.M.Box(new Vector3(0, -BuildingKit.Sink, 0.60f), new Vector3(1.30f, 0.05f + BuildingKit.Sink, 0.32f), S.Stone, S.StoneLight.On(Surface.Plain));
        b.M.Box(new Vector3(0, 0.52f, 0.60f), new Vector3(1.40f, 0.045f, 0.36f), S.StoneLight.On(Surface.Plain));
        // Terrace on top of the hall.
        b.Balustrade(new Vector3(-0.66f, 0.56f, 0.74f), new Vector3(0.66f, 0.56f, 0.74f), 0.13f);
        foreach (var s in new[] { -1f, 1f }) b.Balustrade(new Vector3(s * 0.66f, 0.56f, 0.72f), new Vector3(s * 0.66f, 0.56f, 0.50f), 0.13f);
        b.On(h, Side.Front, () =>
        {
            b.Door(0, 0.22f, 0.40f, S.ShutterBlue);
            b.Door(0, 0.20f, 0.36f, S.ShutterBlue, 0.57f, false);
            foreach (var x in new[] { -0.42f, 0.42f }) b.Window(x, 0.66f, 0.21f, 0.25f);
            b.Windows(2, 0.60f, 1.16f, 0.18f, 0.23f);
            b.Window(0, 1.50f, 0.12f, 0.13f);
        });
        foreach (var side in new[] { Side.Right, Side.Left })
            b.On(h, side, () => { b.Windows(3, 1.12f, 0.19f, 0.18f, 0.20f); b.Windows(3, 1.12f, 0.64f, 0.18f, 0.24f); });
        b.On(h, Side.Back, () => { b.Windows(2, 0.9f, 0.19f, 0.18f, 0.20f); b.Windows(3, 1.2f, 0.64f, 0.18f, 0.24f); b.Window(0, 1.20f, 0.18f, 0.22f); });
        b.Dormer(h, Side.Right, 0.10f, 0.29f, 0.34f, S.Plaster);
        b.Dormer(h, Side.Left, -0.10f, 0.29f, 0.34f, S.Plaster);
        b.Chimney(h, 0.38f, 0.22f, 0.13f, S.Brick);
        b.Bush(-0.84f, 0.74f, 0.7f);
        b.Bench(0.84f, 0.10f, 0.34f, Mathf.Pi / 2f);
        b.Bush(0.84f, 0.62f, 0.75f, S.LeafSun);
        b.LampPost(0.84f, 0.88f, 0.46f);
    }

    /// <summary>L-shaped house, a raised terrace with a railing fills the corner.</summary>
    private static void CitizenTerrace(BuildingKit b)
    {
        var h = CitizenHouse(b, new Vector3(0, 0, -0.44f), 1.60f, 0.84f, 0.66f, true);
        var wing = CitizenHouse(b, new Vector3(0.39f, 0, 0.155f), 0.78f, 1.05f, 0.64f, false);
        b.M.Box(new Vector3(-0.40f, -BuildingKit.Sink, 0.28f), new Vector3(0.80f, 0.24f + BuildingKit.Sink, 0.62f), S.Stone, S.Cobble);
        b.Balustrade(new Vector3(-0.78f, 0.24f, 0.56f), new Vector3(-0.36f, 0.24f, 0.56f), 0.13f);
        b.Balustrade(new Vector3(-0.77f, 0.24f, 0.56f), new Vector3(-0.77f, 0.24f, 0.02f), 0.13f);
        b.Steps(new Vector3(-0.17f, 0, 0.59f), 0.30f, 0.24f, 3, 0.08f);
        b.On(h, Side.Front, () =>
        {
            b.Door(-0.22f, 0.22f, 0.36f, S.ShutterRed, 0.25f);
            b.Window(-0.56f, 0.28f, 0.20f, 0.20f);
            b.Window(-0.56f, 0.64f, 0.19f, 0.24f, null, null, true);
            b.Window(-0.22f, 0.66f, 0.19f, 0.22f, null, null, true);
        });
        b.On(wing, Side.Front, () => { b.Windows(2, 0.70f, 0.19f, 0.19f, 0.22f); b.Windows(2, 0.70f, 0.64f, 0.19f, 0.24f, null, null, true); b.Window(0, 1.18f, 0.18f, 0.22f); });
        b.On(wing, Side.Right, () => { foreach (var x in new[] { -0.34f, 0 }) { b.Window(x, 0.19f, 0.18f, 0.20f); b.Window(x, 0.64f, 0.18f, 0.24f); } });
        b.On(h, Side.Right, () => { b.Windows(2, 0.72f, 0.19f, 0.18f, 0.20f); b.Windows(2, 0.72f, 0.64f, 0.18f, 0.24f); b.Window(0, 1.16f, 0.17f, 0.21f); });
        b.On(wing, Side.Left, () => b.Window(0.26f, 0.64f, 0.18f, 0.24f));
        b.On(h, Side.Left, () => { b.Window(0, 0.19f, 0.19f, 0.20f); b.Windows(2, 0.72f, 0.64f, 0.18f, 0.24f); b.Window(0, 1.16f, 0.17f, 0.21f); });
        b.On(h, Side.Back, () => { b.Windows(4, 1.5f, 0.19f, 0.18f, 0.20f); b.Windows(4, 1.5f, 0.64f, 0.18f, 0.24f); });
        b.Dormer(h, Side.Front, -0.42f, 0.29f, 0.34f, S.Plaster);
        b.Chimney(h, -0.64f, -0.14f, 0.15f, S.Brick);
        b.Bush(-0.62f, 0.40f, 0.6f, S.LeafSun);
        b.Hedge(-0.66f, 0.78f, 0.50f);
        b.LampPost(0.12f, 0.88f, 0.46f);
        b.Bush(0.66f, 0.84f, 0.7f);
    }

    /// <summary>Gable house with an oriel on the corner of the upper floor.</summary>
    private static void CitizenOriel(BuildingKit b)
    {
        var h = CitizenHouse(b, new Vector3(-0.16f, 0, -0.16f), 1.18f, 1.34f, 0.84f, false);
        b.On(h, Side.Front, () =>
        {
            b.Door(-0.28f, 0.22f, 0.40f, S.ShutterGreen);
            b.Lantern(-0.06f, 0.36f);
            b.Window(0.28f, 0.19f, 0.26f, 0.22f);
            b.Window(-0.30f, 0.64f, 0.20f, 0.24f, null, null, true);
            b.Oriel(0.20f, 0.60f, 0.46f, 0.42f, 0.24f, S.Plaster, CitizenRoof);
            b.Windows(2, 0.56f, 1.20f, 0.17f, 0.22f);
        });
        b.On(h, Side.Right, () =>
        {
            b.Windows(3, 1.2f, 0.19f, 0.18f, 0.20f);
            b.Oriel(-0.12f, 0.60f, 0.42f, 0.42f, 0.22f, S.Plaster, CitizenRoof);
            b.Window(0.42f, 0.64f, 0.18f, 0.24f);
            b.Window(-0.53f, 0.64f, 0.16f, 0.24f);
        });
        b.On(h, Side.Left, () => { b.Windows(3, 1.2f, 0.19f, 0.18f, 0.20f); b.Windows(3, 1.2f, 0.64f, 0.18f, 0.24f); });
        b.On(h, Side.Back, () => { b.Windows(2, 0.8f, 0.19f, 0.18f, 0.20f); b.Windows(2, 0.8f, 0.64f, 0.19f, 0.24f); b.Window(0, 1.20f, 0.18f, 0.22f); });
        b.Dormer(h, Side.Left, 0.10f, 0.29f, 0.34f, S.Plaster);
        b.Dormer(h, Side.Right, 0.26f, 0.29f, 0.30f, S.Plaster);
        b.Chimney(h, 0.36f, -0.20f, 0.14f, S.Brick);
        b.StoneWall(new Vector2(0.92f, 0.92f), new Vector2(0.92f, -0.10f), 0.13f);
        b.StoneWall(new Vector2(0.92f, 0.92f), new Vector2(0.28f, 0.92f), 0.13f);
        b.Tree(0.72f, 0.70f, 0.70f, S.LeafSun);
        b.Bench(0.10f, 0.66f);
        b.Bush(0.72f, 0.20f, 0.7f);
        b.Bush(-0.80f, 0.72f, 0.8f);
    }

    /// <summary>House with a round stair tower beside the door.</summary>
    private static void CitizenTower(BuildingKit b)
    {
        var h = CitizenHouse(b, new Vector3(-0.10f, 0, -0.30f), 1.44f, 1.02f, 0.72f, true);
        b.StairTower(new Vector3(0.52f, 0, 0.28f), 0.25f, 1.22f, 0.56f, S.Stone, CitizenRoof, 0.35f);
        b.On(h, Side.Front, () =>
        {
            b.Door(0.12f, 0.22f, 0.40f, S.ShutterRed);
            b.Window(-0.22f, 0.19f, 0.20f, 0.22f);
            b.Window(-0.54f, 0.19f, 0.18f, 0.22f);
            b.Window(0.12f, 0.64f, 0.19f, 0.24f, null, null, true);
            b.Window(-0.22f, 0.64f, 0.19f, 0.24f, null, null, true);
            b.Window(-0.54f, 0.64f, 0.18f, 0.24f, null, null, true);
        });
        foreach (var side in new[] { Side.Right, Side.Left })
            b.On(h, side, () => { b.Windows(2, 0.84f, 0.19f, 0.18f, 0.20f); b.Windows(2, 0.84f, 0.64f, 0.19f, 0.24f); b.Window(0, 1.20f, 0.18f, 0.22f); });
        b.On(h, Side.Back, () => { b.Windows(3, 1.3f, 0.19f, 0.18f, 0.20f); b.Windows(3, 1.3f, 0.64f, 0.19f, 0.24f); });
        b.Dormer(h, Side.Front, -0.30f, 0.30f, 0.32f, S.Plaster);
        b.Chimney(h, -0.52f, -0.20f, 0.14f, S.Brick);
        b.Chimney(h, 0.44f, -0.22f, 0.10f, S.Brick, false);
        b.StoneWall(new Vector2(-0.94f, 0.92f), new Vector2(-0.20f, 0.92f), 0.13f);
        b.StoneWall(new Vector2(-0.94f, 0.92f), new Vector2(-0.94f, 0.30f), 0.13f);
        b.FlowerBed(-0.58f, 0.62f, 0.50f, 0.28f);
        b.LampPost(0.22f, 0.86f, 0.46f);
        b.Bush(0.78f, 0.78f, 0.8f);
    }
}
