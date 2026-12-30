using System.Text;
using Godot;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>E01 Economy, goods: per good stock, capacity, produced, used, import, export, balance and a 30 minute stock
/// trend for the scope ("per minute, last 5 minutes" from <see cref="EconomyHistory"/>). Rows sort by balance with
/// deficits first, headers sort, chips filter. The detail pane explains the selected good: who needs it, the
/// production chain with its state, what covers a deficit and who sells it. The primary follows the selected deficit
/// (Go to the blocked building, Build the missing one).</summary>
public sealed partial class GoodsPage : EconomyPage
{
    private const string CoinsId = "coins";

    private enum Filter { All, Deficit, Building, Needs, Raw, Intermediate }

    /// <summary>One table line.</summary>
    private sealed record Line(string Id, ResourceDefinition? Good, string Name, double Stock, int Capacity, GoodsFlows Flows,
        GoodsState State, double? MinutesLeft, bool Active)
    {
        public double Balance => Flows.Balance;
        public bool Deficit => Balance < -0.05;
    }

    // Column widths (E01): name flexible, then stock .. trend. Gaps keep the frame's right edges.
    private static readonly int[] WideWidths = [70, 80, 90, 80, 80, 80, 90, 72];
    // The window is only 1296 wide at 1280 x 720: just enough for each heading with its sort mark, the rest goes to the name.
    private static readonly int[] NarrowWidths = [58, 72, 78, 58, 62, 62, 70, 72];
    private const float NarrowBelow = 1400;
    private int[] Widths => Size.X < NarrowBelow ? NarrowWidths : WideWidths;
    private readonly List<Control> _headerColumns = [];
    private static readonly int[] GapsBefore = [0, 6, 16, 6, 16, 6, 20, 24];
    private static readonly string[] Headers = ["Stock", "Capacity", "Produced", "Used", "Import", "Export", "Balance", "Trend"];

    private readonly Dictionary<string, RowView> _rows = new(StringComparer.Ordinal);
    private readonly List<Line> _lines = new();
    private readonly List<string> _order = new();
    private readonly Dictionary<string, List<BuildingDefinition>> _producers = new(StringComparer.Ordinal);
    private ScrollRegion _list = null!;
    private Filter _filter = Filter.All;
    private int _sortColumn = -1; // -1 = balance, deficits first
    private bool _sortAscending;
    private readonly List<(KitLabel Label, TextureRect Mark)> _headerCells = new();
    private string? _selected;
    private bool _userSelected;
    private string _orderKey = "";
    private long _orderTick = -2;

    // Detail pane.
    private VBoxContainer _detail = null!;
    private KitButton _primary = null!, _trade = null!;
    private KitLabel _reason = null!;
    private string _detailKey = "";
    private Action? _primaryAction;

    public override KitButton? Primary => _primary;

    protected override void Build()
    {
        foreach (var def in Sim.Content.Buildings)
        {
            if (def.FactionOnly is not null || def.IsSettlementCore || def.Recipe is not { } recipe) continue;
            foreach (var o in recipe.Outputs)
            {
                if (!_producers.TryGetValue(o.Resource, out var list)) _producers[o.Resource] = list = new();
                if (!list.Contains(def)) list.Add(def);
            }
        }

        var split = Ui.HBox(0);
        split.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(split);

        // ---- table column
        var left = Ui.VBox(0);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        split.AddChild(Ui.Pad(left, 16, 17, 20, 0));
        left.GetParent<Control>().SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var filters = Ui.HBox(8);
        var group = new ButtonGroup();
        foreach (var f in Enum.GetValues<Filter>())
        {
            var chip = Ui.Chip(f.ToString(), f == _filter, group);
            var filter = f;
            chip.Pressed += () => { _filter = filter; _orderKey = ""; Refresh(); };
            filters.AddChild(chip);
        }
        filters.AddChild(Ui.Spacer());
        var note = Ui.Text("Per minute, last 5 minutes", TextStyle.Caption);
        note.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        filters.AddChild(note);
        left.AddChild(Ui.Pad(filters, 12, 0, 16, 0));
        left.AddChild(Ui.Gap(0, 18));
        left.AddChild(BuildHeader());
        left.AddChild(Ui.Divider());
        left.AddChild(Ui.Gap(0, 7));
        _list = new ScrollRegion(4);
        left.AddChild(_list);

        // ---- detail pane
        split.AddChild(Ui.VDivider(0));
        split.GetChild<Control>(split.GetChildCount() - 1).SizeFlagsVertical = SizeFlags.Fill;
        var pane = new PanelContainer { CustomMinimumSize = new Vector2(423, 0), SizeFlagsVertical = SizeFlags.ExpandFill };
        pane.AddThemeStyleboxOverride("panel", UiStyles.Box(new Color(UiTokens.Surface2, 0.5f), null, 0, 0, 24, 0));
        var paneCol = Ui.VBox(0);
        pane.AddChild(paneCol);
        var scroll = new ScrollRegion(0);
        _detail = scroll.Content;
        paneCol.AddChild(Ui.Pad(scroll, 0, 22, 0, 12));
        scroll.GetParent<Control>().SizeFlagsVertical = SizeFlags.ExpandFill;
        _reason = Ui.Text("", TextStyle.Small, UiTokens.Text3);
        _reason.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _reason.Visible = false;
        paneCol.AddChild(_reason);
        var footer = Ui.HBox(10);
        _primary = Ui.Btn("Go to", ButtonKind.Primary, () => _primaryAction?.Invoke());
        _primary.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _primary.Ellipsis = true;
        footer.AddChild(_primary);
        _trade = Ui.Secondary("Trade offers", OpenTradeOffers);
        _trade.CustomMinimumSize = new Vector2(145, _trade.CustomMinimumSize.Y);
        _trade.Tip = new TooltipSpec("Trade offers", "Set which goods this island buys from and sells to visiting ships.");
        footer.AddChild(_trade);
        paneCol.AddChild(Ui.Pad(footer, 0, 8, 0, 28));
        split.AddChild(pane);
        Resized += ApplyWidths;
    }

