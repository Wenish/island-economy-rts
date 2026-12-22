using Godot;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>Stock state of a good (README "Goods chip thresholds"). Each state has a colour and an icon or a bar,
/// never colour alone.</summary>
public enum GoodsState
{
    /// <summary>Normal: text colour, neutral bar.</summary>
    Normal,
    /// <summary>Running low (under 10 min of use or under 20 % of capacity): amber + falling trend icon.</summary>
    Low,
    /// <summary>Empty soon (under 25 min with no production): red number + warning icon.</summary>
    EmptySoon,
    /// <summary>Empty while needed: red + warning icon.</summary>
    Empty,
    /// <summary>Storage full: blue number and bar.</summary>
    Full,
}

/// <summary>Colours and icons per <see cref="GoodsState"/>.</summary>
public static class GoodsStates
{
    /// <summary>Number colour.</summary>
    public static Color Text(GoodsState s) => s switch
    {
        GoodsState.Low => UiTokens.Warning,
        GoodsState.EmptySoon or GoodsState.Empty => UiTokens.DangerText,
        GoodsState.Full => UiTokens.Focus,
        _ => UiTokens.Text,
    };

    /// <summary>Bar fill colour.</summary>
    public static Color Bar(GoodsState s) => s switch
    {
        GoodsState.Low => UiTokens.Warning,
        GoodsState.EmptySoon or GoodsState.Empty => UiTokens.Danger,
        GoodsState.Full => UiTokens.Focus,
        _ => UiTokens.BarNeutral,
    };

    /// <summary>State icon next to the number (null for normal and full).</summary>
    public static string? Icon(GoodsState s) => s switch
    {
        GoodsState.Low => "trendDown",
        GoodsState.EmptySoon or GoodsState.Empty => "warning",
        _ => null,
    };

    /// <summary>Short state word for lists ("Running low", "Empty soon").</summary>
    public static string Word(GoodsState s) => s switch
    {
        GoodsState.Low => "Running low",
        GoodsState.EmptySoon => "Empty soon",
        GoodsState.Empty => "Empty",
        GoodsState.Full => "Storage full",
        _ => "Normal",
    };
}

/// <summary>Top bar resource chip: goods icon, amount (tabular), state icon. <see cref="Framed"/> draws the DS card
/// look (180 x 48, surface, line border) used in the design system and dropdowns; the top bar uses it unframed.</summary>
public sealed partial class ResourceChip : PanelContainer
{
    private readonly KitLabel _amount;
    private readonly TextureRect _state;
    private TooltipSpec? _tip;

    /// <summary>Creates a chip for resource <paramref name="resourceId"/>. <paramref name="iconSize"/> 24 in the top
    /// bar, 28 framed.</summary>
    public ResourceChip(string resourceId, bool framed = false, int iconSize = 24)
    {
        ResourceId = resourceId;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", framed
            ? UiStyles.Box(UiTokens.Surface, UiTokens.Line, 1, UiTokens.RadiusCard, 12, 0)
            : UiStyles.Empty(4, 0));
        if (framed) CustomMinimumSize = new Vector2(180, 48);
        var row = Ui.HBox(framed ? 8 : 6);
        row.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(row);
        row.AddChild(Ui.Goods(resourceId, iconSize));
        _amount = Ui.Text("0", framed ? TextStyle.Number : TextStyle.Number);
        if (framed) _amount.AddThemeFontOverride("font", UiFonts.BoldTabular);
        if (framed) _amount.AddThemeFontSizeOverride("font_size", 16);
        row.AddChild(_amount);
        _state = Ui.Icon("warning", framed ? 18 : 14);
        _state.Visible = false;
        row.AddChild(_state);
    }

    /// <summary>Resource id of the chip.</summary>
    public string ResourceId { get; }

    /// <summary>Updates amount and state.</summary>
    public void Set(int amount, GoodsState state = GoodsState.Normal)
    {
        _amount.Text = amount.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        Ui.Tint(_amount, GoodsStates.Text(state));
        var icon = GoodsStates.Icon(state);
        _state.Visible = icon is not null;
        if (icon is not null)
        {
            _state.Texture = UiIcons.Icon(icon, (int)_state.CustomMinimumSize.X, Colors.White);
            _state.SelfModulate = GoodsStates.Text(state);
        }
    }

    /// <summary>Tooltip (stock, capacity, production and use per minute).</summary>
    public TooltipSpec? Tip { get => _tip; set { _tip = value; TooltipText = value?.PlainText ?? ""; } }

    /// <inheritdoc/>
    public override GodotObject? _MakeCustomTooltip(string forText) => _tip is null ? null : RichTooltip.Build(_tip);
}

