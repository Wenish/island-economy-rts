using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Workshops, mills, farms and mines. The product and its tools stand in the yard, so a building can be read
/// without a label.</summary>
public static partial class BuildingModels
{
    private static void RegisterProduction()
    {
        Add("building_windmill", Windmill);
        Add("building_grain_farm", GrainFarm);
        Add("building_sheep_farm", SheepFarm);
        Add("building_tool_smith", ToolSmith);
        Add("building_forester", Forester);
    }

    private static void Windmill(BuildingKit b)
    {
        var c = new Vector3(-0.10f, 0, -0.16f);
        b.M.Cylinder(c + new Vector3(0, -BuildingKit.Sink, 0), 0.66f, 0.24f + BuildingKit.Sink, S.Stone, 10, 0.62f, S.StoneLight.On(Surface.Plain));
        b.M.Cylinder(c + new Vector3(0, 0.24f, 0), 0.54f, 1.22f, S.PlasterWhite, 10, 0.38f);
        b.M.Cylinder(c + new Vector3(0, 0.78f, 0), 0.490f, 0.05f, S.TimberFrame, 10, 0.484f);
        b.M.Cylinder(c + new Vector3(0, 1.42f, 0), 0.44f, 0.09f, S.TimberFrame, 10);
        b.Spire(c + new Vector3(0, 1.50f, 0), 0.50f, 0.58f, S.RoofTile, 10);
        b.On(c, 0.92f, 1.02f, Side.Front, () => b.At(new Vector3(0, 0.22f, -0.02f), 0, () => { b.Door(0, 0.24f, 0.40f); }));
        b.M.Box(c + new Vector3(0, -0.05f, 0.62f), new Vector3(0.40f, 0.16f, 0.24f), S.StoneLight);
        b.M.Box(c + new Vector3(0, -0.05f, 0.72f), new Vector3(0.40f, 0.10f, 0.28f), S.StoneLight);
        foreach (var side in new[] { Side.Right, Side.Left, Side.Back })
            b.On(c, 0.93f, 0.93f, side, () => { b.Window(0, 0.46f, 0.17f, 0.21f, S.ShutterBlue); b.At(new Vector3(0, 0, -0.07f), 0, () => b.Window(0, 1.02f, 0.15f, 0.19f)); });
        // Sails: four lattice blades with canvas, turning in the wind.
        var hub = c + new Vector3(0, 1.40f, 0.62f);
        b.M.LogX(Vector3.Zero, 0.001f, 0.001f, S.Wood, 3);
        b.M.Box(hub + new Vector3(0, -0.05f, -0.22f), new Vector3(0.10f, 0.10f, 0.34f), S.WoodDark);
        for (var i = 0; i < 4; i++)
        {
            var turn = Mathf.Pi / 2f * i + 0.38f;
            Vector3 P(float along, float across, float z) => hub + new Vector3(Mathf.Cos(turn) * along - Mathf.Sin(turn) * across, Mathf.Sin(turn) * along + Mathf.Cos(turn) * across, z);
            b.M.RotorBar(P(0, -0.018f, 0.02f), P(0.82f, -0.014f, 0.02f), P(0.82f, 0.014f, 0.02f), P(0, 0.018f, 0.02f), 0.035f, S.Wood.Color, hub);
            b.M.RotorQuad(P(0.20f, 0.02f, 0.005f), P(0.80f, 0.02f, 0.005f), P(0.80f, 0.19f, 0.005f), P(0.20f, 0.16f, 0.005f), S.Canvas.Color, hub);
            b.M.RotorBar(P(0.20f, 0.155f, 0.015f), P(0.80f, 0.185f, 0.015f), P(0.80f, 0.205f, 0.015f), P(0.20f, 0.175f, 0.015f), 0.02f, S.WoodDark.Color, hub);
            for (var r = 0; r < 4; r++)
            {
                var x = 0.22f + 0.19f * r;
                b.M.RotorBar(P(x, 0, 0.018f), P(x + 0.018f, 0, 0.018f), P(x + 0.018f, 0.18f, 0.018f), P(x, 0.17f, 0.018f), 0.02f, S.WoodDark.Color, hub);
            }
        }
        b.M.Lump(hub + new Vector3(0, 0, 0.03f), Vector3.One * 0.055f, S.Iron, 0, 0f);
        b.Sack(0.56f, 0.48f, 1.1f);
        b.Sack(0.70f, 0.40f, 1f);
        b.Sack(0.64f, 0.58f, 0.95f);
        b.HandCart(0.52f, 0.80f, 0.1f);
        b.Bush(-0.76f, 0.70f);
        b.Bush(0.78f, -0.66f, 0.9f, S.LeafSun);
        b.Fence(new Vector2(-0.94f, 0.92f), new Vector2(-0.94f, 0.10f));
        b.Flag(new Vector3(-0.70f, 0, 0.44f), 0.80f, 0.22f, 0f, Vector3.Left);
    }

