using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>E03 Economy, finance (all islands, gap decision 6): treasury, net per minute, debt limit, the income and
/// expenses chart of the last 30 minutes (samples every 10 s, hover values), the six finance lines per minute and the
/// construction spending of the last minute. Tax rates per tier on the right: sliders preview coins per minute and
/// happiness, nothing changes until Apply tax rates (SetTaxRateCommand), Reset drops the preview.</summary>
public sealed partial class FinancePage : EconomyPage
{
    private sealed class TaxRow
    {
        public required PopulationTierDefinition Tier;
        public required TaxSlider Slider;
        public required KitLabel Name, Value, Preview;
        public required TextureRect Icon;
        /// <summary>Rate the player set but did not apply yet (null = follows the applied rate).</summary>
        public int? Draft;
        /// <summary>Rate sent with Apply and not confirmed by the state yet.</summary>
        public int? Sent;
    }

    private KitLabel _treasury = null!, _net = null!, _debtLimit = null!;
    private Pill _debtPill = null!;
    private LineGraph _chart = null!;
    private readonly Dictionary<string, KitLabel> _lines = new(StringComparer.Ordinal);
    private KitLabel _construction = null!;
    private readonly List<TaxRow> _taxRows = new();
    private KitLabel _change = null!;
    private KitButton _apply = null!, _reset = null!;
    private int _chartSamples = -1;
    private long _chartTick = -1;

    public override KitButton? Primary => _apply;
    public override bool UsesScope => false;