    private void ApplyWidths()
    {
        var widths = Widths;
        for (var i = 0; i < widths.Length; i++) _headerColumns[i].CustomMinimumSize = new Vector2(widths[i], 0);
        foreach (var row in _rows.Values) row.SetWidths(widths);
    }

    private Control BuildHeader()
    {
        var row = Ui.HBox(0);
        row.CustomMinimumSize = new Vector2(0, 22);
        row.AddChild(Ui.Gap(12));
        row.AddChild(HeaderCell("Good", 0, HorizontalAlignment.Left, -1, true));
        var widths = Widths;
        for (var i = 0; i < widths.Length; i++)
        {
            row.AddChild(Ui.Gap(GapsBefore[i]));
            var cell = HeaderCell(Headers[i], i + 1, i == widths.Length - 1 ? HorizontalAlignment.Left : HorizontalAlignment.Right, widths[i], i < widths.Length - 1);
            _headerColumns.Add(cell);
            row.AddChild(cell);
        }
        row.AddChild(Ui.Gap(20));
        return Ui.Pad(row, 0, 0, 0, 6);
    }

    private Control HeaderCell(string text, int column, HorizontalAlignment align, int width, bool sortable)
    {
        var label = Ui.Overline(text, small: true);
        label.VerticalAlignment = VerticalAlignment.Center;
        var mark = Ui.Icon("chevronDown", 12, UiTokens.Text2);
        mark.Visible = false;
        mark.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var cell = Ui.HBox(4);
        cell.Alignment = align == HorizontalAlignment.Right ? BoxContainer.AlignmentMode.End : BoxContainer.AlignmentMode.Begin;
        if (align == HorizontalAlignment.Right) { cell.AddChild(mark); cell.AddChild(label); }
        else { cell.AddChild(label); cell.AddChild(mark); }
        if (width > 0) cell.CustomMinimumSize = new Vector2(width, 0);
        else { cell.SizeFlagsHorizontal = SizeFlags.ExpandFill; cell.CustomMinimumSize = new Vector2(120, 0); }
        if (column is 5 or 6)
        {
            label.Tip = new TooltipSpec("Import and Export",
                "Goods your ships bring to or take from this scope per minute. Moving Wool from one of your islands to another counts as export there and import here.",
                "All islands: only trade with other players and traders counts.");
            label.MouseFilter = MouseFilterEnum.Pass;
        }
        if (sortable)
        {
            cell.MouseFilter = MouseFilterEnum.Stop;
            cell.MouseDefaultCursorShape = CursorShape.PointingHand;
            if (column is not (5 or 6)) cell.TooltipText = "Sort by " + text.ToLowerInvariant();
            cell.GuiInput += e =>
            {
                if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
                Core.SoundFx.ControlClick();
                if (_sortColumn == column) _sortAscending = !_sortAscending;
                else { _sortColumn = column; _sortAscending = column == 0; }
                PaintHeader();
                _orderKey = "";
                Refresh();
            };
        }
        _headerCells.Add((label, mark));
        return cell;
    }

    private void PaintHeader()
    {
        for (var i = 0; i < _headerCells.Count; i++)
        {
            var (label, mark) = _headerCells[i];
            var active = i == _sortColumn;
            Ui.Tint(label, active ? UiTokens.Text2 : UiTokens.Text3);
            mark.Visible = active;
            mark.FlipV = _sortAscending;
        }
    }

    public override void OnScopeChanged()
    {
        _userSelected = false;
        _orderKey = "";
        _detailKey = "";
    }

    // ---------------------------------------------------------------- data

    private void ComputeLines()
    {
        _lines.Clear();
        var history = W.History;
        var settlements = Sim.State.Settlements.Values.Where(s => s.OwnerId == Player && W.InScope(s.Id)).ToList();
        var capacity = settlements.Sum(s => s.Capacity);
        foreach (var good in Sim.Content.Goods)
        {
            var stock = 0;
            foreach (var s in settlements) stock += s.GetAmount(good.Id);
            var flows = history.Flows(W.Scope, history.GoodIndex(good.Id));
            var active = stock > 0 || flows.Produced > 0.01 || flows.Used > 0.01 || flows.Import > 0.01 || flows.Export > 0.01;
            if (!good.Tradable && !active) continue;
            var info = GoodsStock.Classify(good, stock, capacity, flows.Produced, flows.Used, flows.Balance);
            _lines.Add(new Line(good.Id, good, good.Name, stock, capacity, flows, info.State, info.MinutesLeft, active));
        }
        if (W.Scope == 0 && Sim.State.Players.TryGetValue(Player, out var player))
        {
            var r = FinanceRules.GetRates(Sim, Player);
            var flows = new GoodsFlows(r.Taxes, r.BuildingUpkeep + r.ShipUpkeep + r.MilitaryUpkeep, r.TradeIncome, r.TradeExpense);
            _lines.Add(new Line(CoinsId, null, "Coins", player.Treasury, 0, flows, GoodsState.Normal, null, true));
        }
    }

    private bool Passes(Line l) => _filter switch
    {
        Filter.Deficit => l.Good is not null && (l.Deficit || l.State is GoodsState.Empty or GoodsState.EmptySoon or GoodsState.Low),
        Filter.Building => l.Good?.Category == ResourceCategory.Construction,
        Filter.Needs => l.Good?.Category == ResourceCategory.Consumer,
        Filter.Raw => l.Good?.Category == ResourceCategory.Raw,
        Filter.Intermediate => l.Good?.Category == ResourceCategory.Intermediate,
        _ => true,
    };

    private IEnumerable<Line> Sorted(IEnumerable<Line> lines)
    {
        var goods = lines.Where(l => l.Good is not null).ToList();
        IEnumerable<Line> sorted;
        if (_sortColumn < 0)
        {
            sorted = goods
                .OrderBy(l => l.Deficit ? 0 : l.Active ? 1 : 2)
                .ThenBy(l => l.Active ? l.Balance : 0)
                .ThenBy(l => l.Good!.Order);
        }
        else
        {
            Func<Line, IComparable> key = _sortColumn switch
            {
                0 => l => l.Name,
                1 => l => l.Stock,
                2 => l => l.Capacity,
                3 => l => l.Flows.Produced,
                4 => l => l.Flows.Used,
                5 => l => l.Flows.Import,
                6 => l => l.Flows.Export,
                _ => l => l.Balance,
            };
            var ordered = _sortAscending ? goods.OrderBy(key) : goods.OrderByDescending(key);
            sorted = ordered.ThenBy(l => l.Good!.Order);
        }
        // Coins always last.
        return sorted.Concat(lines.Where(l => l.Good is null));
    }

