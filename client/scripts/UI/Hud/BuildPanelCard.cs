using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.UI;

/// <summary>H02 build card, 88 x 128: art tile 76 x 46 with the output good (34 px), name (SemiBold 12, up to two
/// lines), coin cost and the first missing material in red. Locked cards show a lock in the art tile and how far the
/// player is, tier icon and "42 / 75" (DD-127). States: default
/// (surface2), hover (raised + text3 outline 2), placing (brass outline 2), locked (dim art, text3). Mouse filter
/// pass so wheel and drag reach the card row.</summary>
public sealed partial class BuildPanelCard : Button
{
    public const int CardWidth = 88;
    public const int CardHeight = 128;

    private readonly Panel _art;
    private readonly TextureRect _image;
    private readonly TextureRect _lock;
    private readonly Label _name;
    private readonly HBoxContainer _cost;
    private bool _placing, _locked, _hovered;
    private BuildEntryState _state;
    private bool _hasState;

    public BuildEntry Entry { get; }

    public BuildPanelCard(BuildEntry entry)
    {
        Entry = entry;
        Name = "Card_" + entry.Key.Replace(':', '_');
        CustomMinimumSize = new Vector2(CardWidth, CardHeight);
        SizeFlagsVertical = SizeFlags.ShrinkBegin;
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Pass;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        ToggleMode = false;

        _art = new Panel { Position = new Vector2(6, 6), Size = new Vector2(76, 46), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_art);
        if (entry.ArtGood is { } good)
            _image = Ui.Goods(good, 34);
        else
            _image = Ui.Icon(entry.ArtIcon, 30, UiTokens.Text2);
        _image.Position = new Vector2(27, 12);
        _image.Size = new Vector2(34, 34);
        AddChild(_image);
        _lock = Ui.Icon("lock", 13, UiTokens.Text3);
        _lock.Position = new Vector2(65, 10);
        _lock.Size = new Vector2(13, 13);
        _lock.MouseFilter = MouseFilterEnum.Ignore;
        _lock.Visible = false;
        AddChild(_lock);

        _name = new Label
        {
            // Two lines at most, a longer name is cut with three dots (text rule 4) and shows in full in the tooltip.
            Text = TextFit.FitLines(entry.Name, UiFonts.SemiBold, 12, 76, 2),
            Position = new Vector2(8, 57),
            Size = new Vector2(76, 32),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MaxLinesVisible = 2,
            ClipText = true,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _name.AddThemeFontOverride("font", UiFonts.SemiBold);
        _name.AddThemeFontSizeOverride("font_size", 12);
        _name.AddThemeConstantOverride("line_spacing", -2);
        AddChild(_name);

        _cost = new HBoxContainer { Position = new Vector2(8, 101), Size = new Vector2(76, 16), MouseFilter = MouseFilterEnum.Ignore };
        _cost.AddThemeConstantOverride("separation", 3);
        AddChild(_cost);
        MouseEntered += () => { _hovered = true; ApplyStyle(); };
        MouseExited += () => { _hovered = false; ApplyStyle(); };
        ApplyStyle();
    }

    /// <summary>True while this card's building is being placed (brass outline).</summary>
    public bool Placing
    {
        get => _placing;
        set
        {
            if (_placing == value) return;
            _placing = value;
            ApplyStyle();
        }
    }

    public bool Locked => _locked;

    /// <summary>Updates cost, missing material and lock; rebuilds only when something changed.</summary>
    /// <returns>True when the card changed.</returns>
    public bool SetState(BuildEntryState state)
    {
        if (_hasState && state == _state) return false;
        _hasState = true;
        _state = state;
        _locked = state.Locked;
        _lock.Visible = _locked;
        foreach (var c in _cost.GetChildren())
        {
            _cost.RemoveChild(c);
            c.QueueFree();
        }
        if (state.Lock is { Progress: { TierId: { } tier } progress })
        {
            if (UiIcons.HasIcon("tier_" + tier)) _cost.AddChild(Ui.Icon("tier_" + tier, 14, UiTokens.Text3));
            _cost.AddChild(Number(progress.Have.ToString(CultureInfo.InvariantCulture), UiTokens.Text));
            _cost.AddChild(Number("/ " + progress.Need.ToString(CultureInfo.InvariantCulture), UiTokens.Text3));
        }
        else if (state.Lock is { } locked)
        {
            var cond = new KitLabel { Text = locked.Text, Ellipsis = true, MouseFilter = MouseFilterEnum.Ignore };
            cond.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            cond.AddThemeFontOverride("font", UiFonts.Regular);
            cond.AddThemeFontSizeOverride("font_size", 11);
            cond.AddThemeColorOverride("font_color", UiTokens.Text3);
            _cost.AddChild(cond);
        }
        else
        {
            _cost.AddChild(Ui.Goods("coins", 15));
            _cost.AddChild(Number(state.Coins.ToString(CultureInfo.InvariantCulture), state.CoinsShort));
            if (state.MissingGood is { } good)
            {
                _cost.AddChild(Ui.Gap(5));
                _cost.AddChild(Ui.Goods(good, 15));
                _cost.AddChild(Number(state.MissingAmount.ToString(CultureInfo.InvariantCulture), true));
            }
        }
        ApplyStyle();
        return true;
    }

    private static Label Number(string text, Color color)
    {
        var l = Number(text, false);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    private static Label Number(string text, bool missing)
    {
        var l = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
        l.AddThemeFontOverride("font", missing ? UiFonts.BoldTabular : UiFonts.SemiBoldTabular);
        l.AddThemeFontSizeOverride("font_size", 12);
        l.AddThemeColorOverride("font_color", missing ? UiTokens.DangerText : UiTokens.Text2);
        return l;
    }

    private void ApplyStyle()
    {
        var r = UiTokens.RadiusCard;
        StyleBoxFlat box;
        if (_placing) box = UiStyles.Box(_hovered ? UiTokens.Raised : UiTokens.Surface2, UiTokens.Brass, 2, r);
        else if (_hovered && !_locked) box = UiStyles.Box(UiTokens.Raised, UiTokens.Text3, 2, r);
        else if (_hovered) box = UiStyles.Box(UiTokens.Raised, null, 0, r);
        else box = UiStyles.Box(UiTokens.Surface2, null, 0, r);
        foreach (var s in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            AddThemeStyleboxOverride(s, box);
        _art.AddThemeStyleboxOverride("panel", UiStyles.Box(_locked ? UiTokens.Bg.Lerp(UiTokens.Surface, 0.6f) : UiTokens.Raised, null, 0, UiTokens.RadiusInput));
        if (_placing || _hovered) _art.AddThemeStyleboxOverride("panel", UiStyles.Box(_locked ? UiTokens.Bg.Lerp(UiTokens.Surface, 0.6f) : UiTokens.RaisedHover, null, 0, UiTokens.RadiusInput));
        _image.Modulate = new Color(1, 1, 1, _locked ? 0.35f : 1f);
        _name.AddThemeColorOverride("font_color", _locked ? UiTokens.Text3 : UiTokens.Text);
    }
}