    protected override void Build()
    {
        var split = Ui.HBox(0);
        split.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(split);

        // ---- left: overview, chart, lines
        var left = Ui.VBox(0);
        split.AddChild(Ui.Pad(left, 28, 19, 24, 16));
        left.GetParent<Control>().SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var stats = Ui.HBox(0);
        var treasuryBox = Stat("Treasury", out _treasury, 24, 0);
        var treasuryRow = Ui.HBox(12);
        treasuryBox.RemoveChild(_treasury);
        treasuryRow.AddChild(_treasury);
        _debtPill = Ui.Status("In debt", Tone.Danger);
        _debtPill.Visible = false;
        treasuryRow.AddChild(_debtPill);
        treasuryBox.AddChild(treasuryRow);
        treasuryBox.CustomMinimumSize = new Vector2(232, 0);
        stats.AddChild(treasuryBox);
        stats.AddChild(Stat("Net", out _net, 24, 220));
        stats.AddChild(Stat("Debt limit", out _debtLimit, 24, 220));
        var limit = Sim.Content.Balance.DebtLimit;
        var debtTip = new TooltipSpec("Debt limit", $"Upkeep keeps running while you are in debt, but the treasury never drops below {EconomyWindow.N0(limit)} coins. New buildings, ships and purchases need coins.",
            "Raise taxes, sell goods or pause buildings to get out of debt.");
        Tipped(_debtLimit, debtTip);
        _debtPill.Tip = new TooltipSpec("In debt", $"Your treasury is below zero. The debt limit is {EconomyWindow.N0(limit)} coins.", debtTip.Footer);
        _net.Tip = new TooltipSpec("Net per minute", "Income minus running costs at the current rates. Construction is paid once and not included.");
        _net.MouseFilter = MouseFilterEnum.Stop;
        left.AddChild(stats);
        left.AddChild(Ui.Gap(0, 30));

        _chart = new LineGraph { Title = "Income and expenses, last 30 minutes", Unit = " / min", CustomMinimumSize = new Vector2(320, 260) };
        _chart.SizeFlagsVertical = SizeFlags.Fill;
        left.AddChild(_chart);
        left.AddChild(Ui.Gap(0, 24));

        left.AddChild(Ui.Overline("Per minute", small: true));
        left.AddChild(Ui.Gap(0, 8));
        var grid = Ui.HBox(30);
        var columns = new[] { Ui.VBox(15), Ui.VBox(15), Ui.VBox(15) };
        foreach (var c in columns)
        {
            // About 266 each in the 1440 wide window. They give way at 1280 x 720, where the window is 1296 wide.
            c.CustomMinimumSize = new Vector2(200, 0);
            c.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            grid.AddChild(c);
        }
        AddLine(columns[0], "taxes", "Taxes", "Coins your residents pay per minute at the current tax rates.");
        AddLine(columns[0], "ship", "Ship upkeep", "Running costs of your ships per minute.");
        AddLine(columns[1], "tradeIn", "Trade income", "Coins from selling goods in the last minute.");
        AddLine(columns[1], "military", "Military upkeep", "Running costs of soldiers, castles, walls and towers per minute.");
        AddLine(columns[2], "building", "Building upkeep", "Running costs of your buildings per minute. Paused buildings cost less.");
        AddLine(columns[2], "tradeOut", "Trade expenses", "Coins spent on buying goods in the last minute.");
        left.AddChild(grid);
        left.AddChild(Ui.Gap(0, 14));
        left.AddChild(Ui.Divider());
        left.AddChild(Ui.Gap(0, 13));
        _construction = Ui.Text("", TextStyle.Small, UiTokens.Text3, ellipsis: true);
        left.AddChild(_construction);

        // ---- right: tax rates
        split.AddChild(Ui.VDivider(0));
        split.GetChild<Control>(split.GetChildCount() - 1).SizeFlagsVertical = SizeFlags.Fill;
        var pane = new PanelContainer { CustomMinimumSize = new Vector2(527, 0), SizeFlagsVertical = SizeFlags.ExpandFill };
        pane.AddThemeStyleboxOverride("panel", UiStyles.Box(new Color(UiTokens.Surface2, 0.5f), null, 0, 0, 28, 0));
        split.AddChild(pane);
        var right = Ui.VBox(0);
        pane.AddChild(right);
        right.AddChild(Ui.Gap(0, 20));
        var title = Ui.Text("Tax rates", TextStyle.SectionTitle);
        title.AddThemeFontOverride("font", UiFonts.SpectralSemiBold);
        right.AddChild(title);
        right.AddChild(Ui.Gap(0, 4));
        right.AddChild(Ui.Text("Higher taxes bring coins and cost happiness.", TextStyle.Small));
        right.AddChild(Ui.Gap(0, 24));
        var rows = new ScrollRegion(20);
        right.AddChild(rows);
        var tax = Sim.Content.Balance.TaxRate;
        var tip = TaxTip();
        foreach (var tier in Sim.Content.Tiers.OrderBy(t => t.Order))
        {
            if (tier.FactionOnly is not null) continue;
            var box = Ui.VBox(6);
            var head = Ui.HBox(10);
            var icon = Ui.Icon("tier_" + tier.Id, 22);
            icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            head.AddChild(icon);
            var name = Ui.Text(tier.Name, TextStyle.BodyStrong);
            name.AddThemeFontOverride("font", UiFonts.Bold);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            head.AddChild(name);
            var value = Ui.Text("100 %", TextStyle.Number);
            value.AddThemeFontOverride("font", UiFonts.BoldTabular);
            value.AddThemeFontSizeOverride("font_size", 16);
            head.AddChild(value);
            box.AddChild(head);
            var slider = new TaxSlider(tax.MinPercent, tax.MaxPercent, Math.Max(1, tax.StepPercent), tax.DefaultPercent) { Tip = tip };
            box.AddChild(slider);
            var preview = Ui.Text("", TextStyle.Small);
            preview.ClipText = true;
            box.AddChild(preview);
            var row = new TaxRow { Tier = tier, Slider = slider, Name = name, Value = value, Preview = preview, Icon = icon };
            slider.ValueChanged += v =>
            {
                row.Draft = v == Applied(tier.Id) ? null : v;
                row.Sent = null;
                Refresh();
            };
            rows.Content.AddChild(box);
            _taxRows.Add(row);
        }
        right.AddChild(Ui.Gap(0, 12));
        _change = Ui.Text("", TextStyle.SmallStrong, UiTokens.Brass);
        _change.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _change.CustomMinimumSize = new Vector2(0, 36);
        right.AddChild(_change);
        right.AddChild(Ui.Gap(0, 12));
        var footer = Ui.HBox(10);
        _apply = Ui.Btn("Apply tax rates", ButtonKind.Primary, Apply);
        _apply.CustomMinimumSize = new Vector2(220, _apply.CustomMinimumSize.Y);
        footer.AddChild(_apply);
        _reset = Ui.Ghost("Reset", ResetDrafts);
        _reset.CustomMinimumSize = new Vector2(120, _reset.CustomMinimumSize.Y);
        _reset.Tip = new TooltipSpec("Reset", "Drops the changes you have not applied yet.");
        footer.AddChild(_reset);
        right.AddChild(Ui.Pad(footer, 0, 0, 0, 27));
    }

