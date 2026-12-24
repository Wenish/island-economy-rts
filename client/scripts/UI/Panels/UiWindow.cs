using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Base of every in-game window (E01, F01 to F03, D01, O01, natives, pirates): hosts the kit
/// <see cref="WindowFrame"/> (title, optional subtitle, tabs, close X, body, footer) and keeps the window in its zone.
/// The default zone is the README window zone: 1440 x 800 at 240,140 on a 1920 x 1080 canvas, shrunk on smaller
/// canvases so the top bar and the build dock stay visible. Enter presses the brass <see cref="EnterButton"/> while the
/// window is in front, Esc closes it through the HUD's Esc stack (<see cref="Hud.Escape"/>). The player drags every
/// window by its header (DD-102): it keeps that place until the match ends, a double click on the header resets it.
/// Subclasses build their content into <see cref="Frame"/> in <see cref="Build"/> and update it in
/// <see cref="Refresh"/> (called 4 times a second while visible). Windows only read sim state and submit commands
/// through <see cref="UiActions"/>.</summary>
public abstract partial class UiWindow : PanelContainer
{
    /// <summary>Space below the window: build dock (64) plus 16 above and below it.</summary>
    public const float BottomReserve = 96;

    /// <summary>Space above the window: top bar (48) plus 16.</summary>
    public const float TopReserve = 64;

    private double _refresh;
    private Rect2 _applied;
    /// <summary>Where the player dragged the window, null = its zone.</summary>
    private Vector2? _moved;
    private string _setupTitle = "";

    protected internal SimDriver Driver { get; private set; } = null!;
    protected internal UiActions Actions { get; private set; } = null!;
    protected internal Selection Selection { get; private set; } = null!;

    protected internal GameSimulation Sim => Driver.Sim;
    protected internal int Player => Driver.LocalPlayerId;

    /// <summary>The kit frame (title, tabs, close X, body, footer).</summary>
    protected WindowFrame Frame { get; private set; } = null!;

    /// <summary>The brass primary of the current view (Enter presses it while it is enabled).</summary>
    protected KitButton? PrimaryButton { get; set; }

    /// <summary>Button that Enter presses: <see cref="PrimaryButton"/> unless a window picks it per view.</summary>
    protected virtual KitButton? EnterButton => PrimaryButton;

    /// <summary>Title shown in the frame header (default: the title given to <see cref="Setup"/>).</summary>
    protected virtual string WindowTitle => _setupTitle;

    /// <summary>Keycap next to the close X (null = none).</summary>
    protected virtual string? Hotkey => null;

    /// <summary>Title type style (window title by default, smaller for narrow windows).</summary>
    protected virtual TextStyle TitleStyle => TextStyle.WindowTitle;

    /// <summary>Size at 1920 x 1080 for the default <see cref="Layout"/>.</summary>
    protected virtual Vector2 DesignSize => new(1440, 800);

    /// <summary>Top edge at 1920 x 1080 for the default <see cref="Layout"/>.</summary>
    protected virtual float DesignTop => 140;

    /// <summary>Window title in the frame header.</summary>
    public string Title
    {
        get => Frame.Title;
        set => Frame.Title = value;
    }

    public event Action? Closed;

    /// <summary>Raised when a click brings the open window in front of the others.</summary>
    public event Action? Raised;

    /// <summary>True while the player drags the window.</summary>
    public bool Dragging => Frame.Dragging;

    /// <summary>Asks the HUD to move the camera to a world position (lists, event log).</summary>
    public event Action<Vector3>? JumpRequested;

    protected void JumpTo(Vector3 world) => JumpRequested?.Invoke(world);