    /// <summary>Farmstead: a thatched barn and a small house around a yard.</summary>
    private static void GrainFarm(BuildingKit b)
    {
        var barn = b.AddHouse(new Vector3(-0.28f, 0, -0.42f), 1.24f, 0.84f, 0.52f, 0.66f, S.WoodLight.Darkened(0.05f), S.Thatch, true, S.Wood, 0.12f);
        b.On(barn, Side.Front, () =>
        {
            b.Gate(-0.18f, 0.46f, 0.42f);
            b.Window(0.38f, 0.22f, 0.17f, 0.17f, S.WoodDark, S.WindowFrameDark);
            b.CornerPosts(barn.Sx, 0.10f, 0.40f);
        });
        b.On(barn, Side.Right, () => { b.CornerPosts(barn.Sz, 0.10f, 0.40f); b.M.Box(new Vector3(0, 0.56f, 0.006f), new Vector3(0.22f, 0.24f, 0.03f), S.WoodDark); });
        b.On(barn, Side.Left, () => { b.CornerPosts(barn.Sz, 0.10f, 0.40f); b.Window(0, 0.24f, 0.17f, 0.17f, null, S.WindowFrameDark); });
        b.On(barn, Side.Back, () => b.Windows(2, 0.9f, 0.24f, 0.15f, 0.15f, null, S.WindowFrameDark));
        var hut = b.AddHouse(new Vector3(0.60f, 0, 0.22f), 0.58f, 0.74f, 0.44f, 0.44f, S.Plaster, S.Thatch.Darkened(0.05f), false, S.Plaster, 0.09f);
        b.On(hut, Side.Front, () => { b.Door(0.08f, 0.18f, 0.32f); b.Window(-0.17f, 0.20f, 0.12f, 0.15f); });
        b.On(hut, Side.Right, () => b.Windows(2, 0.62f, 0.20f, 0.15f, 0.16f, S.ShutterGreen));
        b.On(hut, Side.Left, () => b.Window(0, 0.20f, 0.15f, 0.16f));
        b.Chimney(hut, -0.18f, -0.10f, 0.12f, S.StoneDark);
        b.Hay(-0.64f, 0.44f, 1.1f);
        b.Hay(-0.30f, 0.62f, 0.85f);
        b.HandCart(0.16f, 0.42f, 0.5f, () => b.M.Lump(new Vector3(0, 0.17f, 0), new Vector3(0.15f, 0.08f, 0.10f), S.Straw, 0, 0.12f));
        b.Sack(0.36f, -0.10f);
        b.Fence(new Vector2(-0.94f, 0.92f), new Vector2(0.30f, 0.92f));
        b.Fence(new Vector2(-0.94f, 0.92f), new Vector2(-0.94f, 0.14f));
        b.Tree(0.66f, -0.66f, 0.85f);
        b.Bush(0.52f, 0.80f, 0.85f);
    }