    private void AddLine(VBoxContainer column, string key, string name, string tip)
    {
        var row = Ui.HBox(8);
        var label = Ui.Text(name, TextStyle.Secondary, UiTokens.Text2);
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(Tipped(label, new TooltipSpec(name, tip)));
        var value = Ui.Text("0", TextStyle.Secondary);
        value.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        value.CustomMinimumSize = new Vector2(80, 0);
        row.AddChild(value);
        column.AddChild(row);
        _lines[key] = value;
    }

    /// <summary>Tax rate tooltip; every number comes from balance.json (taxRate, emigrationHappinessThreshold).</summary>
    private TooltipSpec TaxTip()
    {
        var t = Sim.Content.Balance.TaxRate;
        var step = Math.Max(1, t.StepPercent);
        var perStep = t.HappinessPerPercent * step;
        var points = perStep.ToString(Math.Abs(perStep % 1) < 0.01 ? "0" : "0.#", EconomyWindow.Inv);
        return new TooltipSpec("Tax rate",
            $"From {t.MinPercent} to {t.MaxPercent} % in steps of {step}. Each {step} % above {t.DefaultPercent} lowers happiness of that tier by {points}, each {step} % below raises it by {points}.",
            $"Happiness below {Sim.Content.Balance.EmigrationHappinessThreshold} makes residents leave.");
    }

    private int Applied(string tierId) =>
        Sim.State.Players.TryGetValue(Player, out var p) && p.TaxRates.TryGetValue(tierId, out var v) ? v : Sim.Content.Balance.TaxRate.DefaultPercent;

    /// <summary>Happiness change of a tier at <paramref name="rate"/> (same rule as PopulationRules.TaxHappiness,
    /// incl. the monument's tax tolerance).</summary>
    private double TaxHappiness(string tierId, int rate)
    {
        var tax = Sim.Content.Balance.TaxRate;
        var h = (tax.DefaultPercent - rate) * tax.HappinessPerPercent;
        if (h < 0 && Sim.State.Players.TryGetValue(Player, out var player))
            h = Math.Min(0, h + MonumentRules.TaxToleranceBonus(Sim, player, tierId));
        return h;
    }

    private int Residents(string tierId)
    {
        var n = 0;
        foreach (var b in Sim.State.Buildings.Values)
            if (b.OwnerId == Player && b.Residence is { } r && r.TierId == tierId && b.Construction == ConstructionState.Completed) n += r.Residents;
        return n;
    }

    private static string SignedHappiness(double h)
    {
        var r = Math.Round(h);
        return r > 0 ? "+" + r.ToString(EconomyWindow.Inv) : r < 0 ? "-" + (-r).ToString(EconomyWindow.Inv) : "+0";
    }

    // ---------------------------------------------------------------- refresh

    public override void Refresh()
    {
        if (!Sim.State.Players.TryGetValue(Player, out var player)) return;
        var rates = FinanceRules.GetRates(Sim, Player);
        var debt = player.Treasury < 0;
        SetText(_treasury, $"{EconomyWindow.N0(player.Treasury)} coins", debt ? UiTokens.DangerText : UiTokens.Text);
        _debtPill.Visible = debt;
        SetText(_net, $"{EconomyWindow.Signed(rates.Net)} / min", rates.Net >= 0.5 ? UiTokens.Success : rates.Net <= -0.5 ? UiTokens.DangerText : UiTokens.Text2);
        SetText(_debtLimit, $"{EconomyWindow.N0(Sim.Content.Balance.DebtLimit)} coins", UiTokens.Text2);

        Line("taxes", rates.Taxes, true);
        Line("tradeIn", rates.TradeIncome, true);
        Line("building", rates.BuildingUpkeep, false);
        Line("ship", rates.ShipUpkeep, false);
        Line("military", rates.MilitaryUpkeep, false);
        Line("tradeOut", rates.TradeExpense, false);
        var last = player.Finance.LastWindow;
        var built = last.Construction + last.ShipConstruction;
        var window = Sim.Content.Balance.FinanceReportWindowSeconds;
        var span = window == 60 ? "minute" : $"{window} s";
        SetText(_construction, built >= 1 ? $"Last {span} also spent {EconomyWindow.N0(built)} coins on construction." : $"No coins spent on construction in the last {span}.");

        RefreshChart();
        RefreshTaxes();
    }

    private void Line(string key, double perMinute, bool income)
    {
        var r = Math.Round(perMinute);
        var text = r == 0 ? "0" : (income ? "+" : "-") + EconomyWindow.N0(Math.Abs(r));
        SetText(_lines[key], text, r == 0 ? UiTokens.Text3 : income ? UiTokens.Success : UiTokens.Text);
    }

