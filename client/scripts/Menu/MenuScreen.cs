using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Base of every menu screen (Penpot frames 01 to 12, DD-087). The shell is the same on every screen so
/// players always find things in the same place (design README rules 1, 9 and 10):
/// <list type="bullet">
/// <item>opaque <c>bg</c> ground (the main screen is transparent so the <see cref="MenuBackdrop"/> shows),</item>
/// <item>header with the breadcrumb overline (<see cref="Breadcrumb"/>) and the Spectral screen title (<see cref="Title"/>),</item>
/// <item><see cref="Body"/>: the content area between header and footer. Pages never scroll, put lists into a
/// <see cref="ScrollRegion"/> or <see cref="DataTable"/> inside it,</item>
/// <item>fixed footer bar: Back (ghost, Esc) bottom left, a note (<see cref="SetFooterNote"/>), secondary buttons
/// (<see cref="AddFooterButton"/>) and the one brass primary (<see cref="SetPrimary"/>, Enter) bottom right.</item>
/// </list>
/// Header, body and footer share one content column: at most <see cref="MaxContentWidth"/> wide, centred, with at least
/// <see cref="UiTokens.ContentMinMargin"/> to the screen edges. On 21:9 only the ground gets wider.
/// Hosts: <see cref="MainMenu"/> stacks screens full screen, calls <see cref="OnShown"/> whenever a screen comes on
/// top, routes Esc to <see cref="RequestBack"/> and sets <see cref="Back"/> and <see cref="Push"/>. Other hosts (the
/// in-game match menu) add the screen full rect on their own layer and set <see cref="Back"/>.</summary>
public abstract partial class MenuScreen : Control
{
    /// <summary>DD-084: content column maximum width; the backdrop keeps the full width.</summary>
    public const float MaxContentWidth = UiTokens.ContentMaxWidth;

    private readonly List<MarginContainer> _columns = new();
    private KitLabel? _note;
    private KitButton? _primary;
    private Action? _primaryAction;
    private KitLabel? _title;

    /// <summary>Content area of the column between header and footer (fills the height, never scrolls itself unless a
    /// legacy screen sets <see cref="ScrollBody"/>).</summary>
    protected VBoxContainer Body = null!;

    /// <summary>Right footer group: secondary buttons, then the primary (added last). Legacy screens add their own
    /// buttons here.</summary>
    protected HBoxContainer Footer = null!;

    /// <summary>Left footer group (Back sits here).</summary>
    protected HBoxContainer FooterLeft = null!;

    /// <summary>Right end of the header row, bottom aligned with the title (lobby status, Invite friends). Empty by
    /// default.</summary>
    protected HBoxContainer HeaderRight = null!;

    /// <summary>Back button (null on root screens).</summary>
    protected KitButton? BackButton { get; private set; }

    /// <summary>Navigation callbacks set by the host (main menu or in-game menu).</summary>
    public Action? Back { get; set; }

    /// <summary>Opens another screen on top of this one.</summary>
    public Action<MenuScreen>? Push { get; set; }

    /// <summary>Spectral screen title.</summary>
    public abstract string Title { get; }

    /// <summary>Overline above the title (where the screen was opened from), null for none.</summary>
    public virtual string? Breadcrumb => "Main menu";

    /// <summary>Breadcrumb set by the host (the in-game match menu shows "Match menu"). Wins over <see cref="Breadcrumb"/>.</summary>
    public string? BreadcrumbOverride { get; set; }

    /// <summary>Label of the Back button (ghost, bottom left, Esc).</summary>
    public virtual string BackText => "Back";

    /// <summary>False: no breadcrumb and title (main screen).</summary>
    protected virtual bool ShowHeader => true;

    /// <summary>False: no footer bar (main screen).</summary>
    protected virtual bool ShowFooter => true;

    /// <summary>False: transparent ground so the menu backdrop shows (main screen).</summary>
    protected virtual bool Opaque => true;

    /// <summary>Legacy: wrap <see cref="Body"/> in a scroll region. New screens keep false (pages never scroll).</summary>
    protected virtual bool ScrollBody => false;