    private static void SheepFarm(BuildingKit b)
    {
        var barn = b.AddHouse(new Vector3(-0.28f, 0, -0.54f), 1.08f, 0.66f, 0.44f, 0.54f, S.WoodLight.Darkened(0.06f), S.Thatch, true, S.Wood, 0.10f);
        b.On(barn, Side.Front, () => { b.Gate(0.10f, 0.36f, 0.34f, S.Wood, true); b.Window(-0.30f, 0.20f, 0.15f, 0.15f, null, S.WindowFrameDark); b.CornerPosts(barn.Sx, 0.10f, 0.32f); });
        b.On(barn, Side.Right, () => { b.Window(0, 0.20f, 0.15f, 0.15f, null, S.WindowFrameDark); b.CornerPosts(barn.Sz, 0.10f, 0.32f); });
        b.On(barn, Side.Left, () => b.CornerPosts(barn.Sz, 0.10f, 0.32f));
        b.On(barn, Side.Back, () => b.Windows(2, 0.8f, 0.20f, 0.14f, 0.14f, null, S.WindowFrameDark));
        foreach (var (a, c) in new[] { (new Vector2(-0.93f, 0.92f), new Vector2(0.93f, 0.92f)), (new Vector2(0.93f, 0.92f), new Vector2(0.93f, -0.78f)), (new Vector2(-0.93f, 0.92f), new Vector2(-0.93f, -0.20f)), (new Vector2(0.93f, -0.78f), new Vector2(0.34f, -0.78f)) })
            b.Fence(a, c);
        (float X, float Z, float Yaw)[] flock = [(-0.55f, 0.20f, 0.4f), (-0.14f, 0.56f, 2.2f), (0.42f, 0.30f, -0.6f), (0.62f, 0.66f, 1.2f), (0.14f, 0.12f, 3.0f), (-0.62f, 0.68f, -0.4f), (0.60f, -0.26f, 0.9f)];
        foreach (var (x, z, yaw) in flock) Sheep(b, x, z, yaw);
        b.Hay(0.62f, -0.56f, 0.85f);
        b.M.Box(new Vector3(-0.10f, 0, -0.02f), new Vector3(0.34f, 0.08f, 0.12f), S.Wood, S.Pool);
        b.Bush(-0.80f, -0.06f, 0.7f);
    }

    private static void Sheep(BuildingKit b, float x, float z, float yaw) => b.At(new Vector3(x, 0, z), yaw, () =>
    {
        foreach (var (lx, lz) in new[] { (-0.055f, -0.035f), (0.055f, -0.035f), (-0.055f, 0.035f), (0.055f, 0.035f) })
            b.M.Box(new Vector3(lx, 0, lz), new Vector3(0.020f, 0.07f, 0.020f), S.WoodDark.On(Surface.Plain));
        b.M.Lump(new Vector3(0, 0.115f, 0), new Vector3(0.105f, 0.075f, 0.075f), S.Wool, 1, 0.12f, 3);
        b.M.Lump(new Vector3(0.115f, 0.145f, 0), new Vector3(0.042f, 0.036f, 0.034f), S.WoodDark.On(Surface.Plain).Lightened(0.05f), 0, 0.05f);
        b.M.Lump(new Vector3(0.090f, 0.170f, 0), new Vector3(0.032f, 0.024f, 0.034f), S.Wool, 0, 0.05f);
    });

