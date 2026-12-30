using Godot;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>Modal dialog (rule 9, DS "Dialogs"): scrim, fixed title, scrolling body, fixed footer with the ghost
/// cancel left and the brass primary right. Width fixed per dialog (560 to 640), height grows with the body up to
/// screen height minus 128, then the body scrolls. Enter = primary, Esc = cancel. Open with <see cref="Open"/>.</summary>
public sealed partial class ModalDialog : Control
{
    private readonly PanelContainer _frame;
    private readonly ScrollRegion _scroll;
    private readonly HBoxContainer _footer;
    private readonly HBoxContainer _footerLeft;
    private readonly HBoxContainer _footerRight;
    private readonly KitLabel _title;
    private KitButton? _primary;
    private Action? _onCancel;

    /// <summary>Raised once when the dialog closes (any way).</summary>
    public event Action? Closed;

    /// <summary>Body column (scrolls when it outgrows the dialog).</summary>
    public VBoxContainer Body => _scroll.Content;

    /// <summary>Title text.</summary>
    public string Title { get => _title.Text; set => _title.Text = value; }

    /// <summary>Creates a dialog <paramref name="width"/> px wide. <paramref name="dividers"/> draws lines under the
    /// title and above the footer (lists); plain dialogs only separate the footer.</summary>
    public ModalDialog(string title, int width = 560, bool dividers = false)
    {
        Theme = UiTheme.Get();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(Ui.Scrim());

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);
        _frame = new PanelContainer { ThemeTypeVariation = UiTheme.DialogPanel, CustomMinimumSize = new Vector2(width, 0) };
        center.AddChild(_frame);
        var col = Ui.VBox(0);
        _frame.AddChild(col);

        var p = UiTokens.DialogPadding;
        _title = Ui.Text(title, TextStyle.ModalTitle, ellipsis: true);
        col.AddChild(Ui.Pad(_title, p, 28, p, dividers ? 16 : 12));
        if (dividers) col.AddChild(Ui.Divider());

        _scroll = new ScrollRegion(UiTokens.S12) { SizeFlagsVertical = SizeFlags.Fill };
        var bodyPad = Ui.Pad(_scroll, p, dividers ? 8 : 4, p - 8, 20);
        col.AddChild(bodyPad);
        Body.MinimumSizeChanged += FitHeight;

        col.AddChild(Ui.Divider());
        _footer = Ui.HBox(12);
        _footerLeft = Ui.HBox(12);
        _footerRight = Ui.HBox(12);
        _footer.AddChild(_footerLeft);
        _footer.AddChild(Ui.Spacer());
        _footer.AddChild(_footerRight);
        col.AddChild(Ui.Pad(_footer, 24, 20, 24, 24));
    }

    /// <summary>Sets the brass primary (right). Enter triggers it while it is enabled.</summary>
    public KitButton SetPrimary(string text, Action onPressed, string? disabledReason = null)
    {
        _primary?.QueueFree();
        _primary = Ui.Btn(text, ButtonKind.Primary, onPressed, "Enter", size: ButtonSize.Dialog, disabledReason: disabledReason);
        _primary.CustomMinimumSize = new Vector2(Math.Max(160, _primary.CustomMinimumSize.X), _primary.CustomMinimumSize.Y);
        _footerRight.AddChild(_primary);
        return _primary;
    }

    /// <summary>Sets the cancel action (ghost, left, Esc). Without one Esc just closes.</summary>
    public KitButton SetCancel(string text = "Cancel", Action? onCancel = null, ButtonKind kind = ButtonKind.Ghost)
    {
        _onCancel = onCancel;
        var b = Ui.Btn(text, kind, Cancel, "Esc", size: ButtonSize.Dialog);
        b.CustomMinimumSize = new Vector2(140, b.CustomMinimumSize.Y);
        if (kind == ButtonKind.Ghost) _footerLeft.AddChild(b); else _footerRight.AddChild(b);
        if (kind != ButtonKind.Ghost) _footerRight.MoveChild(b, 0);
        return b;
    }

    /// <summary>Adds a further secondary button next to the primary.</summary>
    public KitButton AddSecondary(string text, Action onPressed)
    {
        var b = Ui.Btn(text, ButtonKind.Secondary, onPressed, size: ButtonSize.Dialog);
        _footerRight.AddChild(b);
        _footerRight.MoveChild(b, 0);
        return b;
    }

    /// <summary>Shows the dialog on the modal layer.</summary>
    public ModalDialog Open()
    {
        var layer = PopupLayer.Modals;
        if (layer.IsInsideTree()) layer.AddChild(this); else layer.CallDeferred(Node.MethodName.AddChild, this);
        return this;
    }

    /// <summary>Closes without running the cancel action.</summary>
    public void Close()
    {
        if (IsQueuedForDeletion()) return;
        QueueFree();
        Closed?.Invoke();
    }

    private void Cancel()
    {
        var cb = _onCancel;
        Close();
        cb?.Invoke();
    }

    /// <inheritdoc/>
    public override void _Ready()
    {
        GetViewport().SizeChanged += FitHeight;
        FitHeight();
        // No focus grab: mouse players would see a focus ring on open. Enter reaches the primary through _Input and
        // Tab starts keyboard focus (same rule as the menus).
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        if (GetViewport() is { } vp) vp.SizeChanged -= FitHeight;
    }

    private void FitHeight()
    {
        if (!IsInsideTree()) return;
        var screen = GetViewportRect().Size.Y;
        var frameMin = _frame.GetCombinedMinimumSize().Y - _scroll.CustomMinimumSize.Y;
        var available = screen - UiTokens.DialogScreenMargin - frameMin;
        _scroll.CustomMinimumSize = new Vector2(0, Math.Max(60, Math.Min(Body.GetCombinedMinimumSize().Y, available)));
    }

    /// <inheritdoc/>
    public override void _Input(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (k.Keycode == Key.Escape)
        {
            GetViewport().SetInputAsHandled();
            Core.SoundFx.ControlClick();
            Cancel();
        }
        else if (k.Keycode is Key.Enter or Key.KpEnter && GetViewport().GuiGetFocusOwner() is not LineEdit and not TextEdit
                 && _primary is { Disabled: false })
        {
            GetViewport().SetInputAsHandled();
            _primary.EmitSignal(BaseButton.SignalName.Pressed);
        }
    }
}