/// <summary>Goods cell (150 x 52): icon 32, amount, "/ capacity", fill bar. Used in stock lists, cargo holds and
/// route stops. The number colour repeats the chip state.</summary>
public sealed partial class GoodsCell : PanelContainer
{
    private readonly KitLabel _amount, _capacity;
    private readonly ThinBar _bar;
    private readonly TextureRect _icon;
    private TooltipSpec? _tip;

    /// <summary>Creates a cell for <paramref name="resourceId"/> (null = empty hold, outlined).</summary>
    public GoodsCell(string? resourceId, int width = 150)
    {
        CustomMinimumSize = new Vector2(width, 52);
        MouseFilter = MouseFilterEnum.Stop;
        var row = Ui.HBox(8);
        row.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(row);
        _icon = resourceId is null ? new TextureRect { CustomMinimumSize = new Vector2(32, 32) } : Ui.Goods(resourceId, 32);
        row.AddChild(_icon);
        var col = Ui.VBox(4);
        col.MouseFilter = MouseFilterEnum.Ignore;
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        col.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(col);
        var nums = Ui.HBox(4);
        nums.MouseFilter = MouseFilterEnum.Ignore;
        _amount = Ui.Text("", TextStyle.Number);
        _capacity = Ui.Text("", TextStyle.Caption);
        _capacity.AddThemeFontOverride("font", UiFonts.RegularTabular);
        nums.AddChild(_amount);
        nums.AddChild(_capacity);
        col.AddChild(nums);
        _bar = new ThinBar();
        _bar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        col.AddChild(_bar);
        Empty = resourceId is null;
    }

    private bool Empty
    {
        set
        {
            AddThemeStyleboxOverride("panel", value
                ? UiStyles.Outline(UiTokens.Line, 1, UiTokens.RadiusCard, 8, 6)
                : UiStyles.Box(UiTokens.Surface2, null, 0, UiTokens.RadiusCard, 8, 6));
            _bar.Visible = !value;
            if (value) { _amount.Text = "Empty"; Ui.Style(_amount, TextStyle.Small, UiTokens.Text3); _capacity.Text = ""; }
        }
    }

    /// <summary>Shows <paramref name="amount"/> of <paramref name="capacity"/> in <paramref name="state"/>.</summary>
    public void Set(int amount, int capacity, GoodsState state = GoodsState.Normal)
    {
        Ui.Style(_amount, TextStyle.Number, GoodsStates.Text(state));
        _amount.Text = amount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _capacity.Text = capacity > 0 ? "/ " + capacity.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        _bar.Value = capacity > 0 ? amount / (float)capacity : 0;
        _bar.Fill = GoodsStates.Bar(state);
    }

    /// <summary>Tooltip with name and facts.</summary>
    public TooltipSpec? Tip { get => _tip; set { _tip = value; TooltipText = value?.PlainText ?? ""; } }

    /// <inheritdoc/>
    public override GodotObject? _MakeCustomTooltip(string forText) => _tip is null ? null : RichTooltip.Build(_tip);
}

/// <summary>State of a <see cref="ConditionRow"/>.</summary>
public enum ConditionState
{
    /// <summary>Met: plus icon in green, text2, value green.</summary>
    Met,
    /// <summary>Not met: cross in red, text, value red.</summary>
    Missing,
    /// <summary>Needs an unlock first: lock in text3, value text3.</summary>
    Locked,
}

/// <summary>Checklist row: state icon, condition text, value right ("1 on Isla Verde", "road", "Needs relation 60").
/// Upgrade checklists, unlock conditions, diplomacy requirements.</summary>
public sealed partial class ConditionRow : HBoxContainer
{
    /// <summary>Creates a row.</summary>
    public ConditionRow(string text, string value, ConditionState state)
    {
        AddThemeConstantOverride("separation", 10);
        var (icon, color, textColor) = state switch
        {
            ConditionState.Met => ("plus", UiTokens.Success, UiTokens.Text2),
            ConditionState.Missing => ("close", UiTokens.DangerText, UiTokens.Text),
            _ => ("lock", UiTokens.Text3, UiTokens.Text),
        };
        AddChild(Ui.Icon(icon, 16, color));
        var label = Ui.Text(text, TextStyle.Small, textColor, ellipsis: true);
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(label);
        var v = Ui.Text(value, TextStyle.SmallStrong, state == ConditionState.Locked ? UiTokens.Text3 : color);
        v.HorizontalAlignment = HorizontalAlignment.Right;
        AddChild(v);
    }
}

/// <summary>State of a <see cref="BuildCard"/> (DS 2 "Build card states").</summary>
public enum BuildCardState
{
    /// <summary>Name, product icon, coin cost.</summary>
    Default,
    /// <summary>Brass outline while the ghost follows the cursor.</summary>
    Placing,
    /// <summary>Dimmed art, lock and the unlock condition.</summary>
    Locked,
}