    /// <summary>Builds the frame and the content. Called once by the HUD.</summary>
    public void Setup(SimDriver driver, UiActions actions, Selection selection, string title)
    {
        Driver = driver;
        Actions = actions;
        Selection = selection;
        _setupTitle = title;
        Theme = UiTheme.Get();
        ThemeTypeVariation = UiTheme.ClearPanel;
        MouseFilter = MouseFilterEnum.Stop;
        Frame = new WindowFrame(WindowTitle, Hotkey, TitleStyle) { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        Frame.CloseRequested += Close;
        Frame.HeaderDragged += delta =>
        {
            _moved = KeepReachable(Position + delta, Size, GetParentAreaSize());
            ApplyLayout();
        };
        Frame.HeaderDoubleClicked += () =>
        {
            _moved = null;
            ApplyLayout();
        };
        AddChild(Frame);
        VisibilityChanged += () =>
        {
            if (Visible) Callable.From(ApplyLayout).CallDeferred();
        };
        Build();
    }

    /// <summary>Builds the content into <see cref="Frame"/>.</summary>
    protected abstract void Build();

    /// <summary>Updates the displayed values from sim state.</summary>
    public abstract void Refresh();

    /// <summary>Called by <see cref="Open"/> before the first refresh (reset per-open state).</summary>
    protected virtual void OnOpening() { }

    public void Open()
    {
        OnOpening();
        if (!Visible)
        {
            Visible = true;
            SoundFx.Play(Sfx.Click);
        }
        ApplyLayout();
        MoveToFront();
        _refresh = 0.25;
        Refresh();
    }

    public void Close()
    {
        if (!Visible) return;
        Visible = false;
        Closed?.Invoke();
    }

    public void Toggle()
    {
        if (Visible) Close();
        else Open();
    }

    public override void _Process(double delta)
    {
        if (!Visible || Driver?.Sim is null) return;
        ApplyLayout();
        _refresh -= delta;
        if (_refresh > 0) return;
        _refresh = 0.25;
        Refresh();
    }

    // ---------------------------------------------------------------- placement

    /// <summary>Rect of the window on a canvas of <paramref name="canvas"/> UI px. Default: the window zone with
    /// <see cref="DesignSize"/> and <see cref="DesignTop"/>.</summary>
    protected virtual Rect2 Layout(Vector2 canvas) => Zone(canvas, DesignSize.X, DesignSize.Y, DesignTop);

    /// <summary>The window zone (README "In-game layout zones"): <paramref name="width"/> x <paramref name="height"/>
    /// centred, its top at <paramref name="top"/> on a 1920 x 1080 canvas. Smaller canvases shrink and lift it so it
    /// stays between the top bar and the build dock with 64 px side margins. The right edge never reaches further
    /// than <see cref="RightReserve"/> from the screen edge, as in the frames at 1920, so the map cluster stays usable
    /// on narrow screens (1280 x 720 runs at 1600 x 900): there the window shrinks and moves left.</summary>
    public static Rect2 Zone(Vector2 canvas, float width, float height, float top = 140)
    {
        var margin = UiTokens.ContentMinMargin;
        var w = Mathf.Min(width, Mathf.Min(canvas.X - 2 * margin, canvas.X - margin - RightReserve));
        var h = Mathf.Min(height, canvas.Y - TopReserve - BottomReserve);
        var y = Mathf.Clamp(top, TopReserve, Mathf.Max(TopReserve, canvas.Y - BottomReserve - h));
        var x = Mathf.Max(margin, Mathf.Min((canvas.X - w) / 2, canvas.X - RightReserve - w));
        return new Rect2(x, y, w, h);
    }

    /// <summary>Space a window leaves at the right edge: the frames put a 1440 wide window at 240 on 1920, which
    /// overlaps only the left 36 px of the 260 px map cluster.</summary>
    public const float RightReserve = 240;

    /// <summary>Width of the header that always stays on the screen while dragging.</summary>
    private const float DragReachX = 240;

    /// <summary>Height at the lower screen edge that always stays visible while dragging (the header).</summary>
    private const float DragReachY = 64;

    /// <summary>A dragged window may leave the screen partly, but its header stays below the top bar and wide enough
    /// on the screen to grab it again.</summary>
    private static Vector2 KeepReachable(Vector2 position, Vector2 size, Vector2 canvas)
    {
        var reach = Mathf.Min(DragReachX, size.X);
        return new Vector2(
            Mathf.Clamp(position.X, reach - size.X, Mathf.Max(reach - size.X, canvas.X - reach)),
            Mathf.Clamp(position.Y, UiTokens.TopBarHeight, Mathf.Max(UiTokens.TopBarHeight, canvas.Y - DragReachY)));
    }

    /// <summary>Moves and sizes the window to its zone or the place the player dragged it to (also when the screen
    /// size changes).</summary>
    protected void ApplyLayout()
    {
        if (!IsInsideTree()) return;
        var canvas = GetParentAreaSize();
        var r = Layout(canvas);
        if (_moved is { } moved) r.Position = KeepReachable(moved, r.Size, canvas);
        r = new Rect2(r.Position.Round(), r.Size.Round());
        if (r == _applied && Position == r.Position && Size == r.Size) return;
        _applied = r;
        CustomMinimumSize = Vector2.Zero;
        Position = r.Position;
        Size = r.Size;
    }

    // ---------------------------------------------------------------- input

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (!Visible || e is not InputEventKey { Pressed: true, Echo: false } k || k.Keycode is not (Key.Enter or Key.KpEnter)) return;
        if (k.CtrlPressed || k.AltPressed || k.ShiftPressed) return;
        if (EnterButton is not { Disabled: false, Kind: ButtonKind.Primary } primary || !primary.IsVisibleInTree() || !IsFrontWindow()) return;
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        // In multiplayer Enter opens the chat; while it is open Enter belongs to it.
        if (GetParent() is Hud { Chat.Visible: true }) return;
        GetViewport().SetInputAsHandled();
        primary.EmitSignal(BaseButton.SignalName.Pressed);
    }

