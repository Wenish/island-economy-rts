using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI;

/// <summary>H01 top bar (48 high, full width): settlement switcher (Tab), treasury with net per minute, population
/// with tier counts, pinned goods of the island under the camera, All goods (H04 stock dropdown), window buttons
/// Economy G, Fleet L, Diplomacy Y, Events N with unread badge, clock, speed (Space, F1 to F3) and menu (Esc).
/// Every number has a tooltip, every icon button a label tooltip with its hotkey. Reads state only.</summary>
public sealed partial class TopBar : PanelContainer
{
    private readonly Hud _hud;
    private readonly KitButton _switcher, _allGoods, _eventsButton;
    private readonly TreasuryChip _treasury;
    private readonly PopulationChip _population;
    private readonly ChipStrip _goods;
    private readonly KitLabel _noSettlement, _clock;
    private readonly Pill _curse;
    private readonly CountBadge _badge;
    private readonly SegmentedControl _speed;
    private readonly List<int> _speeds = new();
    private readonly Dictionary<string, ResourceChip> _chips = new(StringComparer.Ordinal);
    private string _pinnedKey = "";
    private PopupHandle? _switcherPopup;

    /// <summary>The coins, a click opens Finance (beginner guide).</summary>
    internal Control Treasury => _treasury;

    /// <summary>Anchor of the stock dropdown: the pinned goods strip, so the dropdown opens under the goods and
    /// leaves the notifications visible.</summary>
    public Control StockAnchor => _goods.Visible ? _goods : _allGoods;