    /// <summary>Legacy sizing hints (old centred panel menu). The shell ignores them.</summary>
    public virtual float PreferredWidth => MaxContentWidth;

    /// <summary>Legacy sizing hint, ignored by the shell.</summary>
    public virtual float PreferredHeight => 900;

    /// <summary>Current width of the content column in UI px.</summary>
    protected float ContentWidth => Math.Max(0, Size.X - 2 * ColumnMargin(Size.X, ColumnMaxWidth));

    /// <summary>Widest the content column gets. The 21:9 lobby adds its 400 px chat side panel here.</summary>
    protected virtual float ColumnMaxWidth => MaxContentWidth;

    /// <summary>Primary button set by <see cref="SetPrimary"/>.</summary>
    protected KitButton? PrimaryButton => _primary;

    /// <inheritdoc/>
    public override void _Ready()
    {
        Theme = UiTheme.Get();
        if (GetParent() is not Container) SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(Math.Max(CustomMinimumSize.X, 960), Math.Max(CustomMinimumSize.Y, 560));
        if (Opaque)
        {
            var ground = new ColorRect { Color = UiTokens.Bg, MouseFilter = MouseFilterEnum.Ignore };
            ground.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(ground);
        }
        var root = Ui.VBox(0);
        root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(root);

        HeaderRight = Ui.HBox(UiTokens.S24);
        HeaderRight.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        if (ShowHeader)
        {
            var head = Ui.VBox(2);
            head.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            if ((BreadcrumbOverride ?? Breadcrumb) is { Length: > 0 } crumb) head.AddChild(Ui.Overline(crumb));
            _title = Ui.Text(Title, TextStyle.ScreenTitle, ellipsis: true);
            head.AddChild(_title);
            var headRow = Ui.HBox(UiTokens.S24, head, HeaderRight);
            root.AddChild(Column(headRow, 48, 18));
        }

        Body = Ui.VBox(UiTokens.S16);
        Body.SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Control bodyHost = Body;
        if (ScrollBody)
        {
            var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
            scroll.AddChild(Body);
            bodyHost = scroll;
        }
        var bodyColumn = Column(bodyHost, ShowHeader ? 0 : 0, ShowFooter ? UiTokens.S16 : 0);
        bodyColumn.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(bodyColumn);

        FooterLeft = Ui.HBox(UiTokens.S12);
        Footer = Ui.HBox(UiTokens.S16);
        if (ShowFooter)
        {
            var bar = new PanelContainer();
            var box = UiStyles.Box(UiTokens.Surface, null, 0, 0);
            box.BorderColor = UiTokens.Line;
            box.BorderWidthTop = 1;
            bar.AddThemeStyleboxOverride("panel", box);
            var row = Ui.HBox(UiTokens.S16);
            row.AddChild(FooterLeft);
            row.AddChild(Ui.Spacer());
            _note = Ui.Text("", TextStyle.Secondary, UiTokens.Warning);
            _note.HorizontalAlignment = HorizontalAlignment.Right;
            _note.Visible = false;
            row.AddChild(_note);
            row.AddChild(Footer);
            bar.AddChild(Column(row, 31, 32));
            root.AddChild(bar);
            if (Back is not null)
            {
                BackButton = Ui.Btn(BackText, ButtonKind.Ghost, RequestBack, "Esc", size: ButtonSize.Dialog);
                BackButton.CustomMinimumSize = new Vector2(140, BackButton.CustomMinimumSize.Y);
                FooterLeft.AddChild(BackButton);
            }
        }
        Build();
        ApplyColumn();
    }

    /// <summary>Changes the screen title after it was built (lobby name known later).</summary>
    protected void SetTitle(string text)
    {
        if (_title is not null) _title.Text = text;
    }

    /// <summary>Builds the screen content into <see cref="Body"/> and the footer.</summary>
    protected abstract void Build();

    /// <summary>Called by the menu every frame while visible (status polling).</summary>
    public virtual void Tick(double delta) { }

    /// <summary>Called when the screen is popped (leave lobbies, stop connecting, ...).</summary>
    public virtual void OnClosed() { }

