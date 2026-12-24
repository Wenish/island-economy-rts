using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Aristocrats: white residences under slate and copper with towers, domes and courts, formal garden and the owner's flag.
/// No plain blocks: every house has parts of different heights and at least one round or swung form.</summary>
public static partial class BuildingModels
{
    private static readonly Paint PalaceTrim = S.StoneLight.On(Surface.Plain);
    private static readonly Paint PalaceCopper = S.CopperGreen;
    private static readonly Paint PalaceSlate = S.RoofSlate;

    private static void AristocratResidence(BuildingKit b) => Look(b, PalaceChateau, PalaceRotunda, PalaceOnionTower, PalaceBelvedere, PalaceCourt);

    /// <summary>White body on a stone plinth with storey line, corner stones and cornice. No roof.</summary>
    private static BuildingKit.House PalaceBody(BuildingKit b, Vector3 at, float sx, float sz, float wall, bool line = true)
    {
        b.Walls(at, sx, sz, 0.18f, S.StoneLight, 0.12f);
        b.M.Box(at + new Vector3(0, 0.18f, 0), new Vector3(sx, wall - 0.18f, sz), S.PlasterWhite);
        var h = new BuildingKit.House(at, sx, sz, wall, 0f, sx >= sz, PalaceSlate);
        b.Course(h, 0.16f, 0.03f, 0.035f);
        if (line) b.Course(h, 0.62f, 0.022f, 0.04f);
        b.Course(h, wall - 0.05f, 0.035f, 0.06f);
        b.Quoins(h, 0.20f, wall - 0.05f);
        return h;
    }

    /// <summary>Windows of the ground floor and tall ones above at the given places along the wall.</summary>
    private static void PalaceFront(BuildingKit b, BuildingKit.House h, Side side, bool grand, params float[] places) => b.On(h, side, () =>
    {
        foreach (var x in places)
        {
            b.Window(x, 0.26f, 0.17f, 0.27f);
            if (grand) b.GrandWindow(x, 0.73f, 0.17f, 0.28f);
            else b.Window(x, 0.73f, 0.17f, 0.29f);
        }
    });

    /// <summary>Chateau: steep slate roof between two round towers, a swung gable over the entrance.</summary>
    private static void PalaceChateau(BuildingKit b)
    {
        var h = PalaceBody(b, new Vector3(0, 0, -0.38f), 1.30f, 0.80f, 1.16f);
        b.HipRoof(h.At + new Vector3(0, 1.18f, 0), h.Sx, h.Sz, 0.80f, PalaceSlate, 0.06f, 0.12f);
        foreach (var s in new[] { -1f, 1f })
        {
            var at = new Vector3(s * 0.60f, 0, 0.06f);
            b.PalaceTower(at, 0.235f, 1.40f, s * 0.55f);
            b.Spire(at + new Vector3(0, 1.42f, 0), 0.29f, 0.78f, PalaceSlate, 14);
            // Smaller turrets at the back.
            var back = new Vector3(s * 0.64f, 0, -0.74f);
            b.PalaceTower(back, 0.145f, 1.24f, s * 2.4f, 10, false, 0.8f);
            b.Spire(back + new Vector3(0, 1.25f, 0), 0.185f, 0.48f, PalaceCopper, 10);
        }
        // Entrance with swung gable and balcony.
        var mid = new Vector3(0, 0, 0.02f);
        b.Walls(mid, 0.54f, 0.40f, 1.22f, S.PlasterWhite, 0.14f);
        b.GableRoof(mid + new Vector3(0, 1.20f, -0.06f), 0.54f, 0.50f, 0.42f, PalaceSlate, S.PlasterWhite, false, 0.04f, 0f);
        b.CurvedGable(mid + new Vector3(0, 1.20f, 0.17f), 0.54f, 0.42f, S.PlasterWhite, 0.09f);
        b.On(mid, 0.54f, 0.40f, Side.Front, () =>
        {
            b.Door(0, 0.24f, 0.42f, S.ShutterBlue, 0.10f);
            b.GrandWindow(0, 0.74f, 0.22f, 0.34f);
            b.Window(0, 1.30f, 0.13f, 0.16f);
            b.M.Box(new Vector3(0, 0.63f, 0.07f), new Vector3(0.46f, 0.04f, 0.17f), PalaceTrim);
        });
        b.Balustrade(new Vector3(-0.21f, 0.67f, 0.35f), new Vector3(0.21f, 0.67f, 0.35f), 0.11f);
        b.FanSteps(new Vector3(0, 0, 0.30f), 0.30f, 0.11f);
        PalaceFront(b, h, Side.Back, true, -0.36f, -0.12f, 0.12f, 0.36f);
        PalaceFront(b, h, Side.Right, false, 0.05f);
        PalaceFront(b, h, Side.Left, false, -0.05f);
        b.Chimney(new Vector3(-0.30f, 1.60f, -0.52f), 2.12f, S.Brick, true, 0.12f);
        b.Chimney(new Vector3(0.30f, 1.60f, -0.52f), 2.12f, S.Brick, false, 0.12f);
        foreach (var s in new[] { -1f, 1f })
        {
            b.BoxHedge(s * 0.62f, 0.86f, 0.56f, 0.10f);
            b.BoxHedge(s * 0.86f, 0.62f, 0.10f, 0.40f);
            b.Topiary(s * 0.36f, 0.66f, 0.85f);
        }
        b.FlowerBed(0.60f, 0.64f, 0.30f, 0.22f);
        b.FlowerBed(-0.60f, 0.64f, 0.30f, 0.22f);
        b.Flag(new Vector3(-0.24f, 0, 0.86f), 0.90f, 0.24f);
    }