    private static void ToolSmith(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.24f, 0, -0.26f), 1.16f, 1.02f, 0.56f, 0.60f, S.Stone, S.RoofSlate, true, S.Wood);
        b.On(h, Side.Front, () => { b.Gate(-0.16f, 0.46f, 0.42f, S.Wood, true); b.Window(0.38f, 0.22f, 0.18f, 0.20f, null, S.WindowFrameDark); b.Sign(0.18f, 0.52f, S.Steel); });
        b.On(h, Side.Left, () => { b.Windows(2, 0.8f, 0.22f, 0.17f, 0.20f, null, S.WindowFrameDark); b.Window(0, 0.68f, 0.17f, 0.18f, null, S.WindowFrameDark); });
        b.On(h, Side.Back, () => b.Windows(2, 0.9f, 0.22f, 0.17f, 0.20f, null, S.WindowFrameDark));
        b.On(h, Side.Right, () => b.Window(0, 0.70f, 0.17f, 0.18f, null, S.WindowFrameDark));
        // Open forge under a lean-to with a glowing hearth.
        foreach (var z in new[] { -0.62f, 0.10f }) b.M.Box(new Vector3(0.84f, -BuildingKit.Sink, z), new Vector3(0.05f, 0.42f + BuildingKit.Sink, 0.05f), S.TimberFrame);
        b.At(new Vector3(0.63f, 0.42f, -0.26f), Mathf.Pi / 2f, () => b.LeanRoof(Vector3.Zero, 0.92f, 0.56f, 0.20f, S.RoofShingle));
        b.M.Box(new Vector3(0.56f, -0.05f, -0.40f), new Vector3(0.36f, 0.27f, 0.36f), S.StoneDark);
        b.M.Box(new Vector3(0.58f, 0.215f, -0.40f), new Vector3(0.22f, 0.035f, 0.24f), S.Ember);
        b.Chimney(new Vector3(0.44f, 0.2f, -0.66f), 1.44f, S.Brick, true, 0.20f);
        b.Anvil(0.66f, 0.04f);
        b.Barrel(0.44f, 0.38f);
        b.Crate(0.74f, 0.46f, 0.20f, 0.3f);
        for (var i = 0; i < 3; i++) b.M.Box(new Vector3(0.66f + i * 0.055f, 0.17f, 0.46f), new Vector3(0.022f, 0.16f, 0.022f), i == 1 ? S.Steel : S.WoodLight);
        // Coal and iron bars in the yard.
        for (var i = 0; i < 5; i++) b.M.Stone(new Vector3(-0.66f + 0.10f * (i % 3), 0.04f + 0.05f * (i / 3), 0.56f + 0.09f * (i % 2)), Vector3.One * 0.075f, S.Coal, i + 1);
        for (var i = 0; i < 3; i++) b.M.Box(new Vector3(-0.10f, 0.045f * i, 0.62f + 0.02f * i), new Vector3(0.34f, 0.04f, 0.05f), S.Steel.Darkened(0.1f));
        b.Logs(0.16f, 0.80f, 0.40f, 2, 0.1f, 0.045f);
        b.Flag(new Vector3(-0.84f, 0, 0.78f), 0.95f, 0.28f);
        b.Bush(0.80f, 0.80f, 0.8f);
    }

    private static void Forester(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.22f, 0, -0.32f), 1.12f, 0.90f, 0.48f, 0.62f, S.Wood.Lightened(0.05f), S.RoofShingle, false, S.Wood, 0.12f);
        b.On(h, Side.Front, () => { b.Door(-0.10f, 0.21f, 0.35f, S.ShutterGreen); b.Window(0.30f, 0.20f, 0.18f, 0.18f, S.ShutterGreen, S.WindowFrame); b.Window(0, 0.64f, 0.17f, 0.18f); b.CornerPosts(h.Sx, 0.10f, 0.36f); });
        foreach (var side in new[] { Side.Right, Side.Left })
            b.On(h, side, () => { b.Windows(2, 0.8f, 0.20f, 0.17f, 0.18f, S.ShutterGreen); b.CornerPosts(h.Sz, 0.10f, 0.36f); });
        b.On(h, Side.Back, () => b.Windows(2, 0.8f, 0.20f, 0.16f, 0.17f));
        b.Chimney(h, -0.20f, 0.18f, 0.12f, S.StoneDark);
        b.Logs(0.64f, -0.34f, 0.62f, 3, Mathf.Pi / 2f, 0.060f);
        b.Planks(-0.52f, 0.62f, 0.52f, 3, 0.08f);
        // Chopping block with an axe.
        b.M.Cylinder(new Vector3(0.30f, 0, 0.52f), 0.085f, 0.13f, S.Wood, 8, -1f, S.WoodLight);
        b.At(new Vector3(0.30f, 0.12f, 0.52f), 0.4f, () => { b.M.Box(new Vector3(0.03f, 0, 0), new Vector3(0.10f, 0.06f, 0.018f), S.Steel); b.M.Box(new Vector3(0.09f, 0.03f, 0), new Vector3(0.022f, 0.20f, 0.022f), S.WoodLight); });
        // Tree nursery.
        foreach (var (x, z) in new[] { (0.70f, 0.40f), (0.84f, 0.64f), (0.62f, 0.74f) }) b.Tree(x, z, 0.42f, S.LeafSun);
        b.Tree(-0.68f, 0.24f, 0.90f);
        b.Fence(new Vector2(0.44f, 0.92f), new Vector2(0.94f, 0.92f), 0.16f);
        b.Fence(new Vector2(0.94f, 0.92f), new Vector2(0.94f, 0.28f), 0.16f);
    }
}