/// <summary>Build menu card (104 x 132): art tile with the output good, name, coin cost and missing material.
/// Hover raises the card with a grey outline; the card being placed gets a brass outline.</summary>
public sealed partial class BuildCard : Button
{
    private readonly KitLabel _name;
    private readonly HBoxContainer _cost;
    private readonly PanelContainer _art;
    private readonly TextureRect _goods;
    private BuildCardState _state;
    private TooltipSpec? _tip;

    /// <summary>Creates a card. <paramref name="iconId"/> is the goods icon of the output.</summary>
    public BuildCard(string name, string iconId, int coins)
    {
        CustomMinimumSize = new Vector2(104, 132);
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        var col = Ui.VBox(6);
        col.MouseFilter = MouseFilterEnum.Ignore;
        col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        col.OffsetLeft = 6; col.OffsetTop = 6; col.OffsetRight = -6; col.OffsetBottom = -8;
        AddChild(col);
        _art = new PanelContainer { CustomMinimumSize = new Vector2(92, 62), MouseFilter = MouseFilterEnum.Ignore };
        _goods = Ui.Goods(iconId, 40);
        _goods.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        _art.AddChild(_goods);
        col.AddChild(_art);
        _name = Ui.Text(name, TextStyle.SmallStrong, ellipsis: true);
        _name.SizeFlagsHorizontal = SizeFlags.Fill;
        col.AddChild(Ui.Pad(_name, 2, 0, 0, 0));
        col.AddChild(Ui.Spacer());
        _cost = Ui.HBox(4);
        _cost.MouseFilter = MouseFilterEnum.Ignore;
        col.AddChild(Ui.Pad(_cost, 2, 0, 0, 0));
        SetCost(coins);
        State = BuildCardState.Default;
    }

    /// <summary>Card state; hover is handled by the theme.</summary>
    public BuildCardState State
    {
        get => _state;
        set
        {
            _state = value;
            var locked = value == BuildCardState.Locked;
            var r = UiTokens.RadiusCard;
            var normal = value == BuildCardState.Placing
                ? UiStyles.Box(UiTokens.Surface2, UiTokens.Brass, 2, r)
                : UiStyles.Box(UiTokens.Surface2, null, 0, r);
            var hover = value == BuildCardState.Placing ? normal : UiStyles.Box(UiTokens.Raised, UiTokens.Text3, 1, r);
            AddThemeStyleboxOverride("normal", normal);
            AddThemeStyleboxOverride("hover", locked ? normal : hover);
            AddThemeStyleboxOverride("pressed", normal);
            AddThemeStyleboxOverride("hover_pressed", normal);
            AddThemeStyleboxOverride("disabled", normal);
            AddThemeStyleboxOverride("focus", UiStyles.FocusRing(r));
            _art.AddThemeStyleboxOverride("panel", UiStyles.Box(locked ? UiTokens.Hex("162229") : UiTokens.Raised, null, 0, UiTokens.RadiusInput));
            _goods.Modulate = new Color(1, 1, 1, locked ? 0.35f : 1f);
            Ui.Tint(_name, locked ? UiTokens.Text3 : UiTokens.Text);
        }
    }

    /// <summary>Cost row: coins, and optionally one missing material in red.</summary>
    public void SetCost(int coins, string? missingGood = null, int missingAmount = 0)
    {
        foreach (var c in _cost.GetChildren()) c.QueueFree();
        _cost.AddChild(Ui.Goods("coins", 16));
        _cost.AddChild(Ui.Text(coins.ToString(System.Globalization.CultureInfo.InvariantCulture), TextStyle.Caption, UiTokens.Text2));
        if (missingGood is null) return;
        _cost.AddChild(Ui.Gap(6));
        _cost.AddChild(Ui.Goods(missingGood, 16));
        var miss = Ui.Text(missingAmount.ToString(System.Globalization.CultureInfo.InvariantCulture), TextStyle.Caption, UiTokens.DangerText);
        miss.AddThemeFontOverride("font", UiFonts.BoldTabular);
        _cost.AddChild(miss);
    }

    /// <summary>Locks the card and shows the unlock condition ("120 Settlers").</summary>
    public void SetLocked(string condition)
    {
        foreach (var c in _cost.GetChildren()) c.QueueFree();
        _cost.AddChild(Ui.Icon("lock", 14, UiTokens.Text3));
        _cost.AddChild(Ui.Text(condition, TextStyle.Caption, UiTokens.Text3, ellipsis: true));
        State = BuildCardState.Locked;
    }

    /// <summary>Building tooltip.</summary>
    public TooltipSpec? Tip { get => _tip; set { _tip = value; TooltipText = value?.PlainText ?? ""; } }

    /// <inheritdoc/>
    public override GodotObject? _MakeCustomTooltip(string forText) => _tip is null ? null : RichTooltip.Build(_tip);
}