    /// <summary>Round hall under a copper dome, two smaller round halls beside it, a curved colonnade in front.</summary>
    private static void PalaceRotunda(BuildingKit b)
    {
        var h = PalaceBody(b, new Vector3(0, 0, -0.56f), 1.30f, 0.62f, 1.04f);
        b.MansardRoof(h.At + new Vector3(0, 1.06f, 0), h.Sx, h.Sz, 0.34f, 0.12f, PalaceSlate);
        PalaceFront(b, h, Side.Back, true, -0.48f, -0.16f, 0.16f, 0.48f);
        PalaceFront(b, h, Side.Right, false, 0f);
        PalaceFront(b, h, Side.Left, false, 0f);
        b.On(h, Side.Back, () => { foreach (var x in new[] { -0.32f, 0.32f }) b.MansardDormer(x, 1.08f, PalaceCopper); });
        var hall = new Vector3(0, 0, -0.18f);
        b.PalaceTower(hall, 0.50f, 1.30f, 0f, 20, false, 0.62f);
        b.M.Cylinder(hall + new Vector3(0, 1.30f, 0), 0.45f, 0.16f, S.PlasterWhite, 20);
        for (var i = 0; i < 10; i++)
        {
            var a = Mathf.Tau * (i + 0.5f) / 10f;
            b.At(hall + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * 0.44f, a, () => b.Window(0, 1.33f, 0.11f, 0.10f));
        }
        b.Dome(hall + new Vector3(0, 1.48f, 0), 0.47f, 0.52f, PalaceCopper, 20, 6);
        foreach (var s in new[] { -1f, 1f })
        {
            var side = new Vector3(s * 0.66f, 0, -0.20f);
            b.PalaceTower(side, 0.255f, 0.84f, s * 0.75f, 14);
            b.Dome(side + new Vector3(0, 0.86f, 0), 0.26f, 0.26f, PalaceCopper, 14, 4);
        }
        b.On(new Vector3(0, 0, 0.30f), 0.3f, 0.02f, Side.Front, () => b.Door(0, 0.25f, 0.44f, S.ShutterGreen, 0.08f));
        b.CurvedColonnade(hall, 0.70f, -0.82f, 0.82f, 6, 0.60f);
        b.M.Cylinder(hall + new Vector3(0, -BuildingKit.Sink, 0.10f), 0.69f, 0.06f + BuildingKit.Sink, S.StoneLight, 24, -1f, PalaceTrim);
        b.FanSteps(new Vector3(0, 0, 0.56f), 0.24f, 0.05f, 2);
        foreach (var s in new[] { -1f, 1f })
        {
            b.Cypress(s * 0.84f, 0.32f, 0.70f);
            b.Cypress(s * 0.72f, 0.56f, 0.56f);
            b.BoxHedge(s * 0.60f, 0.87f, 0.60f, 0.10f);
        }
        b.FlowerBed(0.52f, 0.72f, 0.30f, 0.14f);
        b.FlowerBed(-0.52f, 0.72f, 0.30f, 0.14f);
        b.Flag(new Vector3(-0.24f, 0, 0.84f), 0.90f, 0.24f);
    }