    public TopBar(Hud hud)
    {
        _hud = hud;
        Name = "TopBar";
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(0, UiTokens.TopBarHeight);
        AddThemeStyleboxOverride("panel", UiStyles.BottomLine(new Color(UiTokens.Surface, 0.97f), UiTokens.Line, 12, 0));
        var row = Ui.HBox(0);
        row.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(row);

        _switcher = BoxButton("", 188, 36, 15, UiTokens.Text);
        _switcher.Tip = new TooltipSpec("Switch settlement", "Jump to one of your islands. Tab cycles through them.", null, "Tab", TooltipKind.Label);
        _switcher.Pressed += OpenSwitcher;
        row.AddChild(_switcher);
        AddDivider(row);

        _treasury = new TreasuryChip(hud);
        row.AddChild(_treasury);
        AddDivider(row);

        _population = new PopulationChip(hud);
        row.AddChild(_population);
        AddDivider(row);

        _goods = new ChipStrip(16) { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        row.AddChild(_goods);
        _noSettlement = Ui.Text("Found a Trading Post with your ship on a coast.", TextStyle.Secondary, UiTokens.Text2, ellipsis: true);
        _noSettlement.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _noSettlement.Visible = false;
        row.AddChild(_noSettlement);

        _allGoods = BoxButton("All goods", 104, 32, 14, UiTokens.Text2);
        _allGoods.Tip = new TooltipSpec("All goods", "Stock of every good on this island, sorted by urgency. Pin goods to show them here.", null, null, TooltipKind.Label);
        _allGoods.Pressed += () => _hud.ToggleStockDropdown();
        row.AddChild(Ui.Gap(12));
        row.AddChild(_allGoods);
        row.AddChild(Ui.Gap(24));

        AddDivider(row, 12);
        var windows = Ui.HBox(4);
        windows.MouseFilter = MouseFilterEnum.Ignore;
        windows.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        windows.AddChild(Ui.IconBtn("economy", "Economy", () => _hud.ToggleWindow(HudWindow.Economy), "G"));
        windows.AddChild(Ui.IconBtn("fleet", "Fleet", () => _hud.ToggleWindow(HudWindow.Fleet), "L"));
        windows.AddChild(Ui.IconBtn("diplomacy", "Diplomacy", () => _hud.ToggleWindow(HudWindow.Diplomacy), "Y"));
        _eventsButton = Ui.IconBtn("events", "Events", () => _hud.ToggleWindow(HudWindow.Events), "N");
        _badge = new CountBadge();
        _eventsButton.AddChild(_badge);
        windows.AddChild(_eventsButton);
        row.AddChild(windows);
        AddDivider(row, 12);

        var timeBox = Ui.HBox(12);
        timeBox.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(timeBox);
        _curse = new Pill("", Tone.Danger) { Visible = false, SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Stop };
        _curse.Tip = new TooltipSpec("Curse of the natives", "You destroyed a native village. Drought lies on your settlement with the most farms, and fires and plague are more likely.", "The curse ends when the timer runs out.");
        timeBox.AddChild(_curse);
        _clock = Ui.Text("0:00:00", TextStyle.NumberSmall, UiTokens.Text2);
        _clock.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        _clock.CustomMinimumSize = new Vector2(64, 0);
        _clock.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _clock.MouseFilter = MouseFilterEnum.Stop;
        _clock.Tip = new TooltipSpec("Match time", "Game time since the match started. It stops while paused.", null, null, TooltipKind.Label);
        timeBox.AddChild(_clock);
        row.AddChild(Ui.Gap(14));

        _speed = new SegmentedControl([], 0, 0, 32) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var sim = hud.GameSim;
        foreach (var s in sim.Content.Balance.GameSpeeds)
        {
            var seg = s == 0
                ? _speed.AddSegment("", "pause", 36, TooltipSpec.Label("Pause", "Space"))
                : _speed.AddSegment($"{s}x", null, 36, TooltipSpec.Label($"Speed {s}x", SpeedKey(s)));
            seg.FocusMode = FocusModeEnum.None;
            if (s != 0) seg.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
            if (!hud.Driver.CanControlSpeed) seg.DisabledReason = "Only the host changes the game speed.";
            _speeds.Add(s);
        }
        _speed.SelectionChanged += i => { if (i >= 0 && i < _speeds.Count) _hud.Driver.SetSpeed(_speeds[i]); };
        row.AddChild(_speed);
        row.AddChild(Ui.Gap(16));
        var menu = Ui.IconBtn("menu", "Menu", () => _hud.RequestMenu(), "Esc");
        menu.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(menu);
    }

    private static string SpeedKey(int speed) => speed switch { 1 => "F1", 2 => "F2", 4 => "F3", _ => "" };

    private static void AddDivider(HBoxContainer row, int before = 12)
    {
        row.AddChild(Ui.Gap(before));
        row.AddChild(Ui.VDivider(24));
        row.AddChild(Ui.Gap(14));
    }

    /// <summary>Dark box button of the top bar (settlement switcher, All goods): surface2, line outline, r4, chevron.</summary>
    private static KitButton BoxButton(string text, int width, int height, int fontSize, Color color)
    {
        var b = new KitButton(text) { Alignment = HorizontalAlignment.Left, IconAlignment = HorizontalAlignment.Right, FocusMode = FocusModeEnum.None };
        b.CustomMinimumSize = new Vector2(width, height);
        b.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        b.AddThemeStyleboxOverride("normal", UiStyles.Box(UiTokens.Surface2, UiTokens.Line, 1, UiTokens.RadiusInput, 12, 0));
        b.AddThemeStyleboxOverride("hover", UiStyles.Box(UiTokens.Raised, UiTokens.LineStrong, 1, UiTokens.RadiusInput, 12, 0));
        b.AddThemeStyleboxOverride("pressed", UiStyles.Box(UiTokens.Raised, UiTokens.Text3, 1, UiTokens.RadiusInput, 12, 0));
        b.AddThemeStyleboxOverride("hover_pressed", UiStyles.Box(UiTokens.Raised, UiTokens.Text3, 1, UiTokens.RadiusInput, 12, 0));
        b.AddThemeFontSizeOverride("font_size", fontSize);
        b.AddThemeColorOverride("font_color", color);
        b.AddThemeColorOverride("font_hover_color", UiTokens.Text);
        b.AddThemeColorOverride("icon_normal_color", UiTokens.Text2);
        b.AddThemeColorOverride("icon_hover_color", UiTokens.Text);
        b.AddThemeConstantOverride("icon_max_width", 16);
        b.Icon = UiIcons.Icon("chevronDown", 16, Colors.White);
        b.Ellipsis = true;
        return b;
    }

    /// <summary>Updates every value (called by the HUD five times a second).</summary>
    public void Refresh()
    {
        var sim = _hud.GameSim;
        var settlement = _hud.CurrentSettlement();
        var name = settlement?.Name ?? "No settlement";
        if (_switcher.FullText != name) _switcher.Text = name;
        _treasury.Refresh();
        _population.Refresh();
        _noSettlement.Visible = settlement is null;
        _goods.Visible = settlement is not null;
        _allGoods.Disabled = settlement is null;
        if (settlement is not null) RefreshGoods(settlement);

        var seconds = (long)SimTime.TicksToSeconds(sim.CurrentTick);
        _clock.Text = $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}";
        var curse = (long)Math.Ceiling(NativeView.CurseSecondsLeft(sim, _hud.LocalPlayer));
        _curse.Visible = curse > 0;
        if (curse > 0) _curse.Text = $"Curse {curse / 60}:{curse % 60:00}";
        var index = _speeds.IndexOf(sim.State.Speed);
        if (_speed.Selected != index) _speed.Selected = index;
        _badge.Count = _hud.EventLog.Unread;
    }

