using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-064: the player's ships (Anno ship list): name (renamable), type, status (idle, sailing, on a route,
/// docked, for sale), cargo and health. "Go" selects the ship and moves the camera to it.</summary>
public sealed partial class ShipListWindow : UiWindow
{
    private sealed class Row
    {
        public required int ShipId;
        public required InlineName Name;
        public required Label Status;
        public required RichTextLabel Details;
    }

    private VBoxContainer _list = null!;
    private Label _summary = null!;
    private readonly List<Row> _rows = new();
    private string _key = "";
    private readonly StringBuilder _sb = new(256);

    protected override void Build()
    {
        _summary = Small("", Palette.UiTextDim);
        Body.AddChild(_summary);
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(440, 280), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_list);
        Body.AddChild(scroll);
    }

    public override void Refresh()
    {
        var own = Sim.State.Ships.Values.Where(s => s.OwnerId == Player).ToList();
        var key = string.Join(",", own.Select(s => s.Id));
        if (key != _key)
        {
            _key = key;
            Rebuild(own);
        }
        var summary = $"Ships {own.Count}/{FleetRules.FleetLimit(Sim, Player)} (fleet limit)";
        if (_summary.Text != summary) _summary.Text = summary;
        foreach (var row in _rows)
            if (Sim.State.Ships.TryGetValue(row.ShipId, out var ship)) Update(row, ship);
    }

    private void Rebuild(List<ShipState> ships)
    {
        ClearChildren(_list);
        _rows.Clear();
        foreach (var ship in ships)
        {
            var box = new VBoxContainer();
            box.AddThemeConstantOverride("separation", 0);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            var name = InlineName.Create(UiTheme.Label(ship.Name, 15, new Color(1f, 0.9f, 0.65f)));
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var status = Small();
            status.CustomMinimumSize = new Vector2(150, 0);
            status.HorizontalAlignment = HorizontalAlignment.Right;
            var id = ship.Id;
            head.AddChild(name);
            head.AddChild(status);
            head.AddChild(SmallButton("Go", () => Jump(id), "Select the ship and move the camera to it", 40));
            box.AddChild(head);
            var details = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, CustomMinimumSize = new Vector2(420, 0), MouseFilter = MouseFilterEnum.Pass };
            details.AddThemeFontSizeOverride("normal_font_size", 12);
            details.AddThemeColorOverride("default_color", Palette.UiText);
            box.AddChild(details);
            box.AddChild(new HSeparator());
            _list.AddChild(box);
            _rows.Add(new Row { ShipId = id, Name = name, Status = status, Details = details });
        }
    }

    private void Update(Row row, ShipState ship)
    {
        var id = ship.Id;
        if (!row.Name.Editing) row.Name.Text = ship.Name;
        row.Name.SetRename(ship.Name, name => Actions.RenameShip(id, name));

        var (status, color) = Status(ship);
        if (row.Status.Text != status) row.Status.Text = status;
        row.Status.AddThemeColorOverride("font_color", color);

        var def = Sim.Content.FindShip(ship.DefId);
        _sb.Clear();
        _sb.Append("[color=#bfae8f]").Append(def?.Name ?? ship.DefId).Append("[/color]   ");
        if (def is not null)
            _sb.Append(ship.Health < def.MaxHealth ? "[color=#f0c070]" : "[color=#bfae8f]").Append("Health ").Append(ship.Health).Append('/').Append(def.MaxHealth).Append("[/color]   ");
        var first = true;
        foreach (var slot in ship.Cargo)
        {
            if (slot.Resource is null || slot.Amount == 0) continue;
            _sb.Append(first ? "Cargo: " : ", ").Append(GameText.ResourceName(Sim, slot.Resource)).Append(' ').Append(slot.Amount);
            first = false;
        }
        if (first) _sb.Append("[color=#9a8f7a]Empty hold[/color]");
        var text = _sb.ToString();
        if (row.Details.Text != text) row.Details.Text = text;
    }

    /// <summary>Short status text with its colour: for sale, on a route (route name), docked, sailing or idle.</summary>
    private (string Text, Color Color) Status(ShipState s)
    {
        if (s.SalePrice > 0) return ($"For sale ({s.SalePrice:N0})", new Color(0.94f, 0.75f, 0.44f));
        if (s.TradeRouteId != 0 && Sim.State.TradeRoutes.TryGetValue(s.TradeRouteId, out var route))
        {
            var suffix = route.Paused ? " (paused)" : s.RouteSuspendedByManualOrder ? " (suspended)" : "";
            return ($"Route: {route.Name}{suffix}", new Color(0.62f, 0.82f, 1f));
        }
        if (s.DockedAtId != 0) return ($"Docked at {GameText.HarbourName(Sim, s.DockedAtId)}", Palette.UiGood);
        return s.Activity == ShipActivity.Idle ? ("Idle", Palette.UiTextDim) : (GameText.Activity(s.Activity), Palette.UiText);
    }

    private void Jump(int shipId)
    {
        if (!Sim.State.Ships.TryGetValue(shipId, out var ship)) return;
        Selection.SelectShip(shipId);
        JumpTo(new Vector3((float)ship.X, 0, (float)ship.Y));
    }
}
