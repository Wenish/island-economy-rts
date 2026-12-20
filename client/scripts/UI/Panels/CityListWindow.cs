using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-064: the player's settlements (Anno city list): name (renamable), island, residents per tier, average
/// happiness, Trading Post tier and residents' goods running low. "Go" moves the camera to the Trading Post.</summary>
public sealed partial class CityListWindow : UiWindow
{
    /// <summary>A residents' good counts as low below this stock.</summary>
    public const int LowStock = 10;

    private sealed class Row
    {
        public required int SettlementId;
        public required InlineName Name;
        public required Label Details, Warnings;
    }

    private VBoxContainer _list = null!;
    private Label _empty = null!;
    private readonly List<Row> _rows = new();
    private string _key = "";
    private readonly StringBuilder _sb = new(256);

    protected override void Build()
    {
        _empty = Small("No settlements yet. Found one with your ship on a free coast.", Palette.UiTextDim);
        Body.AddChild(_empty);
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(440, 260), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_list);
        Body.AddChild(scroll);
    }

    public override void Refresh()
    {
        var own = Sim.State.Settlements.Values.Where(s => s.OwnerId == Player).ToList();
        var key = string.Join(",", own.Select(s => s.Id));
        if (key != _key)
        {
            _key = key;
            Rebuild(own);
        }
        _empty.Visible = own.Count == 0;
        foreach (var row in _rows)
            if (Sim.State.Settlements.TryGetValue(row.SettlementId, out var s)) Update(row, s);
    }

    private void Rebuild(List<SettlementState> settlements)
    {
        ClearChildren(_list);
        _rows.Clear();
        foreach (var s in settlements)
        {
            var box = new VBoxContainer();
            box.AddThemeConstantOverride("separation", 1);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            var nameLabel = UiTheme.Label(s.Name, 15, new Color(1f, 0.9f, 0.65f));
            var name = InlineName.Create(nameLabel);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var id = s.Id;
            head.AddChild(name);
            head.AddChild(SmallButton("Go", () => Jump(id), "Move the camera to this settlement's Trading Post", 40));
            box.AddChild(head);
            var details = Small();
            details.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            details.CustomMinimumSize = new Vector2(420, 0);
            box.AddChild(details);
            var warnings = Small("", Palette.UiBad);
            warnings.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            warnings.CustomMinimumSize = new Vector2(420, 0);
            box.AddChild(warnings);
            box.AddChild(new HSeparator());
            _list.AddChild(box);
            _rows.Add(new Row { SettlementId = id, Name = name, Details = details, Warnings = warnings });
        }
    }

    private void Update(Row row, SettlementState s)
    {
        var id = s.Id;
        if (!row.Name.Editing) row.Name.Text = s.Name;
        row.Name.SetRename(s.Name, name => Actions.RenameSettlement(id, name));

        var perTier = new SortedDictionary<int, int>();
        long happinessSum = 0;
        var residents = 0;
        var needed = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var b in Sim.State.Buildings.Values)
        {
            if (b.SettlementId != s.Id || b.Residence is not { } r || b.IsRuin) continue;
            if (Sim.Content.FindTier(r.TierId) is not { } tier) continue;
            perTier[tier.Order] = perTier.GetValueOrDefault(tier.Order) + r.Residents;
            residents += r.Residents;
            happinessSum += (long)r.Happiness * r.Residents;
            if (r.Residents > 0)
                foreach (var need in tier.Needs)
                    if (need.Kind == NeedKind.Good)
                        foreach (var g in need.IsEitherOr ? need.Targets : [need.Target]) needed.Add(g);
        }

        _sb.Clear();
        var island = Sim.Map.GetIsland(s.IslandId);
        _sb.Append(island?.Name ?? s.IslandId);
        var tiers = Sim.Content.Balance.TradingPostTiers;
        var tierName = s.TradingPostTier >= 1 && s.TradingPostTier <= tiers.Count ? tiers[s.TradingPostTier - 1].Name : $"Trading Post {s.TradingPostTier}";
        _sb.Append("  ·  ").Append(tierName);
        _sb.Append("  ·  ").Append(residents).Append(" residents");
        if (residents > 0) _sb.Append(", happiness ").Append(happinessSum / residents);
        if (perTier.Count > 0)
        {
            _sb.Append('\n');
            var first = true;
            foreach (var (order, count) in perTier)
            {
                if (count == 0) continue;
                var t = Sim.Content.Tiers.FirstOrDefault(x => x.Order == order);
                if (!first) _sb.Append(", ");
                _sb.Append(t?.Name ?? "?").Append(' ').Append(count);
                first = false;
            }
        }
        var details = _sb.ToString();
        if (row.Details.Text != details) row.Details.Text = details;

        _sb.Clear();
        foreach (var g in Sim.Content.Goods)
        {
            if (!needed.Contains(g.Id) || s.GetAmount(g.Id) >= LowStock) continue;
            _sb.Append(_sb.Length == 0 ? "Running low: " : ", ").Append(g.Name).Append(' ').Append(s.GetAmount(g.Id));
        }
        var warnings = _sb.ToString();
        if (row.Warnings.Text != warnings) row.Warnings.Text = warnings;
        row.Warnings.Visible = warnings.Length > 0;
    }

    private void Jump(int settlementId)
    {
        if (!Sim.State.Settlements.TryGetValue(settlementId, out var s)) return;
        if (Sim.State.Buildings.TryGetValue(s.TradingPostBuildingId, out var tp) && Sim.Content.FindBuilding(tp.DefId) is { } def)
        {
            var (x, y) = Footprint.Center(tp.Origin, def.Footprint.Width, def.Footprint.Height, tp.Rotation);
            JumpTo(new Vector3((float)x, 0, (float)y));
            Selection.SelectBuilding(tp.Id);
        }
    }
}