    private void RefreshGoods(SettlementState settlement)
    {
        var sim = _hud.GameSim;
        var key = string.Join(",", AppSettings.PinnedGoods);
        if (key != _pinnedKey)
        {
            _pinnedKey = key;
            foreach (var c in _chips.Values) c.QueueFree();
            _chips.Clear();
            foreach (var id in AppSettings.PinnedGoods)
            {
                if (sim.Content.FindResource(id) is not { IsCurrency: false }) continue;
                var chip = new ResourceChip(id) { MouseDefaultCursorShape = CursorShape.PointingHand };
                chip.GuiInput += e =>
                {
                    if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                    {
                        Core.SoundFx.ControlClick();
                        _hud.ToggleStockDropdown();
                        chip.AcceptEvent();
                    }
                };
                _goods.AddChild(chip);
                _chips[id] = chip;
            }
        }
        foreach (var (id, chip) in _chips)
        {
            if (sim.Content.FindResource(id) is not { } good) continue;
            var info = GoodsStock.Compute(sim, _hud.History, settlement, good);
            chip.Set(info.Amount, info.State);
            chip.Tip = GoodsStock.Tooltip(info, settlement.Name, "Click for all goods on this island.");
        }
    }

    private void OpenSwitcher()
    {
        if (_switcherPopup?.IsOpen == true) { _switcherPopup.Close(); return; }
        var sim = _hud.GameSim;
        var list = new PanelContainer { ThemeTypeVariation = UiTheme.PopupPanelKind };
        var col = Ui.VBox(2);
        list.AddChild(col);
        var any = false;
        foreach (var s in sim.State.Settlements.Values)
        {
            if (s.OwnerId != _hud.LocalPlayer) continue;
            any = true;
            var people = 0;
            foreach (var b in sim.State.Buildings.Values)
                if (b.SettlementId == s.Id && b.Residence is { } r) people += r.Residents;
            var rowButton = Ui.Row(s.Name, 38);
            rowButton.FocusMode = FocusModeEnum.All;
            var note = Ui.Text($"{people:N0} residents", TextStyle.Small, UiTokens.Text3);
            note.SetAnchorsPreset(LayoutPreset.CenterRight);
            note.OffsetLeft = -120;
            note.OffsetRight = -12;
            note.HorizontalAlignment = HorizontalAlignment.Right;
            note.MouseFilter = MouseFilterEnum.Ignore;
            rowButton.AddChild(note);
            var target = s;
            rowButton.Pressed += () =>
            {
                _hud.FocusSettlement(target);
                _switcherPopup?.Close();
            };
            col.AddChild(rowButton);
        }
        if (!any) col.AddChild(Ui.Pad(Ui.Text("No settlement yet. Found a Trading Post with your ship.", TextStyle.Small, UiTokens.Text2), 12, 8));
        list.CustomMinimumSize = new Vector2(280, 0);
        _switcherPopup = PopupLayer.Open(_switcher, list, true);
    }
}