/// <summary>In-game window frame (E01, F01, D01, O01): r10 surface with shadow, header with Spectral title and an
/// optional subtitle, tabs, header extras (scope selector, keycap) and the close X, body with 28 px padding (or none,
/// see <see cref="FlushBody"/>), optional footer with secondary actions left and the brass primary right. In game
/// every window gets it from <c>UiWindow</c>, which also places it (240,140 with 1440 x 800 at 100 %).</summary>
public sealed partial class WindowFrame : PanelContainer
{
    private readonly KitLabel _title;
    private readonly KitLabel _subtitle;
    private readonly HBoxContainer _header;
    private readonly HBoxContainer _footerLeft, _footerRight;
    private readonly Control _footerBlock;

    /// <summary>Raised by the close X (the host also closes on Esc through its layer stack).</summary>
    public event Action? CloseRequested;

    /// <summary>Raised while the player drags the header: how far the header has to move so that the pressed point is
    /// under the mouse again. The host moves the window.</summary>
    public event Action<Vector2>? HeaderDragged;

    /// <summary>Raised by a double click on the header (the host puts the window back to its default place).</summary>
    public event Action? HeaderDoubleClicked;

    /// <summary>True while the player drags the header.</summary>
    public bool Dragging { get; private set; }

    private const float DragThreshold = 4;
    private readonly Control _dragArea;
    private Vector2? _grab;

    /// <summary>Tabs in the header (empty until <see cref="AddTabs"/>).</summary>
    public TabStrip Tabs { get; }

    /// <summary>Controls right of the tabs, before the keycap and close X (scope selector).</summary>
    public HBoxContainer HeaderExtras { get; }

    /// <summary>Body area (28 px window padding).</summary>
    public MarginContainer Body { get; }

    /// <summary>Window title.</summary>
    public string Title { get => _title.Text; set { if (_title.Text != value) _title.Text = value; } }

    /// <summary>Quiet line next to the title ("Ships 7 of 12", "Native village"). Empty hides it.</summary>
    public string Subtitle
    {
        get => _subtitle.Text;
        set
        {
            if (_subtitle.Text != value) _subtitle.Text = value;
            _subtitle.Visible = value.Length > 0;
        }
    }