    // ---------------------------------------------------------------- refresh

    public override void Refresh()
    {
        ComputeLines();
        var samples = W.History.Samples;
        var tick = samples.Count > 0 ? samples[^1].Tick : -1;
        var visible = _lines.Where(Passes).ToList();
        var key = $"{_filter}:{_sortColumn}:{_sortAscending}:{W.Scope}:" + string.Join(",", visible.Select(l => l.Id));
        // Re-sort only when a new sample arrived or the view changed, so rows do not jump under the cursor.
        if (_orderKey.Length == 0 || tick != _orderTick || !SameSet(key))
        {
            _orderTick = tick;
            _order.Clear();
            _order.AddRange(Sorted(visible).Select(l => l.Id));
            _orderKey = key;
            ApplyOrder();
        }
        var trendIndex = new Dictionary<string, Line>(StringComparer.Ordinal);
        foreach (var l in _lines) trendIndex[l.Id] = l;
        foreach (var id in _order)
            if (_rows.TryGetValue(id, out var row) && trendIndex.TryGetValue(id, out var line)) row.Update(line, Trend(line));

        // Until the player picks a row, the detail follows the most urgent good.
        if (_selected is null || !_order.Contains(_selected) || (!_userSelected && _order.Count > 0 && _selected != _order[0])) Select(_order.Count > 0 ? _order[0] : null);
        RefreshDetail(_selected is not null && trendIndex.TryGetValue(_selected, out var sel) ? sel : null);
    }

    private bool SameSet(string key)
    {
        var a = _orderKey.Split(':');
        var b = key.Split(':');
        return a.Length == b.Length && a.Take(a.Length - 1).SequenceEqual(b.Take(b.Length - 1))
            && a[^1].Split(',').OrderBy(x => x).SequenceEqual(b[^1].Split(',').OrderBy(x => x));
    }

    private double[] Trend(Line l)
    {
        if (l.Good is null) return W.History.Samples.Select(s => (double)s.Treasury).ToArray();
        return W.History.StockSeries(W.Scope, W.History.GoodIndex(l.Id));
    }

    private void ApplyOrder()
    {
        foreach (var r in _rows.Values) r.Visible = false;
        var index = 0;
        foreach (var id in _order)
        {
            if (!_rows.TryGetValue(id, out var row))
            {
                var line = _lines.First(l => l.Id == id);
                row = new RowView(this, id, line.Id, line.Name);
                _rows[id] = row;
                _list.Content.AddChild(row);
            }
            row.Visible = true;
            _list.Content.MoveChild(row, index++);
        }
    }

    private void Select(string? id)
    {
        _selected = id;
        foreach (var (rid, row) in _rows) row.Selected = rid == id;
        _detailKey = "";
    }

    // ---------------------------------------------------------------- detail

    private sealed class Step
    {
        public required BuildingDefinition Def;
        public int Built, Constructing, NoRoad, Waiting, Full, Paused, Broken;
        public int FocusId, ProblemId;
        public readonly SortedSet<string> WaitingFor = new(StringComparer.Ordinal);
        public bool Unlocked;
        public string? UnlockText;
        public bool HasProblem => Built == 0 || NoRoad > 0 || Waiting > 0 || Broken > 0 || Paused > 0;
    }

    private void RefreshDetail(Line? line)
    {
        if (line is null)
        {
            if (_detailKey == "none") return;
            _detailKey = "none";
            Clear(_detail);
            _detail.AddChild(Ui.Paragraph("Pick a good on the left to see where it comes from and what to do about a shortage.", TextStyle.Small, UiTokens.Text3));
            SetPrimary("Go to", null, null, "Select a good first.");
            return;
        }
        if (line.Good is null) { CoinsDetail(line); return; }
        var good = line.Good;
        var chain = Chain(good);
        var sb = new StringBuilder();
        sb.Append(line.Id).Append(W.Scope).Append(Math.Round(line.Balance, 1)).Append(line.State).Append(line.MinutesLeft is { } ml ? GoodsStock.Minutes(ml) : -1)
            .Append(Math.Round(line.Flows.Used, 1)).Append(line.Stock > 0);
        foreach (var s in chain) sb.Append('|').Append(s.Def.Id).Append(s.Built).Append(s.Constructing).Append(s.NoRoad).Append(s.Waiting).Append(s.Full)
            .Append(s.Paused).Append(s.Broken).Append(string.Join(",", s.WaitingFor)).Append(s.Unlocked).Append(s.FocusId).Append(s.ProblemId);
        var sellers = Sellers(good);
        foreach (var x in sellers) sb.Append('|').Append(x.Title).Append(x.Note).Append(x.Price);
        var key = sb.ToString();
        if (key == _detailKey) return;
        _detailKey = key;
        Clear(_detail);

        // Head: icon, name, who needs it.
        var head = Ui.HBox(12);
        var icon = Ui.Goods(good.Id, 48);
        icon.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        head.AddChild(icon);
        var names = Ui.VBox(0);
        var title = Ui.Text(good.Name, TextStyle.DetailHeading, ellipsis: true);
        title.AddThemeFontOverride("font", UiFonts.SpectralSemiBold);
        names.AddChild(title);
        names.AddChild(Ui.Text(Purpose(good), TextStyle.Small, ellipsis: true));
        names.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(names);
        _detail.AddChild(head);
        _detail.AddChild(Ui.Gap(0, 20));

        // State: pill and one sentence.
        var state = Ui.HBox(12);
        var (pillText, tone) = line.Deficit ? ($"Deficit {EconomyWindow.Rate1(-line.Balance)} / min", Tone.Danger)
            : line.Balance > 0.05 ? ($"Surplus {EconomyWindow.Rate1(line.Balance)} / min", Tone.Success)
            : line.Active ? ("Balanced", Tone.Neutral) : ("Not in use", Tone.Neutral);
        state.AddChild(Ui.Status(pillText, tone));
        var (sentence, color) = StateSentence(line);
        var sent = Ui.Text(sentence, TextStyle.Secondary, color, ellipsis: true);
        sent.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        state.AddChild(sent);
        _detail.AddChild(state);
        _detail.AddChild(Ui.Gap(0, 24));

        // Production chain.
        _detail.AddChild(Ui.Overline($"Production chain on {W.ScopeName}", small: true));
        _detail.AddChild(Ui.Gap(0, 8));
        if (chain.Count == 0) _detail.AddChild(Ui.Paragraph($"No building of yours makes {good.Name}. Buy it from traders or other players.", TextStyle.Small, UiTokens.Text3));
        else _detail.AddChild(ChainView(chain));

        // What covers the deficit.
        if (line.Deficit && chain.Count > 0)
        {
            _detail.AddChild(Ui.Gap(0, 24));
            _detail.AddChild(Ui.Overline("To cover the deficit", small: true));
            _detail.AddChild(Ui.Gap(0, 10));
            var checks = Ui.VBox(10);
            foreach (var c in CoverChecks(line, chain)) checks.AddChild(c);
            _detail.AddChild(checks);
            if (Outlook(line, chain) is { } outlook)
            {
                _detail.AddChild(Ui.Gap(0, 6));
                _detail.AddChild(Ui.Pad(Ui.Paragraph(outlook, TextStyle.Caption, UiTokens.Text3), 26, 0, 0, 0));
            }
        }

        // Who sells it.
        if (good.Tradable)
        {
            _detail.AddChild(Ui.Gap(0, 24));
            _detail.AddChild(Ui.Divider());
            _detail.AddChild(Ui.Gap(0, 14));
            _detail.AddChild(Ui.Overline("Buy instead", small: true));
            _detail.AddChild(Ui.Gap(0, 8));
            if (sellers.Count == 0) _detail.AddChild(Ui.Paragraph($"Nobody sells {good.Name} right now.", TextStyle.Small, UiTokens.Text3));
            var list = Ui.VBox(8);
            foreach (var s in sellers) list.AddChild(SellerRow(s));
            _detail.AddChild(list);
        }

        UpdatePrimary(line, chain);
    }