    private void RefreshChart()
    {
        var samples = W.History.Samples;
        var tick = samples.Count > 0 ? samples[^1].Tick : -1;
        if (samples.Count == _chartSamples && tick == _chartTick) return;
        _chartSamples = samples.Count;
        _chartTick = tick;
        // The first sample has no earlier totals to compare with.
        var from = samples.Count > 1 ? 1 : samples.Count;
        var income = new double[samples.Count - from];
        var expenses = new double[samples.Count - from];
        for (var i = from; i < samples.Count; i++)
        {
            income[i - from] = samples[i].Finance.Income;
            expenses[i - from] = samples[i].Finance.Expenses;
        }
        _chart.SetSeries([new("Income", UiTokens.Success, income), new("Expenses", UiTokens.DangerText, expenses)]);
    }

    private void RefreshTaxes()
    {
        var changes = new List<(TaxRow Row, int From, int To, double Coins, double Happiness)>();
        var waiting = false;
        foreach (var row in _taxRows)
        {
            var applied = Applied(row.Tier.Id);
            if (row.Sent is { } sent && sent == applied) { row.Sent = null; row.Draft = null; }
            if (row.Sent is not null) waiting = true;
            var rate = row.Draft ?? row.Sent ?? applied;
            if (row.Slider.Value != rate && !row.Slider.Dragging) row.Slider.SetValueNoSignal(rate);
            var residents = Residents(row.Tier.Id);
            var empty = residents == 0;
            row.Slider.Dim = empty;
            var changed = row.Draft is not null;
            SetText(row.Value, $"{rate} %", changed ? UiTokens.Brass : empty ? UiTokens.Text3 : UiTokens.Text);
            Ui.Tint(row.Name, empty ? UiTokens.Text3 : UiTokens.Text);
            row.Icon.SelfModulate = empty ? UiTokens.Text3 : UiTokens.Text;
            var coins = residents * row.Tier.TaxPerResidentPerMinute * rate / 100.0;
            var happiness = TaxHappiness(row.Tier.Id, rate);
            if (empty && !changed) SetText(row.Preview, "No residents yet", UiTokens.Text3);
            else SetText(row.Preview, $"{EconomyWindow.N0(coins)} coins / min, happiness {SignedHappiness(happiness)}", changed ? UiTokens.Text : UiTokens.Text2);
            if (changed)
            {
                var before = residents * row.Tier.TaxPerResidentPerMinute * applied / 100.0;
                changes.Add((row, applied, rate, coins - before, happiness - TaxHappiness(row.Tier.Id, applied)));
            }
        }
        if (changes.Count == 1)
        {
            var c = changes[0];
            SetText(_change, $"Change for {c.Row.Tier.Name}: {EconomyWindow.Signed(c.Coins)} coins / min, happiness {SignedHappiness(c.Happiness)}.", UiTokens.Brass);
        }
        else if (changes.Count > 1)
        {
            var coins = changes.Sum(c => c.Coins);
            var parts = string.Join(", ", changes.Select(c => $"{c.Row.Tier.Name} happiness {SignedHappiness(c.Happiness)}"));
            SetText(_change, $"Change for {changes.Count} tiers: {EconomyWindow.Signed(coins)} coins / min. {parts}.", UiTokens.Brass);
        }
        else if (waiting) SetText(_change, "Applying the new tax rates.", UiTokens.Text2);
        else SetText(_change, "Rates apply to all your islands. Nothing changes until you apply.", UiTokens.Text3);
        _apply.DisabledReason = changes.Count > 0 ? null : "Move a slider first. The change is previewed before you apply it.";
        _reset.DisabledReason = changes.Count > 0 ? null : "There are no changes to drop.";
    }

    private void Apply()
    {
        foreach (var row in _taxRows)
        {
            if (row.Draft is not { } rate) continue;
            if (W.Actions.SetTaxRate(row.Tier.Id, rate)) row.Sent = rate;
            else W.Hud.Toast($"{row.Tier.Name} tax rate not changed. {W.Actions.LastResult.Detail ?? W.Actions.LastResult.Reason.ToString()}", Palette.UiBad);
            row.Draft = null;
        }
        Refresh();
    }

