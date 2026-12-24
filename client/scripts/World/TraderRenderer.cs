using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Neutral trader harbours: a stone quay at the dock tile, a trading house with a slate roof on the closest land tile and
/// the trader's golden flag. Built once (traders never move). Presentation only.</summary>
public sealed partial class TraderRenderer : Node3D
{
    /// <summary>Same colour as the sails of the Free Trader (<see cref="ShipRenderer"/>, owner 0).</summary>
    private const string NeutralColor = "#e6c36a";

    public void Initialize(GameSimulation sim, TerrainHeights heights)
    {
        foreach (var t in sim.State.Traders.Values)
            AddChild(new MeshInstance3D { Name = $"Trader_{t.Id}", Mesh = Build(sim, heights, t.Dock) });
    }

    private static ArrayMesh Build(GameSimulation sim, TerrainHeights heights, TilePos dock)
    {
        var b = new BuildingKit(0, 0, 0);
        var dockPos = new Vector3(dock.X + 0.5f, 0, dock.Y + 0.5f);
        var land = NearestLand(sim, dock, 6);
        var deck = ArtStyle.HarbourBase;
        var to = land is { } l ? new Vector3(l.X + 0.5f, 0, l.Y + 0.5f) : dockPos + new Vector3(0, 0, -1.5f);
        var dir = (to - dockPos).Normalized();
        // Local -Z points to the land, so the front of everything looks at the ships.
        var yaw = Mathf.Atan2(-dir.X, -dir.Z);

        b.At(new Vector3(dockPos.X, 0, dockPos.Z), yaw, () =>
        {
            // Stone mole from the house to a quay head beside the dock, level with the island (DD-095). The dock tile itself
            // stays open water: ships berth there.
            const float head = -0.95f, half = 0.65f;
            var reach = dockPos.DistanceTo(to);
            b.At(new Vector3(0, deck, 0), 0, () =>
            {
                if (reach > -head + half) BuildingModels.StoneQuay(b, -0.36f, 0.36f, -reach, head - half + 0.03f, false, true, true);
                BuildingModels.StoneQuay(b, -0.86f, 0.86f, head - half, head + half, true, true, true, true);
            });
            b.At(new Vector3(0, 0, head), 0, () =>
            {
                BuildingModels.Crane(b, 0.46f, 0.26f, -0.5f, deck, 0.95f);
                b.Crate(-0.52f, 0.30f, 0.24f, 0.2f, deck);
                b.Crate(-0.26f, 0.42f, 0.20f, -0.3f, deck);
                b.Crate(-0.44f, 0.34f, 0.17f, 0.6f, deck + 0.21f);
                b.Barrel(-0.62f, -0.10f, 1.1f, deck);
                b.Barrel(-0.62f, -0.32f, 1.1f, deck);
                b.Sack(-0.42f, -0.22f, 1.1f, null, deck);
                b.RopeCoil(0.10f, 0.46f, 1.1f, deck);
                b.At(new Vector3(0, deck, 0), 0, () => b.LampPost(0.70f, -0.50f, 0.62f));
            });
        });

        // Trading house, turned to the dock in quarter turns like every building.
        var house = land is { } h ? new Vector3(h.X + 0.5f, ArtStyle.HarbourBase, h.Y + 0.5f) : dockPos + new Vector3(0, deck, -1.6f);
        house -= dir * 0.2f;
        b.At(house, Mathf.Round(yaw / (Mathf.Pi / 2f)) * Mathf.Pi / 2f, () =>
        {
            // Deep footing: the house stands in the steep bank.
            b.M.Box(new Vector3(0, -ArtStyle.HarbourDepth, -0.02f), new Vector3(1.66f, ArtStyle.HarbourDepth + 0.04f, 1.36f), ArtStyle.Stone, ArtStyle.Cobble);
            var at = b.AddHouse(new Vector3(-0.06f, 0.04f, -0.14f), 1.28f, 0.94f, 0.62f, 0.66f, ArtStyle.PlasterWhite, ArtStyle.RoofSlate, true, ArtStyle.Timbered);
            b.On(at, Side.Front, () =>
            {
                b.CornerPosts(at.Sx, 0.10f, 0.50f);
                b.Gate(-0.30f, 0.40f, 0.44f, ArtStyle.ShutterBlue);
                b.Door(0.10f, 0.20f, 0.38f);
                b.Window(0.42f, 0.24f, 0.17f, 0.21f, ArtStyle.ShutterBlue);
                b.Awning(-0.30f, 0.62f, 0.60f, 0.24f);
                b.Sign(0.26f, 0.60f, ArtStyle.Gold);
            });
            foreach (var side in new[] { Side.Right, Side.Left })
                b.On(at, side, () => { b.CornerPosts(at.Sz, 0.10f, 0.50f); b.Windows(2, 0.70f, 0.24f, 0.16f, 0.21f, ArtStyle.ShutterBlue); b.Beam(at.Sz, 0.60f); b.Window(0, 0.76f, 0.16f, 0.18f); });
            b.On(at, Side.Back, () => { b.CornerPosts(at.Sx, 0.10f, 0.50f); b.Windows(3, 1.1f, 0.24f, 0.17f, 0.21f, ArtStyle.ShutterBlue); });
            b.Dormer(at, Side.Front, 0.10f, 0.28f, 0.34f, ArtStyle.PlasterWhite);
            b.Chimney(at, 0.44f, -0.16f, 0.14f, ArtStyle.Brick, false);
            b.Barrel(0.66f, 0.42f, 1f, 0.04f);
            b.Sack(0.50f, 0.50f, 1f, null, 0.04f);
            b.Crate(-0.68f, 0.50f, 0.18f, 0.3f, 0.04f);
            b.Flag(new Vector3(0.74f, 0.04f, -0.54f), 1.62f, 0.52f);
        });
        var mesh = b.M.ToMesh(Materials.Painted);
        b.A.CommitTo(mesh, Materials.ForPlayerColor(NeutralColor));
        return mesh;
    }

    private static TilePos? NearestLand(GameSimulation sim, TilePos from, int radius)
    {
        TilePos? best = null;
        var bestD = int.MaxValue;
        for (var dy = -radius; dy <= radius; dy++)
        for (var dx = -radius; dx <= radius; dx++)
        {
            var p = new TilePos(from.X + dx, from.Y + dy);
            if (!sim.Map.IsLand(p) || sim.Map.GetTerrain(p) is TerrainType.River or TerrainType.Lake) continue;
            var d = dx * dx + dy * dy;
            if (d < bestD) { bestD = d; best = p; }
        }
        return best;
    }
}