    /// <summary>Manor under a mansard roof, a tall corner tower with an onion dome on one side only.</summary>
    private static void PalaceOnionTower(BuildingKit b)
    {
        var h = PalaceBody(b, new Vector3(-0.14f, 0, -0.42f), 1.44f, 0.78f, 1.08f);
        b.MansardRoof(h.At + new Vector3(0, 1.10f, 0), h.Sx, h.Sz, 0.40f, 0.20f, PalaceSlate);
        // Garden wing with its own swung gable.
        var wing = PalaceBody(b, new Vector3(-0.50f, 0, 0.10f), 0.66f, 0.80f, 1.08f);
        b.GableRoof(wing.At + new Vector3(0, 1.08f, -0.05f), wing.Sx, wing.Sz + 0.04f, 0.50f, PalaceSlate, S.PlasterWhite, false, 0.05f, 0f);
        b.CurvedGable(wing.At + new Vector3(0, 1.08f, wing.Sz / 2f - 0.04f), wing.Sx, 0.50f, S.PlasterWhite, 0.09f);
        b.On(wing, Side.Front, () =>
        {
            b.Window(0, 0.26f, 0.28f, 0.27f);
            b.GrandWindow(-0.15f, 0.73f, 0.15f, 0.27f);
            b.GrandWindow(0.15f, 0.73f, 0.15f, 0.27f);
            b.Window(0, 1.18f, 0.15f, 0.18f);
        });
        PalaceFront(b, wing, Side.Left, false, -0.12f, 0.20f);
        PalaceFront(b, wing, Side.Right, false, -0.20f);
        // The tower.
        var at = new Vector3(0.54f, 0, 0.02f);
        b.PalaceTower(at, 0.30f, 1.52f, 0.60f, 8);
        b.M.Cylinder(at + new Vector3(0, 1.52f, 0), 0.245f, 0.16f, S.PlasterWhite, 8);
        b.Onion(at + new Vector3(0, 1.69f, 0), 0.27f, 0.56f, PalaceCopper);
        b.On(h, Side.Front, () =>
        {
            b.Door(0.16f, 0.24f, 0.42f, S.ShutterRed, 0.10f);
            b.GrandWindow(0.16f, 0.73f, 0.19f, 0.28f);
            b.MansardDormer(0.16f, 1.12f, PalaceCopper);
        });
        PalaceFront(b, h, Side.Back, true, -0.54f, -0.18f, 0.18f, 0.54f);
        b.On(h, Side.Back, () => { foreach (var x in new[] { -0.36f, 0, 0.36f }) b.MansardDormer(x, 1.12f, PalaceCopper); });
        PalaceFront(b, h, Side.Right, false, -0.10f + 0.20f);
        PalaceFront(b, h, Side.Left, false, -0.16f);
        b.Chimney(new Vector3(-0.60f, 1.44f, -0.44f), 1.92f, S.Brick, true, 0.13f);
        b.Chimney(new Vector3(0.28f, 1.44f, -0.52f), 1.92f, S.Brick, false, 0.12f);
        b.FanSteps(new Vector3(0.02f, 0, 0.02f), 0.20f, 0.11f);
        b.Fountain(0.10f, 0.62f, 0.15f);
        b.BoxHedge(-0.50f, 0.86f, 0.72f, 0.10f);
        b.BoxHedge(0.60f, 0.86f, 0.56f, 0.10f);
        b.FlowerBed(-0.50f, 0.68f, 0.56f, 0.16f);
        b.Cypress(0.84f, 0.62f, 0.72f);
        b.Topiary(0.46f, 0.62f, 0.8f);
        b.Flag(new Vector3(-0.10f, 0, 0.86f), 0.90f, 0.24f);
    }