    /// <summary>True removes the 28 px body padding: the content brings its own (split views with full-height
    /// dividers, tables that run to the edges).</summary>
    public bool FlushBody
    {
        get => _flush;
        set
        {
            _flush = value;
            var side = value ? 0 : UiTokens.WindowPadding;
            var vertical = value ? 0 : 18;
            Body.AddThemeConstantOverride("margin_left", side);
            Body.AddThemeConstantOverride("margin_right", side);
            Body.AddThemeConstantOverride("margin_top", vertical);
            Body.AddThemeConstantOverride("margin_bottom", vertical);
        }
    }
    private bool _flush;

    /// <summary>Creates a frame. <paramref name="hotkey"/> shows as keycap next to the close X ("G").
    /// <paramref name="titleStyle"/> picks the title size (window title 28 by default, detail heading for narrow
    /// windows).</summary>
    public WindowFrame(string title, string? hotkey = null, TextStyle titleStyle = TextStyle.WindowTitle)
    {
        Theme = UiTheme.Get();
        ThemeTypeVariation = UiTheme.WindowPanel;
        MouseFilter = MouseFilterEnum.Stop;
        var col = Ui.VBox(0);
        AddChild(col);

        _header = Ui.HBox(36);
        var titles = Ui.HBox(12);
        titles.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        _title = Ui.Text(title, titleStyle);
        titles.AddChild(_title);
        _subtitle = Ui.Text("", TextStyle.Secondary, UiTokens.Text3);
        _subtitle.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _subtitle.Visible = false;
        titles.AddChild(_subtitle);
        _header.AddChild(titles);
        Tabs = new TabStrip(Array.Empty<string>(), -1, windowStyle: true) { SizeFlagsVertical = SizeFlags.ShrinkEnd };
        _header.AddChild(Tabs);
        _header.AddChild(Ui.Spacer());
        HeaderExtras = Ui.HBox(16);
        HeaderExtras.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _header.AddChild(HeaderExtras);
        var right = Ui.HBox(12);
        if (hotkey is not null) right.AddChild(new Keycap(hotkey) { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        right.AddChild(Ui.IconBtn("close", "Close", () => CloseRequested?.Invoke(), "Esc", bare: true, iconSize: 22));
        _header.AddChild(right);
        // Buttons, tabs and dropdowns in the header keep their clicks, everything else in it is the drag handle.
        _dragArea = Ui.Pad(_header, UiTokens.WindowPadding, 10, 18, 0);
        _dragArea.MouseFilter = MouseFilterEnum.Stop;
        _dragArea.MouseDefaultCursorShape = CursorShape.Move;
        _dragArea.GuiInput += OnHeaderInput;
        _dragArea.VisibilityChanged += EndDrag;
        col.AddChild(_dragArea);
        col.AddChild(Ui.Divider());

        Body = new MarginContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        FlushBody = false;
        col.AddChild(Body);

        var footer = Ui.HBox(12);
        _footerLeft = Ui.HBox(12);
        _footerRight = Ui.HBox(12);
        footer.AddChild(_footerLeft);
        footer.AddChild(Ui.Spacer());
        footer.AddChild(_footerRight);
        var block = Ui.VBox(0);
        block.AddChild(Ui.Divider());
        block.AddChild(Ui.Pad(footer, UiTokens.WindowPadding, 16));
        block.Visible = false;
        _footerBlock = block;
        col.AddChild(block);
    }

    private void OnHeaderInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true, DoubleClick: true }:
                EndDrag();
                HeaderDoubleClicked?.Invoke();
                _dragArea.AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                EndDrag();
                if (button.Pressed) _grab = button.Position;
                _dragArea.AcceptEvent();
                break;
            case InputEventMouseMotion motion when _grab is { } grab:
                if ((motion.ButtonMask & MouseButtonMask.Left) == 0)
                {
                    EndDrag();
                    break;
                }
                // Positions are local to the header, which moves along: the difference is what is left to move.
                var delta = motion.Position - grab;
                if (!Dragging && delta.Length() < DragThreshold) break;
                Dragging = true;
                HeaderDragged?.Invoke(delta);
                _dragArea.AcceptEvent();
                break;
        }
    }

    private void EndDrag()
    {
        _grab = null;
        Dragging = false;
    }

    /// <summary>Adds header tabs; listen to <see cref="TabStrip.TabChanged"/> on <see cref="Tabs"/>.</summary>
    public void AddTabs(params string[] tabs)
    {
        foreach (var t in tabs) Tabs.AddTab(t);
        if (Tabs.Selected < 0) Tabs.Selected = 0;
    }

    /// <summary>Puts <paramref name="content"/> into the body (replaces earlier content).</summary>
    public void SetContent(Control content)
    {
        foreach (var c in Body.GetChildren()) { Body.RemoveChild(c); c.QueueFree(); }
        Body.AddChild(content);
    }

    /// <summary>Adds a footer button on the left (secondary actions, danger).</summary>
    public T AddFooterLeft<T>(T control) where T : Control
    {
        _footerLeft.AddChild(control);
        _footerBlock.Visible = true;
        return control;
    }

    /// <summary>Adds a footer control on the right; the primary goes last.</summary>
    public T AddFooterRight<T>(T control) where T : Control
    {
        _footerRight.AddChild(control);
        _footerBlock.Visible = true;
        return control;
    }
}

