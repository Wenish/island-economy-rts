using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Pioneers: low huts of logs and boards under thatch, with a vegetable bed and firewood.</summary>
public static partial class BuildingModels
{
    private static readonly Paint PioneerLogs = S.WoodLight.Darkened(0.08f);
    private static readonly Paint PioneerBoards = S.WoodLight.Darkened(0.04f);

    private static void PioneerResidence(BuildingKit b) => Look(b, PioneerLogHouse, PioneerGableHut, PioneerTwinHuts, PioneerLongHut, PioneerStoneHearth);

    /// <summary>Log house with its long side to the street.</summary>
    private static void PioneerLogHouse(BuildingKit b)
    {
        var h = b.AddLogHouse(new Vector3(-0.08f, 0, -0.24f), 1.32f, 0.92f, 0.44f, 0.58f, PioneerLogs, S.Thatch, true, PioneerBoards);
        b.On(h, Side.Front, () =>
        {
            b.Door(0.14f, 0.20f, 0.33f);
            b.Window(-0.34f, 0.19f, 0.18f, 0.16f, S.WoodDark, S.WindowFrameDark);
            b.Window(0.46f, 0.19f, 0.14f, 0.16f, null, S.WindowFrameDark);
        });
        foreach (var side in new[] { Side.Right, Side.Left }) b.On(h, side, () => b.Window(0.05f, 0.19f, 0.18f, 0.16f, S.WoodDark, S.WindowFrameDark));
        b.On(h, Side.Back, () => b.Windows(2, 0.9f, 0.19f, 0.16f, 0.15f, null, S.WindowFrameDark));
        b.Chimney(h, -0.38f, -0.16f, 0.12f, S.StoneDark, kind: SmokeKind.WoodFire);
        b.Bed(-0.50f, 0.64f, 0.66f, 0.36f);
        b.Fence(new Vector2(-0.94f, 0.92f), new Vector2(-0.12f, 0.92f));
        b.Fence(new Vector2(-0.94f, 0.92f), new Vector2(-0.94f, 0.36f));
        b.Logs(0.80f, -0.14f, 0.34f, 2, Mathf.Pi / 2f, 0.045f);
        b.Barrel(0.68f, 0.40f);
        b.Bush(0.78f, 0.76f, 0.9f);
    }