    /// <summary>Villa of several wings around a slender tower with an open lookout; loggia and a round garden room.</summary>
    private static void PalaceBelvedere(BuildingKit b)
    {
        var h = PalaceBody(b, new Vector3(-0.10f, 0, -0.50f), 1.40f, 0.70f, 1.06f);
        b.HipRoof(h.At + new Vector3(0, 1.08f, 0), h.Sx, h.Sz, 0.42f, PalaceSlate, 0.09f);
        var wing = PalaceBody(b, new Vector3(-0.56f, 0, 0.06f), 0.62f, 0.86f, 0.98f);
        b.HipRoof(wing.At + new Vector3(0, 1.00f, 0), wing.Sx, wing.Sz, 0.38f, PalaceSlate, 0.09f);
        b.On(wing, Side.Front, () => { b.Window(0, 0.26f, 0.26f, 0.27f); b.GrandWindow(-0.14f, 0.70f, 0.14f, 0.20f); b.GrandWindow(0.14f, 0.70f, 0.14f, 0.20f); });
        b.On(wing, Side.Left, () => { foreach (var x in new[] { -0.24f, 0.06f }) { b.Window(x, 0.26f, 0.16f, 0.27f); b.Window(x, 0.70f, 0.16f, 0.22f); } });
        // Lookout tower.
        var at = new Vector3(0.24f, 0, -0.10f);
        var tower = PalaceBody(b, at, 0.48f, 0.48f, 1.58f);
        b.On(tower, Side.Front, () => { b.Door(0, 0.23f, 0.42f, S.ShutterBlue, 0.10f); b.GrandWindow(0, 0.74f, 0.19f, 0.32f); b.Window(0, 1.24f, 0.15f, 0.18f); });
        foreach (var side in new[] { Side.Right, Side.Left, Side.Back }) b.On(tower, side, () => { b.GrandWindow(0, 0.74f, 0.17f, 0.30f); b.Window(0, 1.24f, 0.15f, 0.18f); });
        for (var i = 0; i < 4; i++)
        {
            var yaw = i * Mathf.Pi / 2f;
            b.At(at + new Basis(Vector3.Up, yaw) * new Vector3(0, 1.58f, 0.20f), yaw, () => b.ArchBay(Vector3.Zero, 0.46f, 0.42f, 0.07f, 0.26f, 0.20f, S.PlasterWhite, 6, 0.03f));
        }
        b.M.Box(at + new Vector3(0, 1.99f, 0), new Vector3(0.56f, 0.05f, 0.56f), PalaceTrim);
        b.Spire(at + new Vector3(0, 2.04f, 0), 0.29f, 0.36f, PalaceCopper, 4);
        // Loggia between wing and tower, a terrace on top.
        foreach (var x in new[] { -0.17f }) b.ArchBay(new Vector3(x + 0.02f, 0, 0.12f), 0.36f, 0.58f, 0.08f, 0.24f, 0.32f, S.PlasterWhite, 6, 0.03f);
        b.M.Box(new Vector3(-0.13f, 0.57f, -0.02f), new Vector3(0.36f, 0.05f, 0.34f), PalaceTrim);
        b.Balustrade(new Vector3(-0.27f, 0.62f, 0.13f), new Vector3(0.01f, 0.62f, 0.13f), 0.11f);
        b.On(h, Side.Front, () => b.GrandWindow(-0.03f, 0.73f, 0.17f, 0.26f));
        // Round garden room with half a dome.
        var room = new Vector3(0.67f, 0, 0.0f);
        b.PalaceTower(room, 0.25f, 0.78f, 0.95f, 14);
        b.Dome(room + new Vector3(0, 0.80f, 0), 0.26f, 0.26f, PalaceCopper, 14, 4);
        // Round bay in the middle of the back.
        var apse = new Vector3(-0.10f, 0, -0.70f);
        b.PalaceTower(apse, 0.23f, 0.82f, Mathf.Pi, 14);
        b.Turned(apse + new Vector3(0, 0.83f, 0), PalaceCopper, 14, (0, 0.26f), (0.10f, 0.19f), (0.17f, 0.06f));
        PalaceFront(b, h, Side.Back, true, -0.50f, 0.50f);
        PalaceFront(b, h, Side.Left, false, -0.14f);
        b.On(h, Side.Right, () => b.GrandWindow(0.16f, 0.73f, 0.15f, 0.26f));
        b.Chimney(new Vector3(-0.42f, 1.26f, -0.62f), 1.74f, S.Brick, true, 0.13f);
        // Garden: fountain, cypress row, clipped hedges.
        b.FanSteps(new Vector3(0.24f, 0, 0.16f), 0.22f, 0.11f);
        b.Fountain(0.36f, 0.62f, 0.17f);
        foreach (var z in new[] { 0.40f, 0.64f }) b.Cypress(0.85f, z, 0.62f);
        b.BoxHedge(0.42f, 0.88f, 0.80f, 0.09f);
        b.BoxHedge(-0.58f, 0.88f, 0.62f, 0.09f);
        b.FlowerBed(-0.58f, 0.70f, 0.56f, 0.18f);
        b.Flag(new Vector3(-0.12f, 0, 0.80f), 0.92f, 0.24f);
    }

