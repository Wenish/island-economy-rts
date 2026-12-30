using Godot;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Selectable list card (D01 player and party cards): surface2 ground, raised on hover, raised with a
/// lineStrong outline when selected. The whole card is one click target.</summary>
public sealed partial class SelectCard : PanelContainer
{
    private bool _selected, _hover;
    private TooltipSpec? _tip;

    /// <summary>Raised on click.</summary>
    public event Action? Pressed;

    /// <summary>Creates a card with <paramref name="content"/> (its mouse input is ignored).</summary>
    public SelectCard(Control content, int height, int padH = 16, int padV = 12)
    {
        _padH = padH;
        _padV = padV;
        CustomMinimumSize = new Vector2(0, height);
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        AddChild(content);
        UiWindow.IgnoreMouse(content);
        MouseEntered += () => { _hover = true; Restyle(); };
        MouseExited += () => { _hover = false; Restyle(); };
        Restyle();
    }

    private readonly int _padH, _padV;

    /// <summary>Selected state (outline).</summary>
    public bool Selected { get => _selected; set { _selected = value; Restyle(); } }

    /// <summary>Optional rich tooltip.</summary>
    public TooltipSpec? Tip { get => _tip; set { _tip = value; TooltipText = value?.PlainText ?? ""; } }

    private void Restyle()
    {
        var fill = _selected || _hover ? UiTokens.Raised : UiTokens.Surface2;
        AddThemeStyleboxOverride("panel", _selected
            ? UiStyles.Box(fill, UiTokens.LineStrong, 1, UiTokens.RadiusCard, _padH, _padV)
            : UiStyles.Box(fill, null, 0, UiTokens.RadiusCard, _padH, _padV));
    }

    /// <inheritdoc/>
    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            AcceptEvent();
            if (Pressed is null) return;
            Core.SoundFx.ControlClick();
            Pressed.Invoke();
        }
    }

    /// <inheritdoc/>
    public override GodotObject? _MakeCustomTooltip(string forText) => _tip is null ? null : RichTooltip.Build(_tip);
}

/// <summary>Row with a rich tooltip (agreement and fact rows explain their mechanic on hover).</summary>
public sealed partial class TipRow : HBoxContainer
{
    private readonly TooltipSpec _tip;

    /// <summary>Creates the row; children are added by the caller.</summary>
    public TipRow(TooltipSpec tip, int gap = UiTokens.S8)
    {
        _tip = tip;
        TooltipText = tip.PlainText;
        MouseFilter = MouseFilterEnum.Pass;
        AddThemeConstantOverride("separation", gap);
    }

    /// <inheritdoc/>
    public override GodotObject? _MakeCustomTooltip(string forText) => RichTooltip.Build(_tip);
}
