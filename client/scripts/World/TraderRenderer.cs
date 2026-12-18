using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Neutral trader harbours: a pier at the dock tile, a trading house on the closest land tile and a
/// neutral flag. Built once (traders never move). Presentation only.</summary>
public sealed partial class TraderRenderer : Node3D
{
    private static readonly Color Flag = new(0.92f, 0.92f, 0.95f);
    private static readonly Color FlagStripe = new(0.25f, 0.42f, 0.65f);

    public void Initialize(GameSimulation sim, TerrainHeights heights)
    {
        foreach (var t in sim.State.Traders.Values)
            AddChild(new MeshInstance3D { Name = $"Trader_{t.Id}", Mesh = Build(sim, heights, t.Dock) });
    }

    private static ArrayMesh Build(GameSimulation sim, TerrainHeights heights, TilePos dock)
    {
        var k = new MeshKit();
        var dockPos = new Vector3(dock.X + 0.5f, 0, dock.Y + 0.5f);
        var land = NearestLand(sim, dock, 6);
        var deck = TerrainHeights.WaterLevel + 0.12f;

        // Pier from the dock towards the land.
        var to = land is { } l ? new Vector3(l.X + 0.5f, 0, l.Y + 0.5f) : dockPos + new Vector3(0, 0, -1.5f);
        var dir = (to - dockPos).Normalized();
        var len = dockPos.DistanceTo(to);
        var steps = Mathf.Max(2, Mathf.CeilToInt(len / 0.5f));
        for (var i = 0; i <= steps; i++)
        {
            var p = dockPos + dir * (len * i / steps);
            k.Box(new Vector3(p.X, deck - 0.05f, p.Z), new Vector3(0.62f, 0.07f, 0.62f), Palette.Timber, Palette.Timber.Lightened(0.15f));
            if (i % 2 == 0) k.Cylinder(new Vector3(p.X + 0.3f, -0.6f, p.Z + 0.3f), 0.05f, 0.8f, Palette.TimberDark, 5);
        }
        // Dock platform with crates and a mooring post.
        k.Box(new Vector3(dockPos.X, deck - 0.05f, dockPos.Z), new Vector3(1.6f, 0.08f, 1.6f), Palette.Timber, Palette.Timber.Lightened(0.18f));
        foreach (var (dx, dz) in new[] { (-0.7f, -0.7f), (0.7f, -0.7f), (-0.7f, 0.7f), (0.7f, 0.7f) })
            k.Cylinder(new Vector3(dockPos.X + dx, -0.6f, dockPos.Z + dz), 0.07f, 0.85f, Palette.TimberDark, 6);
        k.Box(new Vector3(dockPos.X - 0.4f, deck, dockPos.Z + 0.35f), new Vector3(0.28f, 0.24f, 0.28f), Palette.Timber.Lightened(0.2f));
        k.Box(new Vector3(dockPos.X - 0.1f, deck, dockPos.Z + 0.45f), new Vector3(0.22f, 0.2f, 0.22f), Palette.Thatch);
        k.Cylinder(new Vector3(dockPos.X + 0.45f, deck, dockPos.Z - 0.4f), 0.07f, 0.28f, Palette.TimberDark, 6);

        // Trading house on land.
        var house = land is { } h ? new Vector3(h.X + 0.5f, heights.TileTop(h.X, h.Y), h.Y + 0.5f) : dockPos + new Vector3(0, deck, -1.6f);
        house -= dir * 0.2f;
        k.Box(house, new Vector3(1.5f, 0.7f, 1.2f), Palette.Plaster, Palette.Plaster);
        k.Box(house + new Vector3(0, 0, 0), new Vector3(1.56f, 0.12f, 1.26f), Palette.StoneDark);
        k.GableRoof(house + new Vector3(0, 0.7f, 0), 1.6f, 1.3f, 0.55f, Palette.RoofBlue);
        k.Box(house + new Vector3(0, 0, 0.61f), new Vector3(0.3f, 0.42f, 0.02f), Palette.TimberDark);
        // Flag
        var pole = house + new Vector3(0.95f, 0, -0.5f);
        k.Cylinder(pole, 0.035f, 2.0f, Palette.TimberDark, 5);
        k.Box(pole + new Vector3(0.27f, 1.62f, 0), new Vector3(0.5f, 0.32f, 0.02f), Flag);
        k.Box(pole + new Vector3(0.27f, 1.73f, 0), new Vector3(0.5f, 0.08f, 0.025f), FlagStripe);
        return k.ToMesh(Materials.VertexLit);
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