    private void CoinsDetail(Line line)
    {
        var key = $"coins|{Math.Round(line.Balance)}";
        if (key == _detailKey) return;
        _detailKey = key;
        Clear(_detail);
        var head = Ui.HBox(12);
        head.AddChild(Ui.Goods(CoinsId, 48));
        var names = Ui.VBox(0);
        var title = Ui.Text("Coins", TextStyle.DetailHeading);
        title.AddThemeFontOverride("font", UiFonts.SpectralSemiBold);
        names.AddChild(title);
        names.AddChild(Ui.Text("Shared by all your islands", TextStyle.Small));
        head.AddChild(names);
        _detail.AddChild(head);
        _detail.AddChild(Ui.Gap(0, 20));
        var tone = line.Balance >= 0 ? Tone.Success : Tone.Danger;
        _detail.AddChild(Ui.Status($"Net {EconomyWindow.Signed(line.Balance)} / min", tone));
        _detail.AddChild(Ui.Gap(0, 16));
        _detail.AddChild(Ui.Paragraph("Produced are taxes, used is upkeep of buildings, ships and soldiers. Import and export are coins from and for trade.", TextStyle.Small));
        _detail.AddChild(Ui.Gap(0, 8));
        _detail.AddChild(Ui.Paragraph("The Finance tab shows the history and sets the tax rates.", TextStyle.Small, UiTokens.Text3));
        SetPrimary("Open Finance", null, () => W.ShowTab(EconomyTab.Finance), null);
    }

    private string Purpose(ResourceDefinition good)
    {
        var growth = new List<string>();
        var upgrade = new List<string>();
        var like = new List<string>();
        foreach (var tier in Sim.Content.Tiers.OrderBy(t => t.Order))
        {
            if (tier.FactionOnly is not null) continue;
            foreach (var need in tier.Needs)
            {
                if (need.Kind != NeedKind.Good || !(need.IsEitherOr ? need.Targets.Contains(good.Id) : need.Target == good.Id)) continue;
                (need.RequiredForGrowth ? growth : need.RequiredForUpgrade ? upgrade : like).Add(tier.Name);
            }
        }
        if (growth.Count > 0) return $"{Join(growth)} need it to grow";
        if (upgrade.Count > 0) return $"{Join(upgrade)} need it to advance";
        if (like.Count > 0) return $"{Join(like)} like to have it";
        var outputs = Sim.Content.Buildings
            .Where(b => b.FactionOnly is null && b.Recipe is { } r && r.Inputs.Any(i => i.Resource == good.Id))
            .SelectMany(b => b.Recipe!.Outputs.Select(o => Sim.Content.FindResource(o.Resource)?.Name ?? o.Resource))
            .Distinct().Take(2).ToList();
        if (good.Category == ResourceCategory.Construction) return outputs.Count > 0 ? $"Building material, also makes {Join(outputs)}" : "Building material";
        if (outputs.Count > 0) return $"Used to make {Join(outputs)}";
        return "Sold to traders";
    }