    /// <summary>Called by the host each time this screen comes on top (pushed, or revealed after a pop): refresh
    /// lists here. Focus is cleared so no focus ring shows for mouse users; the first arrow or Tab key focuses
    /// <see cref="EnterTarget"/> and Enter presses it while nothing has focus.</summary>
    public virtual void OnShown()
    {
        Callable.From(() => { if (IsInsideTree()) GetViewport().GuiReleaseFocus(); }).CallDeferred();
    }

    /// <summary>Button pressed by Enter while no control has focus, and focused by the first arrow or Tab key.
    /// Defaults to the footer primary.</summary>
    protected virtual BaseButton? EnterTarget => _primary;

    /// <summary>Back button and Esc: asks <see cref="InterceptBack"/> first (unsaved changes), then calls
    /// <see cref="Back"/>.</summary>
    public void RequestBack()
    {
        if (Back is null) return;
        if (InterceptBack(() => Back?.Invoke())) return;
        Back.Invoke();
    }

    /// <summary>Override to stop leaving (e.g. "Apply or discard?"). Return true when intercepted and call
    /// <paramref name="leave"/> later to actually go back.</summary>
    protected virtual bool InterceptBack(Action leave) => false;

    /// <summary>Sets the one brass primary of this screen (bottom right, Enter). Replaces an earlier one.</summary>
    protected KitButton SetPrimary(string text, Action onPressed, string? disabledReason = null, int width = 240)
    {
        _primary?.QueueFree();
        _primaryAction = onPressed;
        _primary = Ui.Btn(text, ButtonKind.Primary, () => _primaryAction?.Invoke(), "Enter", size: ButtonSize.Dialog, disabledReason: disabledReason);
        _primary.CustomMinimumSize = new Vector2(width, _primary.CustomMinimumSize.Y);
        Footer.AddChild(_primary);
        return _primary;
    }

    /// <summary>Changes the primary's label and action (e.g. Connect / Join lobby per tab).</summary>
    protected void UpdatePrimary(string text, Action onPressed, string? disabledReason = null)
    {
        if (_primary is null) { SetPrimary(text, onPressed, disabledReason); return; }
        _primary.Text = text;
        _primaryAction = onPressed;
        _primary.DisabledReason = disabledReason;
    }

    /// <summary>Adds a footer button left of the primary (secondary by default, 200 x 48).</summary>
    protected KitButton AddFooterButton(string text, Action onPressed, string? key = null, ButtonKind kind = ButtonKind.Secondary, int width = 200)
    {
        var b = Ui.Btn(text, kind, onPressed, key, size: ButtonSize.Dialog);
        b.CustomMinimumSize = new Vector2(width, b.CustomMinimumSize.Y);
        Footer.AddChild(b);
        if (_primary is not null) Footer.MoveChild(_primary, Footer.GetChildCount() - 1);
        return b;
    }

    /// <summary>Text left of the footer buttons ("2 unsaved changes", why the primary is disabled). Empty hides it.</summary>
    protected void SetFooterNote(string text, Color? color = null)
    {
        if (_note is null) return;
        _note.Text = text;
        Ui.Tint(_note, color ?? UiTokens.Text3);
        _note.Visible = !string.IsNullOrEmpty(text);
    }

    /// <summary>Error or info line in the footer (legacy screens and connection errors).</summary>
    protected void ShowStatus(string text, bool error = true) => SetFooterNote(text, error ? UiTokens.DangerLabel : UiTokens.Success);