    /// <summary>Palace around a forecourt: domed middle, columned walks lead to two round pavilions.</summary>
    private static void PalaceCourt(BuildingKit b)
    {
        var h = PalaceBody(b, new Vector3(0, 0, -0.58f), 1.56f, 0.60f, 1.08f);
        b.MansardRoof(h.At + new Vector3(0, 1.10f, 0), h.Sx, h.Sz, 0.40f, 0.14f, PalaceSlate);
        // Taller middle under a bell-shaped copper roof.
        var mid = PalaceBody(b, new Vector3(0, 0, -0.50f), 0.60f, 0.78f, 1.34f);
        var top = mid.At + new Vector3(0, 1.35f, 0);
        b.HipRoof(top, 0.60f, 0.78f, 0.20f, PalaceCopper, 0.07f, 0.72f);
        b.HipRoof(top + new Vector3(0, 0.20f, 0), 0.44f, 0.62f, 0.34f, PalaceCopper.Lightened(0.05f), 0.0f, 0.42f);
        b.M.Cylinder(top + new Vector3(0, 0.52f, 0), 0.115f, 0.16f, S.PlasterWhite, 8);
        b.Onion(top + new Vector3(0, 0.68f, 0), 0.12f, 0.24f, PalaceSlate, 8);
        b.On(mid, Side.Front, () =>
        {
            b.Door(0, 0.24f, 0.43f, S.ShutterBlue, 0.10f);
            b.GrandWindow(0, 0.74f, 0.20f, 0.36f);
            foreach (var x in new[] { -0.20f, 0.20f }) { b.Window(x, 0.27f, 0.11f, 0.25f); b.Window(x, 0.76f, 0.11f, 0.32f); }
        });
        b.On(mid, Side.Back, () => { b.Window(0, 0.26f, 0.18f, 0.27f); b.GrandWindow(0, 0.74f, 0.20f, 0.36f); });
        PalaceFront(b, h, Side.Front, true, -0.54f, 0.54f);
        PalaceFront(b, h, Side.Back, true, -0.56f, 0.56f);
        foreach (var side in new[] { Side.Front, Side.Back }) b.On(h, side, () => { foreach (var x in new[] { -0.54f, 0.54f }) b.MansardDormer(x, 1.12f, PalaceCopper); });
        PalaceFront(b, h, Side.Right, false, 0f);
        PalaceFront(b, h, Side.Left, false, 0f);
        foreach (var s in new[] { -1f, 1f })
        {
            var at = new Vector3(s * 0.66f, 0, 0.42f);
            b.PalaceTower(at, 0.215f, 0.80f, s * 0.5f, 12);
            b.Onion(at + new Vector3(0, 0.81f, 0), 0.20f, 0.44f, PalaceCopper);
            // Columned walk between the main house and the pavilion.
            for (var i = 0; i < 3; i++) b.Column(new Vector3(s * 0.56f, 0.05f, -0.16f + i * 0.17f), 0.032f, 0.53f);
            b.M.Box(new Vector3(s * 0.68f, -BuildingKit.Sink, -0.02f), new Vector3(0.34f, 0.05f + BuildingKit.Sink, 0.56f), S.StoneLight, PalaceTrim);
            b.M.Box(new Vector3(s * 0.81f, 0.05f, -0.02f), new Vector3(0.06f, 0.53f, 0.52f), S.PlasterWhite);
            b.On(new Vector3(s * 0.68f, 0, -0.02f), 0.32f, 0.52f, s < 0 ? Side.Left : Side.Right, () => { foreach (var x in new[] { -0.10f, 0.10f }) b.Window(x, 0.20f, 0.13f, 0.25f); });
            b.M.Box(new Vector3(s * 0.68f, 0.57f, -0.02f), new Vector3(0.36f, 0.06f, 0.56f), PalaceTrim);
            b.Balustrade(new Vector3(s * 0.53f, 0.63f, -0.24f), new Vector3(s * 0.53f, 0.63f, 0.20f), 0.10f);
            b.Chimney(new Vector3(s * 0.52f, 1.44f, -0.66f), 1.92f, S.Brick, s < 0, 0.12f);
            b.Topiary(s * 0.34f, 0.78f, 0.8f);
            b.BoxHedge(s * 0.58f, 0.87f, 0.62f, 0.10f);
        }
        b.FanSteps(new Vector3(0, 0, -0.08f), 0.24f, 0.11f);
        b.Fountain(0, 0.42f, 0.18f);
        b.Flag(new Vector3(-0.20f, 0, 0.84f), 0.92f, 0.24f);
    }
}