    private static string Join(IReadOnlyList<string> names) =>
        names.Count <= 1 ? string.Join("", names) : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];

    private (string, Color) StateSentence(Line l)
    {
        var scope = W.Scope == 0 ? "Your islands" : W.ScopeName;
        var verb = W.Scope == 0 ? "run" : "runs";
        if (l.Deficit)
        {
            if (l.Stock <= 0) return ($"{scope} {(W.Scope == 0 ? "have" : "has")} none left", UiTokens.DangerText);
            if (l.MinutesLeft is { } m) return ($"{scope} {verb} out in about {GoodsStock.Minutes(m)} min", UiTokens.DangerText);
            return ("Stock falls", UiTokens.DangerText);
        }
        if (l.State == GoodsState.Full) return ("Storage is full, more is wasted", UiTokens.Focus);
        if (l.Balance > 0.05) return ($"Stock grows by {EconomyWindow.Rate1(l.Balance)} t / min", UiTokens.Text2);
        if (l.Active) return ("Production covers the use", UiTokens.Text2);
        return ($"Nobody makes or uses it on {W.ScopeName} yet", UiTokens.Text3);
    }

    /// <summary>Production chain of <paramref name="good"/>, raw producer first: the producer with the most buildings in
    /// scope, then upstream along the input with the lowest stock (the likely bottleneck), at most three steps.</summary>
    private List<Step> Chain(ResourceDefinition good)
    {
        var steps = new List<Step>();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var b in Sim.State.Buildings.Values)
            if (b.OwnerId == Player && W.InScope(b.SettlementId) && !b.IsRuin) counts[b.DefId] = counts.GetValueOrDefault(b.DefId) + 1;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var target = good.Id;
        while (steps.Count < 3 && _producers.TryGetValue(target, out var defs) && defs.Count > 0)
        {
            var def = defs
                .OrderByDescending(d => counts.GetValueOrDefault(d.Id))
                .ThenByDescending(d => ConstructionRules.IsUnlocked(Sim, Player, d))
                .ThenBy(d => d.Recipe!.Inputs.Count)
                .First();
            if (!seen.Add(def.Id)) break;
            steps.Insert(0, StepOf(def));
            var inputs = def.Recipe!.Inputs;
            if (inputs.Count == 0) break;
            target = inputs.OrderBy(i => ScopeStock(i.Resource)).First().Resource;
        }
        return steps;
    }

    private int ScopeStock(string resource)
    {
        var n = 0;
        foreach (var s in Sim.State.Settlements.Values)
            if (s.OwnerId == Player && W.InScope(s.Id)) n += s.GetAmount(resource);
        return n;
    }

    private Step StepOf(BuildingDefinition def)
    {
        var step = new Step { Def = def, Unlocked = ConstructionRules.IsUnlocked(Sim, Player, def) };
        if (!step.Unlocked) step.UnlockText = UnlockText(def);
        foreach (var b in Sim.State.Buildings.Values)
        {
            if (b.OwnerId != Player || b.DefId != def.Id || !W.InScope(b.SettlementId) || b.IsRuin) continue;
            if (b.Construction != ConstructionState.Completed) { step.Constructing++; if (step.FocusId == 0) step.FocusId = b.Id; continue; }
            step.Built++;
            if (step.FocusId == 0) step.FocusId = b.Id;
            var problem = true;
            if (b.Status == ProductionStatus.NoRoad || (def.RequiresRoad && !b.IsRoadConnected)) step.NoRoad++;
            else if (b.Status == ProductionStatus.MissingInput)
            {
                step.Waiting++;
                foreach (var input in def.Recipe?.Inputs ?? [])
                    if (b.InputStorage.GetOrDefault(input.Resource) < input.Amount) step.WaitingFor.Add(Sim.Content.FindResource(input.Resource)?.Name ?? input.Resource);
            }
            else if (b.Status == ProductionStatus.Disabled) step.Paused++;
            else if (b.Status is ProductionStatus.MissingFertility or ProductionStatus.MissingResource or ProductionStatus.Burning or ProductionStatus.Depleted) step.Broken++;
            else if (b.Status == ProductionStatus.OutputFull) { step.Full++; problem = false; }
            else problem = false;
            if (problem && step.ProblemId == 0) step.ProblemId = b.Id;
        }
        return step;
    }

    private string UnlockText(BuildingDefinition def)
    {
        if (def.Unlock is { } u)
        {
            var tier = Sim.Content.FindTier(u.TierId)?.Name ?? u.TierId;
            return $"{u.MinResidents} {tier}";
        }
        return def.RequiresMonumentUnlock ? "the monument" : "later";
    }

    private (string Text, Color Color) StepStatus(Step s)
    {
        if (s.Built == 0)
        {
            if (s.Constructing > 0) return ($"{s.Constructing} under construction", UiTokens.Text2);
            return s.Unlocked ? ("None built", UiTokens.DangerText) : ($"Unlocks at {s.UnlockText}", UiTokens.Text3);
        }
        var built = $"{s.Built} built";
        if (s.NoRoad > 0) return ($"{built}, {s.NoRoad} {(s.NoRoad == 1 ? "has" : "have")} no road", UiTokens.DangerText);
        if (s.Broken > 0) return ($"{built}, {s.Broken} cannot work", UiTokens.DangerText);
        if (s.Waiting > 0)
        {
            var who = s.Waiting == s.Built ? (s.Built == 1 ? "" : "all ") : s.Waiting + " ";
            return ($"{built}, {who}{(s.Waiting == 1 ? "waits" : "wait")} for {string.Join(" and ", s.WaitingFor.DefaultIfEmpty("goods"))}", UiTokens.Warning);
        }
        if (s.Paused > 0) return ($"{built}, {s.Paused} paused", UiTokens.Warning);
        if (s.Full > 0) return ($"{built}, output full", UiTokens.Focus);
        return ($"{built}, working", UiTokens.Success);
    }

    private Control ChainView(List<Step> chain)
    {
        var horizontal = chain.Count <= 2;
        var box = horizontal ? (BoxContainer)Ui.HBox(6) : Ui.VBox(4);
        for (var i = 0; i < chain.Count; i++)
        {
            if (i > 0)
            {
                var chev = Ui.Icon(horizontal ? "chevronRight" : "chevronDown", 20, UiTokens.Text3);
                chev.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                chev.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
                box.AddChild(chev);
            }
            box.AddChild(StepCard(chain[i], horizontal));
        }
        return box;
    }

    private Control StepCard(Step s, bool horizontal)
    {
        var (status, color) = StepStatus(s);
        var card = new StepCardView(s.FocusId != 0 ? () => W.GoToBuilding(s.ProblemId != 0 ? s.ProblemId : s.FocusId) : null)
        {
            CustomMinimumSize = new Vector2(horizontal ? 0 : 0, horizontal ? 76 : 56),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        var problem = s.HasProblem && (s.Unlocked || s.Built > 0);
        card.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface, problem ? UiTokens.UrgentLine : UiTokens.Line, 1, UiTokens.RadiusCard, 12, 10));
        var row = Ui.HBox(8);
        row.MouseFilter = MouseFilterEnum.Ignore;
        var output = s.Def.Recipe!.Outputs[0].Resource;
        var icon = Ui.Goods(output, 36);
        icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(icon);
        var col = Ui.VBox(2);
        col.MouseFilter = MouseFilterEnum.Ignore;
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        col.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var name = Ui.Text(s.Def.Name, TextStyle.CardTitle, ellipsis: true);
        name.MouseFilter = MouseFilterEnum.Ignore;
        col.AddChild(name);
        var st = Ui.Text(status, TextStyle.Caption, color, ellipsis: true);
        st.MouseFilter = MouseFilterEnum.Ignore;
        col.AddChild(st);
        row.AddChild(col);
        card.AddChild(row);
        card.Tip = s.FocusId != 0
            ? new TooltipSpec(s.Def.Name, status + ".", "Click to go there.")
            : new TooltipSpec(s.Def.Name, status + ".");
        return card;
    }

    private IEnumerable<Control> CoverChecks(Line line, List<Step> chain)
    {
        var main = chain[^1];
        var scope = W.Scope == 0 ? "on your islands" : "on " + W.ScopeName;
        if (main.Built > 0) yield return new ConditionRow($"{main.Def.Name} built", $"{main.Built} {scope}", ConditionState.Met);
        else if (!main.Unlocked) yield return new ConditionRow($"{main.Def.Name} unlocks at {main.UnlockText}", "locked", ConditionState.Locked);
        else yield return new ConditionRow($"Build a {main.Def.Name}", "none", ConditionState.Missing);
        var issues = 0;
        foreach (var s in chain)
        {
            if (s.NoRoad > 0)
            {
                issues++;
                yield return new ConditionRow($"Connect {(s.NoRoad == 1 ? "the" : s.NoRoad.ToString(EconomyWindow.Inv))} {s.Def.Name}{(s.NoRoad == 1 ? "" : "s")} to a road", "road", ConditionState.Missing);
            }
            if (s.Broken > 0)
            {
                issues++;
                yield return new ConditionRow($"Check {s.Broken} {s.Def.Name}{(s.Broken == 1 ? "" : "s")} that cannot work", "blocked", ConditionState.Missing);
            }
            if (s.Paused > 0)
            {
                issues++;
                yield return new ConditionRow($"Resume {s.Paused} paused {s.Def.Name}{(s.Paused == 1 ? "" : "s")}", "paused", ConditionState.Missing);
            }
            if (s != main && s.Built == 0 && s.Constructing == 0)
            {
                issues++;
                yield return s.Unlocked
                    ? new ConditionRow($"Build a {s.Def.Name}", "none", ConditionState.Missing)
                    : new ConditionRow($"{s.Def.Name} unlocks at {s.UnlockText}", "locked", ConditionState.Locked);
            }
        }
        if (issues == 0 && Bottleneck(chain) is { } up)
        {
            issues++;
            var input = up.Def.Recipe!.Outputs[0].Resource;
            yield return new ConditionRow($"More {Sim.Content.FindResource(input)?.Name ?? input}: build another {up.Def.Name}", $"+{EconomyWindow.Rate1(MaxOutput(up.Def, input))} / min", ConditionState.Missing);
        }
        if (issues == 0 && main.Built > 0 && main.Unlocked)
            yield return new ConditionRow($"Build another {main.Def.Name}", $"+{EconomyWindow.Rate1(MaxOutput(main.Def, line.Id))} / min", ConditionState.Missing);
    }

    /// <summary>The working step before a step that waits for its input: more of it would feed the chain.</summary>
    private static Step? Bottleneck(List<Step> chain)
    {
        for (var i = 1; i < chain.Count; i++)
        {
            var up = chain[i - 1];
            if (chain[i].Waiting > 0 && up.Built > 0 && up.NoRoad == 0 && up.Broken == 0 && up.Paused == 0 && up.Unlocked) return up;
        }
        return null;
    }

    private double MaxOutput(BuildingDefinition def, string good)
    {
        if (def.Recipe is not { CycleSeconds: > 0 } r) return 0;
        var amount = r.Outputs.Where(o => o.Resource == good).Sum(o => o.Amount);
        return amount * 60.0 / r.CycleSeconds;
    }

    private string? Outlook(Line line, List<Step> chain)
    {
        var main = chain[^1];
        if (!chain.Any(x => x.NoRoad > 0 || x.Broken > 0 || x.Paused > 0) && Bottleneck(chain) is { } up)
        {
            var i = chain.IndexOf(up);
            var input = up.Def.Recipe!.Outputs[0].Resource;
            var name = Sim.Content.FindResource(input)?.Name ?? input;
            var next = chain[i + 1];
            var perCycle = next.Def.Recipe!.Inputs.Where(x => x.Resource == input).Sum(x => x.Amount);
            var need = next.Built * perCycle * 60.0 / Math.Max(0.1, next.Def.Recipe.CycleSeconds);
            var have = up.Built * MaxOutput(up.Def, input);
            return $"{up.Built} {up.Def.Name}{(up.Built == 1 ? "" : "s")} make up to {EconomyWindow.Rate1(have)} {name} / min, {next.Built} {next.Def.Name}{(next.Built == 1 ? "" : "s")} can use {EconomyWindow.Rate1(need)} / min.";
        }
        var count = main.Built + main.Constructing;
        var hasIssue = chain.Any(s => s.NoRoad > 0 || s.Broken > 0 || s.Paused > 0 || (s != main && s.Built == 0));
        if (!hasIssue || count == 0) count++;
        var output = count * MaxOutput(main.Def, line.Id);
        if (output <= 0) return null;
        var balance = output - line.Flows.Used + line.Flows.Import - line.Flows.Export;
        var who = count == 1 ? $"the {main.Def.Name} makes" : $"{count} {main.Def.Name}s make";
        var lead = hasIssue ? "Then" : "With one more,";
        return $"{lead} {who} {EconomyWindow.Rate1(output)} {line.Name} / min, balance about {EconomyWindow.SignedRate1(balance)} / min.";
    }

    private sealed record Seller(string Title, string Note, int Price);

    private List<Seller> Sellers(ResourceDefinition good)
    {
        var list = new List<Seller>();
        foreach (var t in Sim.State.Traders.Values)
        {
            if (Sim.Content.FindTrader(t.DefId) is not { } def || def.Goods.FirstOrDefault(g => g.Resource == good.Id) is not { BuyPrice: > 0 } g) continue;
            var stock = t.Stock.GetOrDefault(good.Id);
            var note = stock > 0 ? $"{stock} t in stock, needs a ship there" : "Sold out right now";
            if (list.All(x => x.Title != def.Name)) list.Add(new Seller(def.Name, note, g.BuyPrice));
        }
        foreach (var s in Sim.State.Settlements.Values)
        {
            if (s.OwnerId == Player || !Sim.State.Players.TryGetValue(s.OwnerId, out var owner)) continue;
            foreach (var o in s.TradeOffers)
            {
                if (o.Resource != good.Id || o.Mode != TradeOfferMode.Sell || o.Price <= 0) continue;
                var note = DiplomacyRules.CanTrade(Sim, Player, s.OwnerId) ? "Trade agreement active" : "Needs a trade agreement";
                list.Add(new Seller($"{owner.Name}, {s.Name}", note, o.Price));
            }
        }
        return list.OrderBy(x => x.Price).ThenBy(x => x.Title, StringComparer.Ordinal).Take(4).ToList();
    }

    private static Control SellerRow(Seller s)
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(0, 50) };
        panel.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface, null, 0, UiTokens.RadiusCard, 14, 6));
        var row = Ui.HBox(12);
        var col = Ui.VBox(0);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        col.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var title = Ui.Text(s.Title, TextStyle.Secondary, UiTokens.Text, ellipsis: true);
        title.AddThemeFontOverride("font", UiFonts.SemiBold);
        col.AddChild(title);
        col.AddChild(Ui.Text(s.Note, TextStyle.Caption, ellipsis: true));
        row.AddChild(col);
        var price = Ui.Text($"{s.Price} coins per t", TextStyle.SmallStrong, UiTokens.Text2);
        price.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(price);
        panel.AddChild(row);
        return panel;
    }

    /// <summary>Primary of the detail: the first blocked step from the raw end (Go to), a missing step (Build), else
    /// the producer itself.</summary>
    private void UpdatePrimary(Line line, List<Step> chain)
    {
        if (chain.Count == 0)
        {
            SetPrimary("Build", null, null, $"No building of yours makes {line.Name}.");
            return;
        }
        var main = chain[^1];
        if (line.Deficit)
        {
            foreach (var s in chain)
            {
                if (s.Built == 0 && s.Constructing == 0)
                {
                    if (s.Unlocked) { SetPrimary($"Build {s.Def.Name}", "build", () => W.StartBuilding(s.Def.Id), null); return; }
                    SetPrimary($"Build {s.Def.Name}", "build", null, $"{s.Def.Name} unlocks at {s.UnlockText}.");
                    return;
                }
                if ((s.NoRoad > 0 || s.Broken > 0 || s.Paused > 0) && s.ProblemId != 0)
                {
                    var id = s.ProblemId;
                    SetPrimary($"Go to {s.Def.Name}", "goto", () => W.GoToBuilding(id), null);
                    return;
                }
            }
            if (Bottleneck(chain) is { } up) { SetPrimary($"Build {up.Def.Name}", "build", () => W.StartBuilding(up.Def.Id), null); return; }
            if (main.Unlocked) { SetPrimary($"Build {main.Def.Name}", "build", () => W.StartBuilding(main.Def.Id), null); return; }
        }
        if (main.FocusId != 0)
        {
            var id = main.ProblemId != 0 ? main.ProblemId : main.FocusId;
            SetPrimary($"Go to {main.Def.Name}", "goto", () => W.GoToBuilding(id), null);
        }
        else if (main.Unlocked) SetPrimary($"Build {main.Def.Name}", "build", () => W.StartBuilding(main.Def.Id), null);
        else SetPrimary($"Build {main.Def.Name}", "build", null, $"{main.Def.Name} unlocks at {main.UnlockText}.");
    }

    private void SetPrimary(string text, string? icon, Action? action, string? disabledReason)
    {
        _primaryAction = action;
        _primary.Text = text;
        _primary.Ellipsis = true;
        _primary.SetUiIcon(icon);
        _primary.DisabledReason = disabledReason ?? (action is null ? "Nothing to do here." : null);
        _reason.Text = disabledReason ?? "";
        _reason.Visible = disabledReason is not null;
        var scoped = W.Scope != 0 || W.Hud.CurrentSettlement() is not null;
        _trade.DisabledReason = scoped ? null : "Found a settlement first.";
    }

    private void OpenTradeOffers()
    {
        var id = W.Scope != 0 ? W.Scope : W.Hud.CurrentSettlement()?.Id ?? 0;
        if (id != 0) W.Hud.TradeMenu.OpenFor(id);
    }

    // ---------------------------------------------------------------- row view

    /// <summary>One goods row (52 high): icon, name and the eight columns. Updated in place.</summary>
    private sealed partial class RowView : PanelContainer
    {
        private readonly GoodsPage _page;
        private readonly string _id;
        private readonly KitLabel[] _cells = new KitLabel[7];
        private readonly Sparkline _trend = new();
        private bool _hover, _selected;

        /// <summary>One width per number column, the trend is the last one.</summary>
        public void SetWidths(int[] widths)
        {
            for (var i = 0; i < _cells.Length; i++) _cells[i].CustomMinimumSize = new Vector2(widths[i], 0);
            _trend.CustomMinimumSize = new Vector2(widths[^1], 26);
        }

        public RowView(GoodsPage page, string id, string iconId, string name)
        {
            _page = page;
            _id = id;
            CustomMinimumSize = new Vector2(0, 52);
            MouseFilter = MouseFilterEnum.Stop;
            MouseDefaultCursorShape = CursorShape.PointingHand;
            var row = Ui.HBox(0);
            row.MouseFilter = MouseFilterEnum.Ignore;
            row.AddChild(Ui.Gap(12));
            var icon = Ui.Goods(iconId, 32);
            icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(icon);
            row.AddChild(Ui.Gap(10));
            var n = Ui.Text(name, TextStyle.BodyStrong, ellipsis: true);
            n.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            n.CustomMinimumSize = new Vector2(78, 0);
            n.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            n.MouseFilter = MouseFilterEnum.Ignore;
            row.AddChild(n);
            for (var i = 0; i < 7; i++)
            {
                row.AddChild(Ui.Gap(GapsBefore[i]));
                var l = Ui.Text("", TextStyle.NumberSmall, UiTokens.Text2);
                if (i == 0) l.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
                if (i == 6) l.AddThemeFontOverride("font", UiFonts.BoldTabular);
                l.HorizontalAlignment = HorizontalAlignment.Right;
                l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                l.MouseFilter = MouseFilterEnum.Ignore;
                _cells[i] = l;
                row.AddChild(l);
            }
            row.AddChild(Ui.Gap(GapsBefore[7]));
            _trend.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(_trend);
            row.AddChild(Ui.Gap(20));
            AddChild(row);
            SetWidths(page.Widths);
            MouseEntered += () => { _hover = true; Paint(); };
            MouseExited += () => { _hover = false; Paint(); };
            Paint();
        }

        public bool Selected
        {
            get => _selected;
            set { if (_selected == value) return; _selected = value; Paint(); }
        }

        public void Update(Line l, double[] trend)
        {
            var coins = l.Good is null;
            var stockColor = l.State switch
            {
                GoodsState.Empty or GoodsState.EmptySoon => UiTokens.DangerText,
                GoodsState.Low => UiTokens.Warning,
                GoodsState.Full => UiTokens.Focus,
                _ => l.Deficit && l.Stock < 10 ? UiTokens.DangerText : UiTokens.Text,
            };
            SetText(_cells[0], EconomyWindow.N0(l.Stock), stockColor);
            SetText(_cells[1], coins ? "-" : EconomyWindow.N0(l.Capacity));
            string F(double v) => coins ? EconomyWindow.N0(v) : EconomyWindow.Rate1(v);
            SetText(_cells[2], F(l.Flows.Produced));
            SetText(_cells[3], F(l.Flows.Used));
            SetText(_cells[4], F(l.Flows.Import));
            SetText(_cells[5], F(l.Flows.Export));
            var balance = coins ? EconomyWindow.Signed(l.Balance) : EconomyWindow.SignedRate1(l.Balance);
            SetText(_cells[6], balance, coins ? (l.Balance >= 0.5 ? UiTokens.Success : l.Balance <= -0.5 ? UiTokens.DangerText : UiTokens.Text3) : GoodsStock.RateColor(l.Balance));
            _trend.Set(trend, coins ? (l.Balance >= 0 ? UiTokens.Success : UiTokens.DangerText) : GoodsStock.RateColor(l.Balance));
            TooltipText = "";
        }

        private void Paint()
        {
            var fill = _selected ? UiTokens.Raised : _hover ? new Color(UiTokens.Raised, 0.55f) : Colors.Transparent;
            AddThemeStyleboxOverride("panel", UiStyles.Box(fill, null, 0, UiTokens.RadiusInput));
        }

        public override void _GuiInput(InputEvent e)
        {
            if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb) return;
            AcceptEvent();
            Core.SoundFx.ControlClick();
            _page._userSelected = true;
            _page.Select(_id);
            _page.Refresh();
            if (mb.DoubleClick && _page._primary is { Disabled: false } p) p.EmitSignal(BaseButton.SignalName.Pressed);
        }
    }

    /// <summary>Production chain card; clicking jumps to the building it names.</summary>
    private sealed partial class StepCardView : PanelContainer
    {
        private readonly Action? _onClick;

        public StepCardView(Action? onClick)
        {
            _onClick = onClick;
            MouseFilter = MouseFilterEnum.Stop;
            MouseDefaultCursorShape = onClick is null ? CursorShape.Arrow : CursorShape.PointingHand;
        }

        public TooltipSpec? Tip { get => _tip; set { _tip = value; TooltipText = value?.PlainText ?? ""; } }
        private TooltipSpec? _tip;

        public override GodotObject? _MakeCustomTooltip(string forText) => _tip is null ? null : RichTooltip.Build(_tip);

        public override void _GuiInput(InputEvent e)
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && _onClick is not null)
            {
                AcceptEvent();
                Core.SoundFx.ControlClick();
                _onClick();
            }
        }
    }
}