/// <summary>Priority of a <see cref="NotificationCard"/>.</summary>
public enum NotificationPriority
{
    /// <summary>Dark red ground, red warning icon. Stays until solved or closed.</summary>
    Urgent,
    /// <summary>Amber warning icon. Fades after 12 s into the Events log.</summary>
    Warning,
    /// <summary>Blue info icon. Fades after 12 s into the Events log.</summary>
    Info,
}

/// <summary>Notification card (340 x 100): icon, title, one sentence, game time, jump link, close X. Click anywhere
/// jumps (<see cref="Activated"/>). Also usable as a toast without link.</summary>
public sealed partial class NotificationCard : PanelContainer
{
    /// <summary>Raised when the card or its link is clicked.</summary>
    public event Action? Activated;

    /// <summary>Raised by the close X.</summary>
    public event Action? Dismissed;

    /// <summary>Priority this card was built with.</summary>
    public NotificationPriority Priority { get; }

    /// <summary>Creates a card. <paramref name="link"/> names the jump ("Go to Trading Post").</summary>
    public NotificationCard(NotificationPriority priority, string title, string body, string? time = null, string? link = null, int width = 340)
    {
        Priority = priority;
        CustomMinimumSize = new Vector2(width, 0);
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = link is null ? CursorShape.Arrow : CursorShape.PointingHand;
        var urgent = priority == NotificationPriority.Urgent;
        var box = urgent
            ? UiStyles.Box(UiTokens.UrgentFill, UiTokens.UrgentLine, 1, UiTokens.RadiusPanel, 14, 14)
            : UiStyles.Box(new Color(UiTokens.Surface, 0.98f), UiTokens.Line, 1, UiTokens.RadiusPanel, 14, 14);
        AddThemeStyleboxOverride("panel", box.WithShadow(10, 6));

        var row = Ui.HBox(10);
        row.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(row);
        var (icon, color) = priority switch
        {
            NotificationPriority.Urgent => ("warning", UiTokens.DangerText),
            NotificationPriority.Warning => ("warning", UiTokens.Warning),
            _ => ("info", UiTokens.Focus),
        };
        var ic = Ui.Icon(icon, 20, color);
        ic.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        row.AddChild(ic);

        var col = Ui.VBox(2);
        col.MouseFilter = MouseFilterEnum.Ignore;
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(col);
        var head = Ui.HBox(8);
        head.MouseFilter = MouseFilterEnum.Ignore;
        var t = Ui.Text(title, TextStyle.CardTitle, ellipsis: true);
        head.AddChild(t);
        var close = Ui.IconBtn("close", "Close", () => Dismissed?.Invoke(), null, bare: true, iconSize: 14);
        close.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        head.AddChild(close);
        col.AddChild(head);
        var b = Ui.Paragraph(body, TextStyle.Small);
        b.MouseFilter = MouseFilterEnum.Ignore;
        col.AddChild(b);
        if (time is not null || link is not null)
        {
            col.AddChild(Ui.Gap(0, 10));
            var foot = Ui.HBox(8);
            foot.MouseFilter = MouseFilterEnum.Ignore;
            var tl = Ui.Text(time ?? "", TextStyle.Caption);
            tl.AddThemeFontOverride("font", UiFonts.RegularTabular);
            foot.AddChild(tl);
            foot.AddChild(Ui.Spacer());
            if (link is not null)
            {
                var l = Ui.Text(link, TextStyle.Caption, UiTokens.Focus);
                l.AddThemeFontOverride("font", UiFonts.Bold);
                foot.AddChild(l);
            }
            col.AddChild(foot);
        }
    }

    /// <inheritdoc/>
    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            AcceptEvent();
            if (Activated is null) return;
            Core.SoundFx.ControlClick();
            Activated.Invoke();
        }
    }
}