/// <summary>Treasury: coins icon, amount, net per minute. Tooltip with taxes, trade, upkeep and net (H01). Click opens
/// Finance.</summary>
public sealed partial class TreasuryChip : HBoxContainer
{
    private readonly Hud _hud;
    private readonly KitLabel _amount, _net;

    public TreasuryChip(Hud hud)
    {
        _hud = hud;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        AddThemeConstantOverride("separation", 6);
        TooltipText = "Treasury";
        var icon = Ui.Goods("coins", 24);
        icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        AddChild(icon);
        _amount = Ui.Text("0", TextStyle.NumberLarge);
        _amount.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        AddChild(_amount);
        _net = Ui.Text("", TextStyle.Caption, UiTokens.Success);
        _net.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        _net.AddThemeFontSizeOverride("font_size", 13);
        _net.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _net.CustomMinimumSize = new Vector2(0, 0);
        AddChild(Ui.Gap(1));
        AddChild(_net);
    }

    public void Refresh()
    {
        var sim = _hud.GameSim;
        if (!sim.State.Players.TryGetValue(_hud.LocalPlayer, out var player)) return;
        _amount.Text = player.Treasury.ToString("N0", CultureInfo.InvariantCulture);
        var net = FinanceRules.GetRates(sim, _hud.LocalPlayer).Net;
        _net.Text = Signed(net) + " / min";
        Ui.Tint(_net, net >= 0 ? UiTokens.Success : UiTokens.DangerText);
        Ui.Tint(_amount, player.Treasury < 0 ? UiTokens.DangerText : UiTokens.Text);
    }

    internal static string Signed(double v)
    {
        var r = Math.Round(v);
        return (r > 0 ? "+" : r < 0 ? "-" : "") + Math.Abs(r).ToString("N0", CultureInfo.InvariantCulture);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            AcceptEvent();
            _hud.OpenWindow(HudWindow.Finance);
        }
    }

    public override GodotObject? _MakeCustomTooltip(string forText)
    {
        var sim = _hud.GameSim;
        var rates = FinanceRules.GetRates(sim, _hud.LocalPlayer);
        var t = new TooltipTable("Treasury", "G");
        t.Row("Taxes", rates.Taxes, true);
        t.Row("Trade income", rates.TradeIncome, true);
        if (rates.TradeExpense > 0.5) t.Row("Trade spending", -rates.TradeExpense, false);
        t.Row("Building upkeep", -rates.BuildingUpkeep, false);
        t.Row("Ship upkeep", -rates.ShipUpkeep, false);
        if (rates.MilitaryUpkeep > 0.5) t.Row("Military upkeep", -rates.MilitaryUpkeep, false);
        t.Divider();
        t.Row("Net", rates.Net, true, strong: true);
        t.Footer("Click to open Finance for history and tax rates.");
        return t;
    }
}

/// <summary>Population: total, then residents per tier with an icon. Tooltip lists every tier with happiness.</summary>
public sealed partial class PopulationChip : HBoxContainer
{
    private readonly Hud _hud;
    private readonly KitLabel _total;
    private readonly HBoxContainer _tiers;
    private string _key = "";

    public PopulationChip(Hud hud)
    {
        _hud = hud;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeConstantOverride("separation", 6);
        TooltipText = "Population";
        var icon = Ui.Icon("population", 20);
        icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        AddChild(icon);
        _total = Ui.Text("0", TextStyle.NumberLarge);
        _total.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        AddChild(_total);
        _tiers = Ui.HBox(14);
        _tiers.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(Ui.Gap(8));
        AddChild(_tiers);
    }

