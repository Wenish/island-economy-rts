using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-069/DD-070: known pirate reviere as a crew-coloured water tint (row runs of the revier mask) with a band
/// along the coast-following border segments (rumors only show on the maps: their inexact circle would mislead at sea).
/// Follows the "Pirate waters" switch; rebuilt only when the local player's intel, a revier or the switch changes.</summary>
public sealed partial class PirateZoneRenderer : Node3D
{
    private const float Lift = 0.06f;
    private const float RingWidth = 0.22f;
    private const float DashLength = 1.5f;
    private const float DashGap = 1.5f;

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
            if (z.Level != PirateIntelLevel.Known || z.Mask is not { } mask) continue;
            ZoneCount++;
            // Fill: one quad per row run of revier water (overlapping reviere blend into a stronger tint).
            var fill = z.Color with { A = 0.03f };
            foreach (var (row, x0, x1) in mask.WaterRuns)
                Quad(st, new Vector3(x0, y, row), new Vector3(x1 + 1, y, row), new Vector3(x1 + 1, y, row + 1), new Vector3(x0, y, row + 1), fill);
            // Border: a thin dashed band along each merged border segment, nudged above the fill.
            var line = z.Color with { A = 0.28f };
            var ly = y + 0.01f;
            var step = DashLength + DashGap;
            for (var i = 0; i + 1 < mask.Border.Length; i += 2)
            {
                var (a, b) = (mask.Border[i], mask.Border[i + 1]);
                var a3 = new Vector3(a.X, ly, a.Y);
                var b3 = new Vector3(b.X, ly, b.Y);
                var delta = b3 - a3;
                var len = delta.Length();
                if (len <= 0.001f) continue;
                var dir = delta / len;
                var off = a.Y == b.Y ? new Vector3(0, 0, RingWidth * 0.5f) : new Vector3(RingWidth * 0.5f, 0, 0);
                for (var d = 0f; d < len; d += step)
                {
                    var p0 = a3 + dir * d;
                    var p1 = a3 + dir * MathF.Min(d + DashLength, len);
                    Quad(st, p0 - off, p1 - off, p1 + off, p0 + off, line);
                }
            }
        }
        _mesh.Mesh = ZoneCount > 0 ? st.Commit() : null;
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
