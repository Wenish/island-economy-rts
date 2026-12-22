using Godot;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.UI.Panels;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Route stops on the map while the trade route editor is open (F02): dashed brass legs between the stops in
/// order (the loop closes back to stop 1), a numbered brass marker on each stop's berth and a name label under it, a
/// warning sign on legs through known pirate waters. Drawn in screen space from the 3D camera, below every HUD panel,
/// ignores the mouse.</summary>
public sealed partial class RouteOverlay : Control
{
    private const float Marker = 32f;
    private readonly TradeRouteEditor _editor;
    private readonly List<(Vector2? Screen, string Name)> _points = new();
    private HashSet<int> _pirateLegs = new();
    private double _legTimer;
    private readonly StyleBoxFlat _label = UiStyles.Box(new Color(UiTokens.Surface, 0.95f), null, 0, 13);

    public RouteOverlay(TradeRouteEditor editor)
    {
        _editor = editor;
        Name = "RouteOverlay";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Process(double delta)
    {
        var show = _editor.Visible && _editor.Draft is { Stops.Count: > 0 };
        if (!show)
        {
            if (_points.Count > 0)
            {
                _points.Clear();
                QueueRedraw();
            }
            return;
        }
        var cam = GetViewport().GetCamera3D();
        if (cam is null) return;
        _points.Clear();
        foreach (var (world, name) in _editor.MapStops())
            _points.Add((world is { } w && !cam.IsPositionBehind(w) ? cam.UnprojectPosition(w) : null, name));
        _legTimer -= delta;
        if (_legTimer <= 0)
        {
            _legTimer = 0.5;
            _pirateLegs = _editor.PirateLegs();
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        var n = _points.Count;
        if (n == 0) return;
        var line = new Color(UiTokens.Brass, 0.95f);
        var shadow = new Color(0, 0, 0, 0.35f);
        for (var i = 0; i < n; i++)
        {
            if (n < 2 || (n == 2 && i == 1)) break;
            var next = (i + 1) % n;
            if (_points[i].Screen is not { } a || _points[next].Screen is not { } b) continue;
            var dir = (b - a).Normalized();
            var from = a + dir * (Marker / 2 + 2);
            var to = b - dir * (Marker / 2 + 2);
            if ((to - from).Dot(dir) <= 0) continue;
            DrawDashedLine(from + new Vector2(0, 1.5f), to + new Vector2(0, 1.5f), shadow, 3f, 10f, true, true);
            DrawDashedLine(from, to, line, 2.5f, 10f, true, true);
            if (_pirateLegs.Contains(i))
            {
                var mid = (a + b) / 2;
                DrawCircle(mid, 13, new Color(UiTokens.Surface, 0.95f), true, -1, true);
                var icon = UiIcons.Icon("warning", 18, Colors.White);
                if (icon is not null) DrawTextureRect(icon, new Rect2(mid - new Vector2(9, 9), new Vector2(18, 18)), false, UiTokens.Warning);
            }
        }
        var bold = UiFonts.Bold;
        var semi = UiFonts.SemiBold;
        for (var i = 0; i < n; i++)
        {
            if (_points[i].Screen is not { } p) continue;
            DrawCircle(p + new Vector2(0, 2), Marker / 2 + 1, shadow, true, -1, true);
            DrawCircle(p, Marker / 2, UiTokens.Brass, true, -1, true);
            DrawArc(p, Marker / 2 - 1, 0, Mathf.Tau, 40, UiTokens.OnBrass, 2f, true);
            var num = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var ns = bold.GetStringSize(num, HorizontalAlignment.Left, -1, 15);
            DrawString(bold, new Vector2(p.X - ns.X / 2, p.Y + bold.GetAscent(15) / 2 - 1), num, HorizontalAlignment.Left, -1, 15, UiTokens.OnBrass);

            var name = _points[i].Name;
            var ts = semi.GetStringSize(name, HorizontalAlignment.Left, -1, 13);
            var rect = new Rect2(p.X - ts.X / 2 - 12, p.Y + Marker / 2 + 10, ts.X + 24, 26);
            DrawStyleBox(_label, rect);
            DrawString(semi, new Vector2(rect.Position.X + 12, rect.Position.Y + 13 + semi.GetAscent(13) / 2 - 1), name, HorizontalAlignment.Left, -1, 13, UiTokens.Text);
        }
    }
}
