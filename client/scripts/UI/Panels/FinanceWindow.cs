using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Finance overview: treasury, per-minute taxes, building/ship upkeep, trade income/expense and net
/// (<see cref="FinanceRules.GetRates"/>), last report window incl. construction, and a tax slider per tier that
/// submits SetTaxRateCommand once the slider is released.</summary>
public sealed partial class FinanceWindow : UiWindow
{
    private sealed class TaxRow
    {
        public required string TierId;
        public required HSlider Slider;
        public required Label Value;
        public double PendingSince = -1;
        public double SentAt = -1;
    }

    private RichTextLabel _info = null!;
    private readonly List<TaxRow> _taxRows = new();
    private readonly StringBuilder _sb = new(512);
    private double _clock;

    protected override void Build()
    {
        _info = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, CustomMinimumSize = new Vector2(330, 0), MouseFilter = MouseFilterEnum.Pass };
        _info.AddThemeFontSizeOverride("normal_font_size", 14);
        _info.AddThemeFontSizeOverride("bold_font_size", 14);
        _info.AddThemeColorOverride("default_color", Palette.UiText);
        Body.AddChild(_info);
        Body.AddChild(new HSeparator());
        Body.AddChild(Heading("Tax rates"));
        var tax = Sim.Content.Balance.TaxRate;
        foreach (var tier in Sim.Content.Tiers.OrderBy(t => t.Order))
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            var name = Small(tier.Name);
            name.CustomMinimumSize = new Vector2(80, 0);
            row.AddChild(name);
            var slider = new HSlider
            {
                MinValue = tax.MinPercent,
                MaxValue = tax.MaxPercent,
                Step = Math.Max(1, tax.StepPercent),
                CustomMinimumSize = new Vector2(150, 0),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                FocusMode = FocusModeEnum.None,
                TooltipText = $"Higher taxes bring more coins but lower happiness ({tax.HappinessPerPercent:0.##} per % from {tax.DefaultPercent}%)",
            };
            var value = Small();
            value.CustomMinimumSize = new Vector2(130, 0);
            var entry = new TaxRow { TierId = tier.Id, Slider = slider, Value = value };
            slider.ValueChanged += _ => { entry.PendingSince = _clock; UpdateTaxLabel(entry); };
            row.AddChild(slider);
            row.AddChild(value);
            Body.AddChild(row);
            _taxRows.Add(entry);
        }
    }

    public override void _Process(double delta)
    {
        _clock += delta;
        base._Process(delta);
        foreach (var row in _taxRows)
        {
            if (row.PendingSince < 0 || Godot.Input.IsMouseButtonPressed(MouseButton.Left) || _clock - row.PendingSince < 0.15) continue;
            row.PendingSince = -1;
            if ((int)row.Slider.Value == CurrentRate(row.TierId)) continue;
            row.SentAt = _clock;
            if (!Actions.SetTaxRate(row.TierId, (int)row.Slider.Value)) row.SentAt = -1;
        }
    }

    private int CurrentRate(string tierId) =>
        Sim.State.Players.TryGetValue(Player, out var p) && p.TaxRates.TryGetValue(tierId, out var v) ? v : Sim.Content.Balance.TaxRate.DefaultPercent;

    private void UpdateTaxLabel(TaxRow row)
    {
        var rate = (int)row.Slider.Value;
        var happiness = (Sim.Content.Balance.TaxRate.DefaultPercent - rate) * Sim.Content.Balance.TaxRate.HappinessPerPercent;
        row.Value.Text = $"{rate}%  happiness {(happiness >= 0 ? "+" : "")}{happiness:0.#}";
    }

    public override void Refresh()
    {
        if (!Sim.State.Players.TryGetValue(Player, out var player)) return;
        var rates = FinanceRules.GetRates(Sim, Player);
        var last = player.Finance.LastWindow;
        var window = Sim.Content.Balance.FinanceReportWindowSeconds / 60.0;
        _sb.Clear();
        _sb.Append("Treasury: [b][color=#ffdb73]").Append(player.Treasury.ToString("N0")).Append("[/color][/b] coins");
        if (player.Treasury < 0) _sb.Append("  [color=#f0907a](in debt, limit ").Append(Sim.Content.Balance.DebtLimit).Append(")[/color]");
        _sb.Append("\n\n[b]Per minute[/b]\n");
        Line("Taxes", rates.Taxes, +1);
        Line("Trade income", rates.TradeIncome, +1);
        Line("Building upkeep", rates.BuildingUpkeep, -1);
        Line("Ship upkeep", rates.ShipUpkeep, -1);
        if (rates.MilitaryUpkeep > 0) Line("Military upkeep", rates.MilitaryUpkeep, -1);
        Line("Trade expenses", rates.TradeExpense, -1);
        var net = rates.Net;
        _sb.Append("[b]Net[/b]  [b][color=").Append(net >= 0 ? "#a8e08a" : "#f0907a").Append(']').Append(net >= 0 ? "+" : "").Append(Fmt(net)).Append("[/color][/b] coins/min\n");
        _sb.Append("\n[color=#bfae8f]Last ").Append(Fmt(window)).Append(" min: construction ").Append(Fmt(last.Construction + last.ShipConstruction))
            .Append(", total net ").Append(last.Net >= 0 ? "+" : "").Append(Fmt(last.Net)).Append("[/color]");
        _info.Text = _sb.ToString();

        foreach (var row in _taxRows)
        {
            var current = CurrentRate(row.TierId);
            var waiting = row.PendingSince >= 0 || (row.SentAt >= 0 && _clock - row.SentAt < 1.0 && (int)row.Slider.Value != current);
            if (!waiting && (int)row.Slider.Value != current) row.Slider.SetValueNoSignal(current);
            if (!waiting) row.SentAt = -1;
            UpdateTaxLabel(row);
        }
    }

    private void Line(string name, double perMinute, int sign)
    {
        if (perMinute == 0 && sign < 0 && name == "Trade expenses") return;
        _sb.Append(name).Append("  [color=").Append(sign > 0 ? "#a8e08a" : "#f0a890").Append(']').Append(sign > 0 ? "+" : "-").Append(Fmt(perMinute)).Append("[/color]\n");
    }
}