    /// <inheritdoc/>
    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } k || !IsVisibleInTree()) return;
        if (EnterTarget is not { Disabled: false } p || !p.IsVisibleInTree()) return;
        if (!k.Echo && k.Keycode is Key.Enter or Key.KpEnter)
        {
            GetViewport().SetInputAsHandled();
            p.EmitSignal(BaseButton.SignalName.Pressed);
        }
        else if (GetViewport().GuiGetFocusOwner() is null
                 && (e.IsAction("ui_up") || e.IsAction("ui_down") || e.IsAction("ui_focus_next") || e.IsAction("ui_focus_prev")))
        {
            GetViewport().SetInputAsHandled();
            p.GrabFocus();
        }
    }

    /// <inheritdoc/>
    public override void _Notification(int what)
    {
        if (what == NotificationResized) ApplyColumn();
    }

    /// <summary>Side margin of the content column for a screen <paramref name="width"/> px wide.</summary>
    public static float ColumnMargin(float width) => ColumnMargin(width, MaxContentWidth);

    /// <summary>Side margin for a column at most <paramref name="maxWidth"/> wide.</summary>
    public static float ColumnMargin(float width, float maxWidth) => Math.Max(UiTokens.ContentMinMargin, (width - maxWidth) / 2);

    private MarginContainer Column(Control child, int top, int bottom)
    {
        var m = Ui.Pad(child, UiTokens.ContentMinMargin, top, UiTokens.ContentMinMargin, bottom);
        _columns.Add(m);
        return m;
    }

    private void ApplyColumn()
    {
        var margin = (int)ColumnMargin(Size.X, ColumnMaxWidth);
        foreach (var c in _columns)
        {
            c.AddThemeConstantOverride("margin_left", margin);
            c.AddThemeConstantOverride("margin_right", margin);
        }
    }

    // ---- Shared screen pieces ---------------------------------------------------------------------------

    /// <summary>Surface panel (r6, line outline, 24 px padding) used for details panels and settings bodies.</summary>
    protected static PanelContainer DetailsPanel(Control content, int padding = UiTokens.S24)
    {
        var p = new PanelContainer();
        p.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface, UiTokens.Line, 1, UiTokens.RadiusCard, padding, padding));
        p.AddChild(content);
        return p;
    }

    // ---- Legacy helpers (MatchSetupScreen until WP-3 rebuilds it) ------------------------------------

    /// <summary>Legacy plain button.</summary>
    public static Button MenuButton(string text, Action? onPressed, string tooltip = "", int minHeight = 36)
    {
        var b = new KitButton(text, ButtonKind.Secondary, ButtonSize.Compact) { Disabled = onPressed is null };
        if (!string.IsNullOrEmpty(tooltip)) b.Tip = TooltipSpec.Label(tooltip);
        b.CustomMinimumSize = new Vector2(0, minHeight);
        if (onPressed is not null) b.Pressed += onPressed;
        return b;
    }

    /// <summary>Legacy label + control row.</summary>
    protected static HBoxContainer Row(string label, Control control, float labelWidth = 190)
    {
        var row = Ui.HBox(UiTokens.S8);
        var l = Ui.Text(label, TextStyle.Secondary, UiTokens.Text2);
        l.CustomMinimumSize = new Vector2(labelWidth, 0);
        row.AddChild(l);
        control.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(control);
        return row;
    }

    /// <summary>Legacy spin box.</summary>
    protected static SpinBox Spin(double min, double max, double value, double step = 1) =>
        new() { MinValue = min, MaxValue = max, Step = step, Value = value, Rounded = step >= 1, UpdateOnTextChanged = true };

    /// <summary>Legacy option button.</summary>
    protected static OptionButton Options(IEnumerable<string> items, int selected = 0)
    {
        var o = new OptionButton();
        foreach (var i in items) o.AddItem(i);
        if (o.ItemCount > 0) o.Selected = Math.Clamp(selected, 0, o.ItemCount - 1);
        return o;
    }

    /// <summary>Legacy wrapping note.</summary>
    protected static Label Note(string text, Color? color = null)
    {
        var l = Ui.Paragraph(text, TextStyle.Small, color ?? UiTokens.Text3);
        return l;
    }

    /// <summary>Legacy section title.</summary>
    protected static Label Section(string text) => Ui.Text(text, TextStyle.PanelTitle);

    /// <summary>Legacy framed group with an optional section header.</summary>
    protected static PanelContainer Card(string? title, out VBoxContainer content)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface, UiTokens.Line, 1, UiTokens.RadiusCard, 16, 12));
        content = Ui.VBox(UiTokens.S8);
        card.AddChild(content);
        if (title is not null) content.AddChild(Section(title));
        return card;
    }
}
