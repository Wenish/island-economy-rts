using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-069: known pirate reviere as a crew-coloured hatched water overlay with a border ring (rumors only show
/// on the maps: their inexact circle would mislead at sea). Follows the "Pirate waters" switch; rebuilt only when the
/// local player's intel or the switch changes.</summary>
public sealed partial class PirateZoneRenderer : Node3D
{
    private const float Lift = 0.06f;
    private const float RingWidth = 0.6f;
    private const float StripeSpacing = 3f;
    private const float StripeWidth = 0.45f;
    private const int Segments = 96;

    private SimDriver _driver = null!;
    private MeshInstance3D _mesh = null!;
    private int _key = int.MinValue;
    private double _check;

    /// <summary>Known zones in the current mesh (tests / diagnostics).</summary>
    public int ZoneCount { get; private set; }

    public void Initialize(SimDriver driver)
    {
        _driver = driver;
        _mesh = new MeshInstance3D { Name = "PirateZones", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, MaterialOverride = Materials.Overlay };
        AddChild(_mesh);
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        if ((_check -= delta) > 0) return;
        _check = 0.5;
        var key = PirateView.Signature(_driver.Sim, _driver.LocalPlayerId);
        if (key == _key) return;
        _key = key;
        Rebuild();
    }

    private void Rebuild()
    {
        ZoneCount = 0;
        var zones = AppSettings.ShowPirateZones ? PirateView.Zones(_driver.Sim, _driver.LocalPlayerId) : new List<PirateZone>();
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var y = TerrainHeights.WaterLevel + Lift;
        foreach (var z in zones)
        {
            if (z.Level != PirateIntelLevel.Known) continue;
            ZoneCount++;
            var c = new Vector3(z.Center.X, y, z.Center.Y);
            var fill = z.Color with { A = 0.07f };
            for (var i = 0; i < Segments; i++)
            {
                Tri(st, c, Point(c, z.Radius, i), Point(c, z.Radius, i + 1), fill);
                var inner = z.Radius - RingWidth;
                Quad(st, Point(c, inner, i), Point(c, z.Radius, i), Point(c, z.Radius, i + 1), Point(c, inner, i + 1), z.Color with { A = 0.75f });
            }
            var stripe = z.Color with { A = 0.22f };
            var u = (z.Crew.Id & 1) == 0 ? new Vector3(1, 0, -1).Normalized() : new Vector3(1, 0, 1).Normalized();
            var n = new Vector3(-u.Z, 0, u.X);
            for (var t = -z.Radius + StripeSpacing; t < z.Radius - StripeWidth; t += StripeSpacing)
            {
                var h0 = Mathf.Sqrt(z.Radius * z.Radius - t * t);
                var t1 = t + StripeWidth;
                var h1 = Mathf.Sqrt(Mathf.Max(0, z.Radius * z.Radius - t1 * t1));
                Quad(st, c + n * t - u * h0, c + n * t + u * h0, c + n * t1 + u * h1, c + n * t1 - u * h1, stripe);
            }
        }
        _mesh.Mesh = ZoneCount > 0 ? st.Commit() : null;
    }

    private static Vector3 Point(Vector3 c, float r, int i)
    {
        var a = Mathf.Tau * i / Segments;
        return c + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
    }

    private static void Tri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        st.SetColor(color); st.AddVertex(a);
        st.SetColor(color); st.AddVertex(b);
        st.SetColor(color); st.AddVertex(c);
    }

    private static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        Tri(st, a, b, c, color);
        Tri(st, a, c, d, color);
    }
}
