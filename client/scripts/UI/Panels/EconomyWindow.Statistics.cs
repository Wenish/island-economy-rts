using Godot;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Economy, statistics (DD-064 graphs in the E03 chart style): a goods list on the left, on the right
/// production and use of the selected good, its stock, and the treasury over the last 30 minutes. Goods follow the
/// scope selector, the treasury covers all islands. Samples every 10 s of game time from <see cref="EconomyHistory"/>.</summary>
public sealed partial class StatisticsPage : EconomyPage
{
    private readonly Dictionary<string, Button> _rows = new(StringComparer.Ordinal);
    private LineGraph _flows = null!, _stock = null!, _treasury = null!;
    private string _good = "";
    private int _shownSamples = -1;
    private long _shownTick = -1;
    private int _shownScope = -1;

    protected override void Build()
    {
        var split = Ui.HBox(0);
        split.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(split);

        var listCol = Ui.VBox(0);
        listCol.CustomMinimumSize = new Vector2(280, 0);
        split.AddChild(Ui.Pad(listCol, 16, 18, 12, 16));
        listCol.AddChild(Ui.Pad(Ui.Overline("Goods", small: true), 12, 0, 0, 0));
        listCol.AddChild(Ui.Gap(0, 8));
        var list = new ScrollRegion(2);
        listCol.AddChild(list);
        var group = new ButtonGroup();
        foreach (var good in Sim.Content.Goods)
        {
            if (!good.Tradable) continue;
            var row = new Button
            {
                Text = good.Name, ThemeTypeVariation = UiTheme.RowButton, Alignment = HorizontalAlignment.Left, ToggleMode = true,
                ButtonGroup = group, Icon = UiIcons.Goods(good.Id, 24), CustomMinimumSize = new Vector2(0, 40),
                SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.All, MouseDefaultCursorShape = CursorShape.PointingHand,
            };
            row.AddThemeConstantOverride("icon_max_width", 24);
            row.AddThemeConstantOverride("h_separation", 10);
            var id = good.Id;
            row.Pressed += () => { _good = id; _shownSamples = -1; Refresh(); };
            list.Content.AddChild(row);
            _rows[id] = row;
        }
        _good = _rows.Keys.FirstOrDefault() ?? "";
        if (_rows.TryGetValue(_good, out var first)) first.SetPressedNoSignal(true);

        split.AddChild(Ui.VDivider(0));
        split.GetChild<Control>(split.GetChildCount() - 1).SizeFlagsVertical = SizeFlags.Fill;
        var charts = Ui.VBox(16);
        split.AddChild(Ui.Pad(charts, 24, 18, 28, 18));
        charts.GetParent<Control>().SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _flows = new LineGraph { Unit = " t / min", SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(320, 150) };
        _stock = new LineGraph { Unit = " t", SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(320, 130) };
        _treasury = new LineGraph { Title = "Treasury of all islands, last 30 minutes", Unit = " coins", SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(320, 130) };
        charts.AddChild(_flows);
        charts.AddChild(_stock);
        charts.AddChild(_treasury);
        charts.AddChild(Ui.Text("Production and use are estimated from building activity and residents' needs.", TextStyle.Caption));
    }

    public override void OnScopeChanged() => _shownSamples = -1;

    public override void Refresh()
    {
        var samples = W.History.Samples;
        var tick = samples.Count > 0 ? samples[^1].Tick : -1;
        if (samples.Count == _shownSamples && tick == _shownTick && W.Scope == _shownScope) return;
        _shownSamples = samples.Count;
        _shownTick = tick;
        _shownScope = W.Scope;
        var history = W.History;
        var index = history.GoodIndex(_good);
        var name = Sim.Content.FindResource(_good)?.Name ?? _good;
        var scope = W.Scope == 0 ? "all islands" : W.ScopeName;
        _flows.Title = $"{name} produced and used on {scope}, last 30 minutes";
        _stock.Title = $"{name} in stock on {scope}";
        var produced = index < 0 ? [] : history.Series(W.Scope, e => index < e.Production.Length ? e.Production[index] : 0);
        var used = index < 0 ? [] : history.Series(W.Scope, e => index < e.Consumption.Length ? e.Consumption[index] : 0);
        _flows.SetSeries([new("Produced", UiTokens.Success, produced), new("Used", UiTokens.DangerText, used)]);
        _stock.SetSeries([new("Stock", UiTokens.Brass, history.StockSeries(W.Scope, index))]);
        _treasury.SetSeries([new("Treasury", UiTokens.Brass, samples.Select(s => (double)s.Treasury).ToArray())]);
    }
}