    /// <summary>Draws the window above the other windows (a click on it).</summary>
    internal void BringToFront()
    {
        if (IsFrontWindow()) return;
        MoveToFront();
        Raised?.Invoke();
    }

    /// <summary>True when no other visible window is drawn above this one.</summary>
    protected bool IsFrontWindow()
    {
        var parent = GetParent();
        if (parent is null) return false;
        for (var i = parent.GetChildCount() - 1; i >= 0; i--)
            if (parent.GetChild(i) is UiWindow { Visible: true } w) return w == this;
        return false;
    }

    // ---------------------------------------------------------------- small builders shared by the windows

    /// <summary>Window buttons are mouse driven: no keyboard focus, so Space keeps pausing the game.</summary>
    internal static T NoFocus<T>(T button) where T : Control
    {
        button.FocusMode = FocusModeEnum.None;
        return button;
    }

    /// <summary>Lets clicks pass through <paramref name="node"/> and all its children (rows that are one button).</summary>
    internal static void IgnoreMouse(Node node)
    {
        if (node is Control c) c.MouseFilter = MouseFilterEnum.Ignore;
        foreach (var child in node.GetChildren()) IgnoreMouse(child);
    }

    /// <summary>Removes and frees every child.</summary>
    internal static void Clear(Node node)
    {
        foreach (var c in node.GetChildren())
        {
            node.RemoveChild(c);
            c.QueueFree();
        }
    }

    /// <summary>Removes and frees every child (old name).</summary>
    protected static void ClearChildren(Node node) => Clear(node);

    /// <summary>Text label with a fixed width (table columns), cut with three dots.</summary>
    internal static KitLabel Cell(string text, TextStyle style, Color? color, float width, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var l = Ui.Text(text, style, color, ellipsis: true);
        l.HorizontalAlignment = align;
        l.CustomMinimumSize = new Vector2(width, 0);
        l.SizeFlagsHorizontal = width <= 0 ? SizeFlags.ExpandFill : SizeFlags.Fill;
        return l;
    }

    /// <summary>Text field with a rich tooltip (LineEdit has no kit tooltip of its own).</summary>
    protected static LineEdit Field(string placeholder, int width, TooltipSpec? tip = null)
    {
        var f = new TipField { PlaceholderText = placeholder, CustomMinimumSize = new Vector2(width, 30), Spec = tip, SelectAllOnFocus = true };
        f.AddThemeStyleboxOverride("normal", UiStyles.Input(UiTokens.Line, 10, 4));
        f.AddThemeStyleboxOverride("focus", UiStyles.Input(UiTokens.Focus, 10, 4));
        f.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        f.AddThemeFontSizeOverride("font_size", 13);
        if (tip is not null) f.TooltipText = tip.PlainText;
        return f;
    }

    private sealed partial class TipField : LineEdit
    {
        public TooltipSpec? Spec;
        public override GodotObject? _MakeCustomTooltip(string forText) => Spec is null ? null : RichTooltip.Build(Spec);
    }
}
