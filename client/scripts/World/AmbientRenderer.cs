using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Life without meaning for the rules: gulls over the coasts. Places follow from the map, the flight is in the
/// shader, so they cost no work per frame.</summary>
public sealed partial class AmbientRenderer : Node3D
{
    /// <summary>One flock per this many beach tiles.</summary>
    private const int TilesPerFlock = 45;
    private const int Chunk = 64;

    private readonly Node3D _gulls = new() { Name = "Gulls" };

    public void Initialize(SimDriver driver)
    {
        var map = driver.Sim.Map;
        var flights = new SortedDictionary<int, List<(Transform3D, Color)>>();
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
        {
            if (map.GetTerrain(x, y) != TerrainType.Beach || TerrainHeights.Hash01(x, y, 71) * TilesPerFlock >= 1f) continue;
            var count = 2 + (int)(TerrainHeights.Hash01(x, y, 72) * 3f);
            var chunk = y / Chunk * 1024 + x / Chunk;
            if (!flights.TryGetValue(chunk, out var flight)) flights.Add(chunk, flight = new());
            for (var i = 0; i < count; i++)
            {
                var at = new Vector3(x + 0.5f + i * 0.4f, 2.4f + 0.5f * i, y + 0.5f - i * 0.3f);
                flight.Add((new Transform3D(Basis.Identity, at), new Color(TerrainHeights.Hash01(x, y, 73 + i), 1.8f + 2.2f * TerrainHeights.Hash01(x, y, 83 + i), 1.1f, TerrainHeights.Hash01(x, y, 74))));
            }
        }
        AddChild(_gulls);
        foreach (var (chunk, flight) in flights)
        {
            var node = NatureRenderer.NewMultiMesh($"Gulls_{chunk}", EffectMeshes.Gull());
            node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            node.ExtraCullMargin = 6f;
            _gulls.AddChild(node);
            NatureRenderer.Fill(node.Multimesh, flight);
        }
    }

    public override void _Process(double delta)
    {
        ViewDetail.Update(this);
        _gulls.Visible = !ViewDetail.Gulls.Gone;
    }
}
