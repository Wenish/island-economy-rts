using Godot;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Turns a legacy <see cref="UiWindow"/> into the design window (D01, E01, F01): hides the old drag bar and
/// panel, puts a <see cref="WindowFrame"/> into the body and keeps it inside the window zone (README "In-game layout
/// zones": 1440 x 800 at 240,140 on a 1920 x 1080 canvas, smaller canvases shrink it so the top bar and the build dock
/// stay visible). The window keeps its <see cref="UiWindow"/> API (Open, Close, Visible, Title) for the HUD and tests.</summary>
internal static class WindowChrome
{
    /// <summary>Gap between the window and the bottom edge: build dock (64) plus 16 above and below it.</summary>
    private const float BottomReserve = 96;

    /// <summary>Wraps <paramref name="window"/> (its <paramref name="body"/>) in a design frame and returns it.
    /// <paramref name="size"/> is the size at 1920 x 1080. The close X closes the window.</summary>
    public static WindowFrame Apply(UiWindow window, VBoxContainer body, string title, string? hotkey, Vector2 size)
    {
        window.Theme = UiTheme.Get();
        window.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        if (body.GetParent() is VBoxContainer col)
        {
            col.AddThemeConstantOverride("separation", 0);
            foreach (var child in col.GetChildren())
                if (child != body && child is CanvasItem item) item.Visible = false;
        }
        body.AddThemeConstantOverride("separation", 0);
        body.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

        var frame = new WindowFrame(title, hotkey) { SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        frame.CloseRequested += window.Close;
        body.AddChild(frame);

        window.CustomMinimumSize = Vector2.Zero;
        window.VisibilityChanged += () =>
        {
            if (window.Visible) Callable.From(() => Place(window, size)).CallDeferred();
        };
        window.Resized += () => { if (window.Visible && !_placing) Callable.From(() => Place(window, size)).CallDeferred(); };
        return frame;
    }

    private static bool _placing;

    /// <summary>Sizes and centres the window in the window zone of its parent.</summary>
    public static void Place(Control window, Vector2 size)
    {
        if (!GodotObject.IsInstanceValid(window) || !window.IsInsideTree() || !window.Visible) return;
        var area = window.GetParentAreaSize();
        var top = Mathf.Clamp((area.Y - size.Y) / 2, 64, 140);
        var w = Mathf.Min(size.X, area.X - 2 * UiTokens.ContentMinMargin);
        var h = Mathf.Min(size.Y, area.Y - top - BottomReserve);
        var rect = new Rect2(Mathf.Max(UiTokens.ContentMinMargin, (area.X - w) / 2), top, w, h);
        if (window.Position == rect.Position && window.Size == rect.Size) return;
        _placing = true;
        window.CustomMinimumSize = rect.Size;
        window.Position = rect.Position;
        window.Size = rect.Size;
        _placing = false;
    }

    /// <summary>True when <paramref name="window"/> is the visible floating window drawn on top (opened last).</summary>
    public static bool IsTopWindow(Control window)
    {
        if (!window.Visible || window.GetParent() is not { } parent) return false;
        for (var i = parent.GetChildCount() - 1; i >= 0; i--)
        {
            if (parent.GetChild(i) is UiWindow { Visible: true } w) return w == window;
        }
        return false;
    }

    /// <summary>Enter presses <paramref name="primary"/> while the window is on top, no text field has focus and the
    /// chat does not own Enter (multiplayer). Call from <c>_UnhandledKeyInput</c>.</summary>
    public static void HandleEnter(UiWindow window, InputEvent e, KitButton? primary)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } k || k.Keycode is not (Key.Enter or Key.KpEnter)) return;
        if (primary is null || primary.Disabled || !primary.Visible || !primary.IsInsideTree() || !IsTopWindow(window)) return;
        if (window.GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        if (window.GetParent() is Hud { Chat.Visible: true }) return;
        window.GetViewport().SetInputAsHandled();
        primary.EmitSignal(BaseButton.SignalName.Pressed);
    }

    /// <summary>Window buttons are mouse driven: no keyboard focus, so Space keeps pausing the game.</summary>
    public static T NoFocus<T>(T button) where T : Control
    {
        button.FocusMode = Control.FocusModeEnum.None;
        return button;
    }

    /// <summary>Lets clicks pass through <paramref name="node"/> and all its children (rows that are one button).</summary>
    public static void IgnoreMouse(Node node)
    {
        if (node is Control c) c.MouseFilter = Control.MouseFilterEnum.Ignore;
        foreach (var child in node.GetChildren()) IgnoreMouse(child);
    }

    /// <summary>Removes and frees every child.</summary>
    public static void Clear(Node node)
    {
        foreach (var c in node.GetChildren())
        {
            node.RemoveChild(c);
            c.QueueFree();
        }
    }

    /// <summary>Text label with a fixed width (table columns).</summary>
    public static KitLabel Cell(string text, TextStyle style, Color? color, float width, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var l = Ui.Text(text, style, color, ellipsis: true);
        l.HorizontalAlignment = align;
        l.CustomMinimumSize = new Vector2(width, 0);
        l.SizeFlagsHorizontal = width <= 0 ? Control.SizeFlags.ExpandFill : Control.SizeFlags.Fill;
        return l;
    }
}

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
        WindowChrome.IgnoreMouse(content);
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
            Pressed?.Invoke();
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