/// <summary>Small stock trend line (72 x 26) of the last 30 minutes, in the balance colour.</summary>
public sealed partial class Sparkline : Control
{
    private double[] _values = [];
    private Color _color = UiTokens.Text3;

    public Sparkline() => MouseFilter = MouseFilterEnum.Ignore;

    public void Set(double[] values, Color color)
    {
        if (_color == color && _values.Length == values.Length && (values.Length == 0 || _values[^1] == values[^1]) && (values.Length == 0 || _values[0] == values[0])) return;
        _values = values;
        _color = color;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var size = Size;
        if (_values.Length < 2)
        {
            DrawLine(new Vector2(0, size.Y / 2), new Vector2(size.X, size.Y / 2), new Color(UiTokens.Text3, 0.8f), 1.5f, true);
            return;
        }
        double min = _values.Min(), max = _values.Max();
        var range = max - min;
        var slots = Math.Max(_values.Length, 12);
        var step = size.X / (slots - 1);
        var offset = slots - _values.Length;
        var points = new Vector2[_values.Length];
        for (var i = 0; i < _values.Length; i++)
        {
            var y = range < 1e-6 ? size.Y / 2 : (float)(size.Y - 3 - (_values[i] - min) / range * (size.Y - 6));
            points[i] = new Vector2((offset + i) * step, y);
        }
        DrawPolyline(points, _color, 1.5f, true);
    }
}