    /// <summary>Dev shots: drafts a higher rate for the first tier with residents above the first.</summary>
    internal void PreviewForShots()
    {
        var row = _taxRows.Skip(1).FirstOrDefault(r => Residents(r.Tier.Id) > 0) ?? _taxRows.FirstOrDefault();
        if (row is null) return;
        var t = Sim.Content.Balance.TaxRate;
        row.Draft = Math.Min(t.MaxPercent, Applied(row.Tier.Id) + 2 * Math.Max(1, t.StepPercent));
        Refresh();
    }

    private void ResetDrafts()
    {
        foreach (var row in _taxRows) { row.Draft = null; row.Sent = null; }
        Refresh();
    }
}

/// <summary>E03 tax slider: 4 px track, brass fill up to the thumb, a mark at the default rate (100 %) and an 18 px
/// thumb. Click or drag sets the value in steps, arrow keys step while focused. <see cref="Dim"/> greys it for tiers
/// without residents (still usable).</summary>
public sealed partial class TaxSlider : Control
{
    private readonly int _min, _max, _step, _mark;
    private int _value;
    private bool _dim;

    /// <summary>Raised when the player changes the value.</summary>
    public event Action<int>? ValueChanged;

    /// <summary>True while the mouse drags the thumb.</summary>
    public bool Dragging { get; private set; }

    public TaxSlider(int min, int max, int step, int mark)
    {
        _min = min;
        _max = max;
        _step = step;
        _mark = mark;
        _value = mark;
        CustomMinimumSize = new Vector2(200, 22);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        FocusMode = FocusModeEnum.All;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
    }

    /// <summary>Current value in percent.</summary>
    public int Value => _value;

    /// <summary>Grey look for tiers without residents.</summary>
    public bool Dim { get => _dim; set { if (_dim == value) return; _dim = value; QueueRedraw(); } }

    /// <summary>Rich tooltip.</summary>
    public TooltipSpec? Tip { get => _tip; set { _tip = value; TooltipText = value?.PlainText ?? ""; } }
    private TooltipSpec? _tip;

    public override GodotObject? _MakeCustomTooltip(string forText) => _tip is null ? null : RichTooltip.Build(_tip);

    /// <summary>Sets the value without raising <see cref="ValueChanged"/>.</summary>
    public void SetValueNoSignal(int value)
    {
        _value = Snap(value);
        QueueRedraw();
    }

    private int Snap(int v) => Math.Clamp(_min + (int)Math.Round((v - _min) / (double)_step) * _step, _min, _max);

    private const float Thumb = 9;

    private float XOf(int v) => Thumb + (Size.X - 2 * Thumb) * (v - _min) / Math.Max(1, _max - _min);

    private void SetFromX(float x)
    {
        var t = Math.Clamp((x - Thumb) / Math.Max(1, Size.X - 2 * Thumb), 0, 1);
        Change(Snap((int)Math.Round(_min + t * (_max - _min))));
    }

    private void Change(int v)
    {
        v = Snap(v);
        if (v == _value) return;
        _value = v;
        QueueRedraw();
        ValueChanged?.Invoke(v);
    }

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mb:
                Dragging = mb.Pressed;
                if (mb.Pressed) { GrabFocus(); SetFromX(mb.Position.X); }
                AcceptEvent();
                break;
            case InputEventMouseMotion mm when Dragging:
                SetFromX(mm.Position.X);
                AcceptEvent();
                break;
            case InputEventKey { Pressed: true } k when k.Keycode is Key.Left or Key.Right:
                Change(_value + (k.Keycode == Key.Right ? _step : -_step));
                AcceptEvent();
                break;
        }
    }

    public override void _Draw()
    {
        var cy = Size.Y / 2;
        var track = new Rect2(Thumb, cy - 2, Size.X - 2 * Thumb, 4);
        DrawStyleBox(UiStyles.Box(UiTokens.Bg, null, 0, 2), track);
        var x = XOf(_value);
        var fill = _dim ? UiTokens.LineStrong : UiTokens.Brass;
        DrawStyleBox(UiStyles.Box(fill, null, 0, 2), new Rect2(Thumb, cy - 2, Math.Max(4, x - Thumb), 4));
        var mx = XOf(_mark);
        DrawRect(new Rect2(mx - 1, cy - 8, 2, 16), UiTokens.LineStrong);
        if (HasFocus()) DrawCircle(new Vector2(x, cy), Thumb + 3, UiTokens.Focus);
        DrawCircle(new Vector2(x, cy), Thumb, UiTokens.Bg);
        DrawCircle(new Vector2(x, cy), Thumb - 1, _dim ? UiTokens.LineStrong : UiTokens.Text);
    }
}