    /// <summary>Board hut with its gable to the street and a roof over the door.</summary>
    private static void PioneerGableHut(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.22f, 0, -0.24f), 1.02f, 1.16f, 0.42f, 0.66f, PioneerBoards, S.Thatch, false, PioneerBoards.Darkened(0.06f), 0.12f);
        b.On(h, Side.Front, () =>
        {
            b.CornerPosts(h.Sx, 0.10f, 0.32f);
            b.Beam(h.Sx, 0.42f);
            b.Door(0.12f, 0.20f, 0.32f);
            b.Window(-0.26f, 0.19f, 0.18f, 0.16f, null, S.WindowFrameDark);
            b.Window(0, 0.62f, 0.15f, 0.17f, S.WoodDark, S.WindowFrameDark);
        });
        // Porch on two trunks.
        foreach (var x in new[] { -0.64f, 0.18f }) b.M.Cylinder(new Vector3(x, -BuildingKit.Sink, 0.68f), 0.032f, 0.36f + BuildingKit.Sink, S.Wood, 6);
        b.LeanRoof(new Vector3(-0.22f, 0.35f, 0.53f), 1.06f, 0.42f, 0.13f, S.Thatch.Darkened(0.06f));
        foreach (var side in new[] { Side.Right, Side.Left })
            b.On(h, side, () =>
            {
                b.CornerPosts(h.Sz, 0.10f, 0.32f);
                b.Windows(2, 0.92f, 0.19f, 0.16f, 0.15f, null, S.WindowFrameDark);
            });
        b.On(h, Side.Back, () => b.Window(0, 0.19f, 0.18f, 0.16f, S.WoodDark, S.WindowFrameDark));
        b.Chimney(h, -0.30f, 0.18f, 0.12f, S.StoneDark, kind: SmokeKind.WoodFire);
        b.Bed(0.66f, 0.10f, 0.40f, 0.72f);
        b.Fence(new Vector2(0.92f, 0.92f), new Vector2(0.92f, -0.36f));
        b.Fence(new Vector2(0.92f, 0.92f), new Vector2(0.40f, 0.92f));
        b.Logs(0.62f, -0.62f, 0.42f, 3, 0f, 0.045f);
        b.Bush(-0.80f, 0.82f, 0.8f, S.LeafSun);
    }

    /// <summary>Two small huts at an angle, like the huts of the first settlers in Anno 1602.</summary>
    private static void PioneerTwinHuts(BuildingKit b)
    {
        var h = b.AddLogHouse(new Vector3(-0.38f, 0, -0.46f), 0.92f, 0.74f, 0.42f, 0.54f, PioneerLogs, S.Thatch, true, PioneerBoards);
        b.On(h, Side.Front, () =>
        {
            b.Door(-0.16f, 0.19f, 0.32f);
            b.Window(0.20f, 0.19f, 0.16f, 0.15f, S.WoodDark, S.WindowFrameDark);
        });
        b.On(h, Side.Left, () => b.Window(0, 0.19f, 0.16f, 0.15f, null, S.WindowFrameDark));
        b.On(h, Side.Back, () => b.Window(0, 0.19f, 0.16f, 0.15f, null, S.WindowFrameDark));
        b.Chimney(h, -0.22f, -0.12f, 0.12f, S.StoneDark, kind: SmokeKind.WoodFire);
        var small = b.AddHouse(new Vector3(0.50f, 0, 0.14f), 0.68f, 0.84f, 0.36f, 0.46f, PioneerBoards, S.Thatch.Darkened(0.05f), false, PioneerBoards.Darkened(0.06f), 0.10f, 0.07f);
        b.On(small, Side.Front, () =>
        {
            b.CornerPosts(small.Sx, 0.07f, 0.29f);
            b.Gate(0, 0.26f, 0.28f, S.Wood);
        });
        b.On(small, Side.Right, () => { b.CornerPosts(small.Sz, 0.07f, 0.29f); b.Windows(2, 0.7f, 0.17f, 0.14f, 0.13f, null, S.WindowFrameDark); });
        b.On(small, Side.Left, () => b.Window(0.1f, 0.17f, 0.14f, 0.13f, null, S.WindowFrameDark));
        b.On(small, Side.Back, () => b.Window(0, 0.17f, 0.14f, 0.13f, null, S.WindowFrameDark));
        b.Bed(-0.48f, 0.52f, 0.70f, 0.46f);
        b.Fence(new Vector2(-0.94f, 0.88f), new Vector2(-0.02f, 0.88f));
        b.Fence(new Vector2(-0.94f, 0.88f), new Vector2(-0.94f, 0.10f));
        b.Logs(0.52f, -0.62f, 0.48f, 3, 0f, 0.045f);
        b.Barrel(0.02f, 0.02f);
        b.Bush(0.84f, 0.82f, 0.7f, S.LeafSun);
    }

    /// <summary>Hut with an open wood shed under a lower roof beside it.</summary>
    private static void PioneerLongHut(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.36f, 0, -0.30f), 1.02f, 0.88f, 0.46f, 0.60f, PioneerBoards, S.Thatch, true, PioneerBoards.Darkened(0.06f), 0.11f);
        b.On(h, Side.Front, () =>
        {
            b.CornerPosts(h.Sx, 0.10f, 0.34f);
            b.Door(-0.22f, 0.20f, 0.33f);
            b.Window(0.20f, 0.20f, 0.20f, 0.16f, S.WoodDark, S.WindowFrameDark);
        });
        b.On(h, Side.Left, () => { b.CornerPosts(h.Sz, 0.10f, 0.34f); b.Window(0, 0.20f, 0.18f, 0.16f, S.WoodDark, S.WindowFrameDark); });
        b.On(h, Side.Right, () => b.CornerPosts(h.Sz, 0.10f, 0.34f));
        b.On(h, Side.Back, () => { b.CornerPosts(h.Sx, 0.10f, 0.34f); b.Windows(2, 0.8f, 0.20f, 0.16f, 0.15f, null, S.WindowFrameDark); });
        b.Chimney(h, -0.20f, -0.16f, 0.12f, S.StoneDark, kind: SmokeKind.WoodFire);
        // Shed: posts, back wall and the winter's firewood.
        foreach (var z in new[] { -0.62f, 0.02f }) b.M.Cylinder(new Vector3(0.84f, -BuildingKit.Sink, z), 0.032f, 0.36f + BuildingKit.Sink, S.Wood, 6);
        b.GableRoof(new Vector3(0.52f, 0.34f, -0.30f), 0.70f, 0.70f, 0.42f, S.Thatch.Darkened(0.07f), PioneerBoards.Darkened(0.10f), true, 0.08f, 0.03f);
        b.M.Box(new Vector3(0.50f, -BuildingKit.Sink, -0.60f), new Vector3(0.66f, 0.34f + BuildingKit.Sink, 0.035f), PioneerBoards.Darkened(0.12f));
        b.Logs(0.50f, -0.36f, 0.50f, 4, 0f, 0.048f);
        b.Logs(0.60f, 0.24f, 0.40f, 2, 0.3f, 0.045f);
        b.M.Cylinder(new Vector3(0.24f, -0.05f, 0.48f), 0.075f, 0.17f, S.Wood, 8, -1f, S.WoodLight);
        b.Bed(-0.58f, 0.56f, 0.56f, 0.36f);
        b.Fence(new Vector2(-0.94f, 0.88f), new Vector2(-0.24f, 0.88f));
        b.Bush(0.76f, 0.76f, 0.9f);
    }

    /// <summary>Log hut with a large hearth of field stones at the gable and a lean-to.</summary>
    private static void PioneerStoneHearth(BuildingKit b)
    {
        var h = b.AddLogHouse(new Vector3(0.10f, 0, -0.26f), 1.02f, 0.90f, 0.44f, 0.58f, PioneerLogs, S.Thatch, true, PioneerBoards);
        b.On(h, Side.Front, () =>
        {
            b.Door(-0.18f, 0.20f, 0.33f);
            b.Window(0.22f, 0.19f, 0.18f, 0.16f, S.WoodDark, S.WindowFrameDark);
        });
        b.On(h, Side.Back, () => b.Windows(2, 0.8f, 0.19f, 0.16f, 0.15f, null, S.WindowFrameDark));
        b.M.TaperedBox(new Vector3(-0.54f, -BuildingKit.Sink, -0.26f), new Vector2(0.30f, 0.50f), new Vector2(0.26f, 0.42f), 0.50f + BuildingKit.Sink, S.Stone);
        b.M.TaperedBox(new Vector3(-0.54f, 0.50f, -0.26f), new Vector2(0.26f, 0.42f), new Vector2(0.18f, 0.20f), 0.20f, S.Stone);
        b.Chimney(new Vector3(-0.54f, 0.68f, -0.26f), 1.14f, S.Stone, true, 0.17f, SmokeKind.WoodFire);
        // Lean-to on the other gable.
        b.M.Box(new Vector3(0.76f, -BuildingKit.Sink, -0.28f), new Vector3(0.30f, 0.30f + BuildingKit.Sink, 0.70f), PioneerBoards.Darkened(0.06f));
        b.At(new Vector3(0.76f, 0.27f, -0.28f), Mathf.Pi / 2f, () => b.LeanRoof(Vector3.Zero, 0.80f, 0.36f, 0.20f, S.Thatch.Darkened(0.06f)));
        b.On(new Vector3(0.76f, 0, -0.28f), 0.30f, 0.70f, Side.Right, () => b.Window(0, 0.12f, 0.14f, 0.12f, null, S.WindowFrameDark));
        b.On(new Vector3(0.76f, 0, -0.28f), 0.30f, 0.70f, Side.Front, () => b.M.Box(new Vector3(0, 0.02f, 0.004f), new Vector3(0.17f, 0.25f, 0.03f), S.WoodDark));
        b.Bed(-0.54f, 0.58f, 0.62f, 0.40f);
        b.Fence(new Vector2(-0.94f, 0.90f), new Vector2(-0.16f, 0.90f));
        b.Fence(new Vector2(-0.94f, 0.90f), new Vector2(-0.94f, 0.24f));
        b.Logs(0.70f, 0.34f, 0.36f, 2, 0f, 0.045f);
        b.Barrel(0.36f, 0.32f, 0.9f);
        b.Bush(0.76f, 0.78f, 0.8f, S.LeafSun);
    }
}