    private readonly record struct TierCount(string Id, string Name, int Residents, double Happiness);

    private List<TierCount> Counts()
    {
        var sim = _hud.GameSim;
        var list = new List<TierCount>();
        foreach (var tier in sim.Content.Tiers.OrderBy(t => t.Order))
        {
            if (tier.FactionOnly is not null) continue;
            var count = 0;
            double happy = 0;
            foreach (var b in sim.State.Buildings.Values)
            {
                if (b.OwnerId != _hud.LocalPlayer || b.Residence is not { } r || r.TierId != tier.Id) continue;
                count += r.Residents;
                happy += r.Happiness * (double)r.Residents;
            }
            list.Add(new TierCount(tier.Id, tier.Name, count, count > 0 ? happy / count : 0));
        }
        return list;
    }

    public void Refresh()
    {
        var sim = _hud.GameSim;
        var residents = PopulationRules.PlayerResidents(sim, _hud.LocalPlayer);
        var workers = PopulationRules.PlayerWorkers(sim, _hud.LocalPlayer);
        // DD-032: the total counts residents plus workers of completed buildings.
        _total.Text = (residents + workers).ToString("N0", CultureInfo.InvariantCulture);
        var counts = Counts().Where(c => c.Residents > 0).ToList();
        var key = string.Join(",", counts.Select(c => c.Id));
        if (key != _key)
        {
            _key = key;
            foreach (var c in _tiers.GetChildren()) c.QueueFree();
            foreach (var c in counts)
            {
                var box = Ui.HBox(2);
                box.MouseFilter = MouseFilterEnum.Ignore;
                var icon = Ui.Icon("tier_" + c.Id, 18, UiTokens.Text2);
                icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                box.AddChild(icon);
                var l = Ui.Text("", TextStyle.NumberSmall, UiTokens.Text2);
                l.Name = "Count";
                l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                box.AddChild(l);
                _tiers.AddChild(box);
            }
        }
        var i = 0;
        foreach (var child in _tiers.GetChildren())
        {
            if (child.IsQueuedForDeletion() || i >= counts.Count) continue;
            if (child.GetNodeOrNull<Label>("Count") is { } l) l.Text = counts[i].Residents.ToString("N0", CultureInfo.InvariantCulture);
            i++;
        }
    }

    public override GodotObject? _MakeCustomTooltip(string forText)
    {
        var sim = _hud.GameSim;
        var t = new TooltipTable("Population");
        var any = false;
        foreach (var c in Counts())
        {
            if (c.Residents <= 0) continue;
            any = true;
            t.TextRow(c.Name, $"{c.Residents:N0}, happiness {c.Happiness:0}", c.Happiness >= 50 ? UiTokens.Text2 : UiTokens.Warning);
        }
        if (!any) t.TextRow("Residents", "none yet", UiTokens.Text3);
        t.TextRow("Workers", PopulationRules.PlayerWorkers(sim, _hud.LocalPlayer).ToString("N0", CultureInfo.InvariantCulture), UiTokens.Text2);
        t.Divider();
        t.TextRow("Total", (PopulationRules.PlayerResidents(sim, _hud.LocalPlayer) + PopulationRules.PlayerWorkers(sim, _hud.LocalPlayer)).ToString("N0", CultureInfo.InvariantCulture), UiTokens.Text, true);
        t.Footer("Happy residents grow and upgrade. Press C for the city list.");
        return t;
    }
}

/// <summary>Tooltip content with label / value rows (treasury, population). Godot wraps it in the themed tooltip
/// panel.</summary>
public sealed partial class TooltipTable : VBoxContainer
{
    private const int Width = 272;

