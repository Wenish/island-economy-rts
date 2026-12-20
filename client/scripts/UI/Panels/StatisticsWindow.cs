using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-064: statistics graphs over the last 30 minutes from <see cref="EconomyHistory"/>: production vs
/// consumption of one good (whole economy or one island) and the finance history (treasury, income, expenses).</summary>
public sealed partial class StatisticsWindow : UiWindow
{
    private static readonly Color ProductionColor = new(0.55f, 0.88f, 0.45f);
    private static readonly Color ConsumptionColor = new(0.95f, 0.5f, 0.4f);
    private static readonly Color StockColor = new(0.95f, 0.85f, 0.45f);

    public EconomyHistory History { get; set; } = null!;

    private OptionButton _scope = null!, _good = null!;
    private LineGraph _goods = null!, _stock = null!, _treasury = null!, _flows = null!;
    private string _scopeKey = "";
    private int _shownSamples = -1;
    private long _shownTick = -1;

    protected override void Build()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        row.AddChild(Small("Show"));
        _scope = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(150, 0), TooltipText = "Whole economy or a single island" };
        _scope.AddThemeFontSizeOverride("font_size", 13);
        _scope.ItemSelected += _ => Redraw();
        row.AddChild(_scope);
        row.AddChild(Small("Good"));
        _good = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(150, 0) };
        _good.AddThemeFontSizeOverride("font_size", 13);
        foreach (var g in Sim.Content.Goods) _good.AddItem(g.Name);
        _good.ItemSelected += _ => Redraw();
        row.AddChild(_good);
        Body.AddChild(row);

        Body.AddChild(Heading("Production and consumption (t/min)"));
        _goods = new LineGraph { Unit = "/min" };
        Body.AddChild(_goods);
        _stock = new LineGraph { CustomMinimumSize = new Vector2(420, 80) };
        Body.AddChild(_stock);
        Body.AddChild(Heading("Finances"));
        _treasury = new LineGraph { CustomMinimumSize = new Vector2(420, 90) };
        Body.AddChild(_treasury);
        _flows = new LineGraph { Unit = "/min" };
        Body.AddChild(_flows);
        var note = Small("Estimated from building activity and residents' needs, sampled every 10 s of game time. Finances cover all islands.", Palette.UiTextDim);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        note.CustomMinimumSize = new Vector2(420, 0);
        Body.AddChild(note);
    }

    public override void Refresh()
    {
        var key = string.Join(",", Sim.State.Settlements.Values.Where(s => s.OwnerId == Player).Select(s => $"{s.Id}:{s.Name}"));
        if (key != _scopeKey)
        {
            _scopeKey = key;
            var prev = _scope.Selected >= 0 ? _scope.GetItemId(_scope.Selected) : 0;
            _scope.Clear();
            _scope.AddItem("All islands", 0);
            foreach (var s in Sim.State.Settlements.Values)
                if (s.OwnerId == Player) _scope.AddItem(s.Name, s.Id);
            var idx = _scope.GetItemIndex(prev);
            _scope.Select(idx >= 0 ? idx : 0);
            _shownSamples = -1;
        }
        var samples = History.Samples;
        var last = samples.Count > 0 ? samples[^1].Tick : -1;
        if (samples.Count == _shownSamples && last == _shownTick) return;
        Redraw();
    }

    private void Redraw()
    {
        var samples = History.Samples;
        _shownSamples = samples.Count;
        _shownTick = samples.Count > 0 ? samples[^1].Tick : -1;
        var settlementId = _scope.Selected >= 0 ? (int)_scope.GetItemId(_scope.Selected) : 0;
        var good = Math.Max(0, _good.Selected);
        var n = samples.Count;
        double[] prod = new double[n], cons = new double[n], stock = new double[n], treasury = new double[n], income = new double[n], expenses = new double[n];
        for (var i = 0; i < n; i++)
        {
            var s = samples[i];
            treasury[i] = s.Treasury;
            income[i] = s.IncomePerMinute;
            expenses[i] = s.ExpensesPerMinute;
            foreach (var (id, entry) in s.Settlements)
            {
                if (settlementId != 0 && id != settlementId) continue;
                if (good >= entry.Production.Length) continue;
                prod[i] += entry.Production[good];
                cons[i] += entry.Consumption[good];
                stock[i] += entry.Stock[good];
            }
        }
        _goods.SetSeries([new("Production", ProductionColor, prod), new("Consumption", ConsumptionColor, cons)]);
        _stock.SetSeries([new("Stock", StockColor, stock)]);
        _treasury.SetSeries([new("Treasury", StockColor, treasury)]);
        // The first sample has no previous finance totals to compare with.
        _flows.SetSeries([new("Income", ProductionColor, n > 1 ? income[1..] : []), new("Expenses", ConsumptionColor, n > 1 ? expenses[1..] : [])]);
    }
}
