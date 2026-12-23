using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Life without meaning for the rules: gulls over the coasts. Places follow from the map, the flight is in the
/// shader, so this costs one draw call.</summary>
public sealed partial class AmbientRenderer : Node3D
{
    /// <summary>One flock per this many beach tiles.</summary>
    private const int TilesPerFlock = 45;
    /// <summary>Beyond this camera zoom gulls are only white dots.</summary>
    private const float MaxZoom = 60f;

    private MultiMeshInstance3D _gulls = null!;

    public void Initialize(SimDriver driver)
    {
        var map = driver.Sim.Map;
        var flight = new List<(Transform3D, Color)>();
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
        {
            if (map.GetTerrain(x, y) != TerrainType.Beach || TerrainHeights.Hash01(x, y, 71) * TilesPerFlock >= 1f) continue;
            var count = 2 + (int)(TerrainHeights.Hash01(x, y, 72) * 3f);
            for (var i = 0; i < count; i++)
            {
                var at = new Vector3(x + 0.5f + i * 0.4f, 2.4f + 0.5f * i, y + 0.5f - i * 0.3f);
                flight.Add((new Transform3D(Basis.Identity, at), new Color(TerrainHeights.Hash01(x, y, 73 + i), 1.8f + 2.2f * TerrainHeights.Hash01(x, y, 83 + i), 1.1f, TerrainHeights.Hash01(x, y, 74))));
            }
        }
        _gulls = NatureRenderer.NewMultiMesh("Gulls", EffectMeshes.Gull());
        _gulls.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        _gulls.ExtraCullMargin = 6f;
        AddChild(_gulls);
        NatureRenderer.Fill(_gulls.Multimesh, flight);
    }

    public override void _Process(double delta)
    {
        if (_gulls is not null) _gulls.Visible = (GetViewport().GetCamera3D()?.Size ?? 0f) < MaxZoom;
    }
}