    public TooltipTable(string title, string? hotkey = null)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(Width, 0);
        AddThemeConstantOverride("separation", 5);
        var head = Ui.HBox(8);
        var t = Ui.Text(title, TextStyle.CardTitle);
        t.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(t);
        if (hotkey is not null) head.AddChild(new Keycap(hotkey));
        AddChild(head);
    }

    public void Row(string label, double perMinute, bool positiveIsGood, bool strong = false)
    {
        var color = Math.Round(perMinute) == 0 ? UiTokens.Text2
            : (perMinute > 0) == positiveIsGood && perMinute > 0 ? UiTokens.Success
            : perMinute < 0 && strong ? UiTokens.DangerText : UiTokens.Text2;
        TextRow(label, TreasuryChip.Signed(perMinute) + " / min", color, strong);
    }

    public void TextRow(string label, string value, Color valueColor, bool strong = false)
    {
        var row = Ui.HBox(8);
        var l = Ui.Text(label, TextStyle.Small, strong ? UiTokens.Text : UiTokens.Text2);
        if (strong) l.AddThemeFontOverride("font", UiFonts.Bold);
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(l);
        var v = Ui.Text(value, TextStyle.SmallStrong, valueColor);
        v.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        v.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(v);
        AddChild(row);
    }

    public void Divider() => AddChild(Ui.Divider());

    public void Footer(string text)
    {
        AddChild(Ui.Gap(0, 6));
        var f = Ui.Text(text, TextStyle.Caption, UiTokens.Text3);
        f.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        f.CustomMinimumSize = new Vector2(Width, 0);
        AddChild(f);
    }
}

/// <summary>Red unread badge on a window button (18 x 16, r8, Bold 11). Hidden at zero.</summary>
public sealed partial class CountBadge : PanelContainer
{
    private readonly Label _label;
    private int _count = -1;

    public CountBadge()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Danger, null, 0, 8, 5, 0));
        _label = new Label { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _label.AddThemeFontOverride("font", UiFonts.BoldTabular);
        _label.AddThemeFontSizeOverride("font_size", 11);
        _label.AddThemeColorOverride("font_color", UiTokens.Text);
        AddChild(_label);
        SetAnchorsPreset(LayoutPreset.TopRight);
        OffsetLeft = -22;
        OffsetRight = 4;
        OffsetTop = 2;
        OffsetBottom = 18;
        CustomMinimumSize = new Vector2(18, 16);
        GrowHorizontal = GrowDirection.Begin;
        Visible = false;
    }

    public int Count
    {
        get => _count;
        set
        {
            if (value == _count) return;
            _count = value;
            Visible = value > 0;
            _label.Text = value > 99 ? "99+" : value.ToString(CultureInfo.InvariantCulture);
        }
    }
}

/// <summary>Row that shows as many children as fit and hides the rest (pinned goods on narrow screens). Its minimum
/// width is zero, so it never pushes the top bar off screen.</summary>
public sealed partial class ChipStrip : Container
{
    private readonly int _gap;

    public ChipStrip(int gap)
    {
        _gap = gap;
        MouseFilter = MouseFilterEnum.Ignore;
        ClipContents = true;
    }

    public override Vector2 _GetMinimumSize()
    {
        var h = 0f;
        foreach (var c in GetChildren())
            if (c is Control ctl) h = Math.Max(h, ctl.GetCombinedMinimumSize().Y);
        return new Vector2(0, h);
    }

    public override void _Notification(int what)
    {
        if (what != NotificationSortChildren) return;
        var x = 0f;
        var full = false;
        foreach (var c in GetChildren())
        {
            if (c is not Control ctl || ctl.IsQueuedForDeletion()) continue;
            var min = ctl.GetCombinedMinimumSize();
            var fits = !full && x + min.X <= Size.X;
            full |= !fits;
            if (ctl.Visible != fits) ctl.Visible = fits;
            if (!fits) continue;
            FitChildInRect(ctl, new Rect2(x, (Size.Y - min.Y) / 2, min.X, min.Y));
            x += min.X + _gap;
        }
    }
}
