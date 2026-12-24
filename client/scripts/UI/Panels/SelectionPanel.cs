using Godot;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Selection panel frame (design S01 to S05): 420 wide, bottom left, surface with line border, r8 and shadow.
/// Header with icon tile, Spectral title (click to rename where allowed), subtitle, control group tag, Show on map and
/// Close. The body scrolls only when the screen is too low, the footer with the actions stays fixed. Subclasses fill
/// <see cref="Body"/> and <see cref="Footer"/> in <see cref="Refresh"/> (the HUD calls it 5 times per second while visible) and
/// only read sim state and submit commands through <see cref="UiActions"/>.</summary>
public abstract partial class SelectionPanel : PanelContainer
{
    /// <summary>Panel width at 100 %.</summary>
    public const int Width = 420;

    protected SimDriver Driver = null!;
    protected UiActions Actions = null!;
    protected Selection Selection = null!;

    /// <summary>Content column (16 px padding, 12 px gaps). Fill it through <see cref="Rows"/>.</summary>
    protected VBoxContainer Body = null!;
    /// <summary>Footer row (primary first, then secondary, danger icon last).</summary>
    protected HBoxContainer Footer = null!;
    /// <summary>Retained rows of <see cref="Body"/>.</summary>
    protected NodeList Rows = null!;
    /// <summary>Retained buttons of <see cref="Footer"/>.</summary>
    protected NodeList Buttons = null!;

    private PanelContainer _iconTile = null!;
    private TextureRect _icon = null!;
    private string _iconKey = "";
    private KitLabel _title = null!, _subtitle = null!;
    private LineEdit _rename = null!;
    private PanelContainer _groupTag = null!;
    private Label _groupLabel = null!;
    private KitButton _locate = null!;
    private ScrollContainer _scroll = null!;
    private MarginContainer _bodyPad = null!;
    private Control _footerBox = null!;
    private NoteLine _footerReason = null!;
    private Func<string, bool>? _renameSubmit;
    private string _renameCurrent = "";

    protected GameSimulation Sim => Driver.Sim;
    protected int Player => Driver.LocalPlayerId;

    /// <summary>Build tool for blocker actions (Build road, Plant trees, Build a producer). Set by the HUD.</summary>
    public BuildTool? Tool { get; set; }

    /// <summary>Client-side goods history (stock states). Set by the HUD.</summary>
    public EconomyHistory? History { get; set; }

    /// <summary>Title text (test hook).</summary>
    public string Title
    {
        get => _title.FullText;
        set => Sel.SetText(_title, value);
    }

    /// <summary>Raised by Close (X, Esc).</summary>
    public event Action? Closed;

    /// <summary>Asks the HUD to move the camera to a world position.</summary>
    public event Action<Vector3>? JumpRequested;

    /// <summary>World position of the selection for Show on map, or null to hide the button.</summary>
    protected Vector3? LocateTarget { get; set; }

    protected void JumpTo(Vector3 world) => JumpRequested?.Invoke(world);

    /// <summary>Builds the frame. Same signature as the old window panels; <paramref name="minSize"/> is ignored
    /// (the panel is always <see cref="Width"/> wide).</summary>
    public void Setup(SimDriver driver, UiActions actions, Selection selection, string title, Vector2 minSize)
    {
        Driver = driver;
        Actions = actions;
        Selection = selection;
        Theme = UiTheme.Get();
        CustomMinimumSize = new Vector2(Width, 0);
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        SizeFlagsVertical = SizeFlags.ShrinkEnd;
        MouseFilter = MouseFilterEnum.Stop;
        var frame = UiStyles.Box(UiTokens.Surface, UiTokens.Line, 1, UiTokens.RadiusPanel).WithShadow(12, 8);
        AddThemeStyleboxOverride("panel", frame);

        var col = Ui.VBox(0);
        AddChild(col);
        col.AddChild(BuildHeader(title));
        col.AddChild(Ui.Divider());

        _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        _scroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        col.AddChild(_scroll);
        Body = Ui.VBox(12);
        Body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _bodyPad = Ui.Pad(Body, 16, 16, 16, 16);
        _bodyPad.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _scroll.AddChild(_bodyPad);
        Rows = new NodeList(Body);

        var footerCol = Ui.VBox(0);
        footerCol.AddChild(Ui.Divider());
        Footer = Ui.HBox(10);
        var footerInner = Ui.VBox(8);
        footerInner.AddChild(Footer);
        _footerReason = new NoteLine { Visible = false };
        footerInner.AddChild(_footerReason);
        footerCol.AddChild(Ui.Pad(footerInner, 16, 14, 16, 16));
        col.AddChild(footerCol);
        _footerBox = footerCol;
        Buttons = new NodeList(Footer);
        Build();
    }

    private Control BuildHeader(string title)
    {
        var row = Ui.HBox(12);
        _iconTile = new PanelContainer { CustomMinimumSize = new Vector2(44, 44), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        _iconTile.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface2, null, 0, UiTokens.RadiusCard));
        _icon = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            TextureFilter = TextureFilterEnum.LinearWithMipmaps,
        };
        _iconTile.AddChild(_icon);
        row.AddChild(_iconTile);

        var texts = Ui.VBox(0);
        texts.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var titleRow = Ui.HBox(8);
        _title = Sel.Label(title, UiFonts.SpectralSemiBold, 21, UiTokens.Text, ellipsis: true);
        _title.CustomMinimumSize = new Vector2(0, 28);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _title.GuiInput += OnTitleInput;
        titleRow.AddChild(_title);
        _rename = Ui.Input("", "Name", NameRules.MaxLength);
        _rename.Visible = false;
        _rename.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _rename.CustomMinimumSize = new Vector2(0, 30);
        _rename.TextSubmitted += SubmitRename;
        _rename.FocusExited += CancelRename;
        _rename.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Keycode: Key.Escape }) return;
            CancelRename();
            _rename.AcceptEvent();
        };
        titleRow.AddChild(_rename);
        _groupTag = new PanelContainer { Visible = false, SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Pass };
        _groupTag.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Bg, UiTokens.LineStrong, 1, 3, 6, 1));
        _groupLabel = new Label();
        Ui.Style(_groupLabel, TextStyle.Keycap);
        _groupTag.AddChild(_groupLabel);
        titleRow.AddChild(_groupTag);
        texts.AddChild(titleRow);
        _subtitle = Ui.Text("", TextStyle.Small, UiTokens.Text2, ellipsis: true);
        texts.AddChild(_subtitle);
        row.AddChild(texts);

        _locate = Ui.IconBtn("goto", "Show on map", Locate, null, bare: true, iconSize: 20);
        _locate.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        row.AddChild(_locate);
        var close = Ui.IconBtn("close", "Close", Close, "Esc", bare: true, iconSize: 20);
        close.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        row.AddChild(close);
        return Ui.Pad(row, 16, 14, 12, 14);
    }

    /// <summary>Called once after the frame exists.</summary>
    protected virtual void Build() { }

    /// <summary>Updates the displayed values from sim state.</summary>
    public abstract void Refresh();

    /// <summary>Sets icon (UI glyph or goods icon), subtitle and the control group number (0 hides it).</summary>
    protected void SetHeader(string? uiIcon, string? goodsIcon, string subtitle, int group = 0)
    {
        var key = goodsIcon is not null ? "g:" + goodsIcon : "u:" + uiIcon;
        if (key != _iconKey)
        {
            _iconKey = key;
            if (goodsIcon is not null)
            {
                _icon.Texture = UiIcons.Goods(goodsIcon, 32);
                _icon.SelfModulate = Colors.White;
            }
            else
            {
                _icon.Texture = UiIcons.Icon(uiIcon ?? "storage", 24, Colors.White);
                _icon.SelfModulate = UiTokens.Text;
            }
        }
        Sel.SetText(_subtitle, subtitle);
        _subtitle.Visible = subtitle.Length > 0;
        _groupTag.Visible = group > 0;
        if (group > 0)
        {
            Sel.SetText(_groupLabel, group.ToString(System.Globalization.CultureInfo.InvariantCulture));
            _groupTag.TooltipText = $"Control group {group}";
        }
    }

    /// <summary>Lets the player rename the selection by clicking the title (<paramref name="current"/> null disables it).</summary>
    protected void SetRename(string? current, Func<string, bool>? submit)
    {
        _renameSubmit = current is null ? null : submit;
        _renameCurrent = current ?? "";
        var allowed = _renameSubmit is not null;
        if (!allowed && _rename.Visible) CancelRename();
        _title.MouseFilter = MouseFilterEnum.Stop;
        _title.MouseDefaultCursorShape = allowed ? CursorShape.Ibeam : CursorShape.Arrow;
        var tip = allowed ? new TooltipSpec(_renameCurrent, $"Click to rename, 1 to {NameRules.MaxLength} characters.", "Enter saves, Esc cancels.") : null;
        if (_title.Tip != tip) _title.Tip = tip;
    }

    private void OnTitleInput(InputEvent e)
    {
        if (_renameSubmit is null || e is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) return;
        _rename.Text = _renameCurrent;
        _title.Visible = false;
        _rename.Visible = true;
        _rename.GrabFocus();
        _rename.SelectAll();
        _title.AcceptEvent();
    }

    private void SubmitRename(string text)
    {
        var submit = _renameSubmit;
        var name = text.Trim();
        if (submit is not null && name.Length > 0 && name != _renameCurrent && !submit(name)) return;
        CancelRename();
    }

    private void CancelRename()
    {
        if (!_rename.Visible) return;
        _rename.Visible = false;
        _title.Visible = true;
        if (_rename.HasFocus()) _rename.ReleaseFocus();
    }

    private void Locate()
    {
        if (LocateTarget is { } p) JumpTo(p);
    }

    public void Open()
    {
        Visible = true;
        Refresh();
    }

    public void Close()
    {
        if (!Visible) return;
        Visible = false;
        Closed?.Invoke();
    }

    public override void _Process(double delta)
    {
        // The HUD calls Refresh 5 times per second while the panel is visible (Hud.UpdateSelectionPanels).
        if (!Visible || Driver?.Sim is null) return;
        _locate.Visible = LocateTarget is not null;
        _footerBox.Visible = Footer.GetChildCount() > 0;
        FitHeight();
    }

    /// <summary>Lower edge of the HUD parts above this panel (top bar, placement info card).</summary>
    internal Func<float>? TopEdge { get; set; }

    /// <summary>The body grows with its content and starts to scroll when the panel would reach the top bar or the
    /// placement info card.</summary>
    private void FitHeight()
    {
        var screen = GetViewportRect().Size.Y;
        var header = GetCombinedMinimumSize().Y - _scroll.CustomMinimumSize.Y;
        var available = screen - (TopEdge?.Invoke() ?? UiTokens.TopBarHeight) - 32 - header;
        var want = _bodyPad.GetCombinedMinimumSize().Y;
        var h = Mathf.Max(80, Mathf.Min(want, available));
        if (Math.Abs(_scroll.CustomMinimumSize.Y - h) > 0.5f) _scroll.CustomMinimumSize = new Vector2(0, h);
    }

    // ---------------------------------------------------------------- shared row helpers

    /// <summary>Plain text of everything the last refresh showed, one line per row (tests read it).</summary>
    protected readonly System.Text.StringBuilder Info = new(512);

    /// <summary>Plain text of the last refresh (test hook).</summary>
    internal string InfoText => Info.ToString().TrimEnd('\n');

    /// <summary>Starts a refresh pass over body and footer.</summary>
    protected void BeginRows()
    {
        Info.Clear();
        Rows.Begin();
        Buttons.Begin();
        _reason = null;
    }

    /// <summary>Ends a refresh pass: frees rows and buttons that were not taken this time.</summary>
    protected void EndRows()
    {
        Rows.End();
        Buttons.End();
        _footerReason.Visible = _reason is not null;
        if (_reason is not null) _footerReason.Set(_reason, UiTokens.DangerText, caption: true);
    }

    private string? _reason;

    /// <summary>One line under the footer buttons that says why the primary is disabled.</summary>
    protected void FooterReason(string? text) => _reason = string.IsNullOrEmpty(text) ? null : text;

    /// <summary>Appends a line to <see cref="Info"/>.</summary>
    protected void Log(string line) => Info.Append(line).Append('\n');

    /// <summary>One action of an orders grid (2 columns of compact buttons).</summary>
    protected sealed record OrderSpec(string Key, string Text, string? Icon, Action OnClick, string? Disabled = null,
        TooltipSpec? Tip = null, ButtonKind Kind = ButtonKind.Secondary, string? Hotkey = null);

    /// <summary>The visible button with this label (beginner guide, DD-118), or null.</summary>
    internal ActionButton? FindButton(string text) => Find(this, text);

    private static ActionButton? Find(Node node, string text)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is ActionButton b && b.FullText == text && b.IsVisibleInTree()) return b;
            if (Find(child, text) is { } found) return found;
        }
        return null;
    }

    /// <summary>Orders grid: two columns of 36 px buttons (ship and unit orders, building actions).</summary>
    protected void Orders(string key, IReadOnlyList<OrderSpec> orders)
    {
        if (orders.Count == 0) return;
        var grid = Rows.Take(key, () => new OrdersGrid());
        grid.List.Begin();
        foreach (var o in orders)
        {
            var b = grid.List.Take(o.Key + ":" + o.Kind, () =>
            {
                var btn = new ActionButton(o.Text, o.Kind, ButtonSize.Compact, o.Icon) { Alignment = HorizontalAlignment.Left };
                btn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                btn.CustomMinimumSize = new Vector2(0, 36);
                // Orders sit left aligned (S04, S05).
                btn.ContentAlignment = HorizontalAlignment.Left;
                btn.KeyHint = o.Hotkey;
                btn.Ellipsis = true;
                return btn;
            });
            b.SetIcon(o.Icon);
            b.Set(o.Text, o.OnClick, o.Disabled, o.Tip);
            Log(o.Text + (o.Disabled is null ? "" : " (" + o.Disabled + ")"));
        }
        grid.List.End();
    }

    /// <summary>Two-column grid of order buttons with its own retained list.</summary>
    protected sealed partial class OrdersGrid : GridContainer
    {
        public NodeList List { get; }

        public OrdersGrid()
        {
            Columns = 2;
            AddThemeConstantOverride("h_separation", 8);
            AddThemeConstantOverride("v_separation", 8);
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            List = new NodeList(this);
        }
    }

    /// <summary>Section head row.</summary>
    protected SectionHead Head(string key, string title, string caption = "", Color? captionColor = null)
    {
        Log(caption.Length > 0 ? $"{title}: {caption}" : title);
        return Rows.Take(key, () => new SectionHead()).Set(title, caption, captionColor);
    }

    /// <summary>Fact row.</summary>
    protected FactRow Fact(string key, string label, string value, Color? color = null, TooltipSpec? tip = null)
    {
        Log($"{label}: {value}");
        return Rows.Take(key, () => new FactRow()).Set(label, value, color, tip);
    }

    /// <summary>Wrapping note line.</summary>
    protected NoteLine Note(string key, string text, Color? color = null, bool caption = false, TooltipSpec? tip = null)
    {
        Log(text);
        return Rows.Take(key, () => new NoteLine()).Set(text, color, caption, tip);
    }

    /// <summary>Divider inside the body.</summary>
    protected void Line(string key) => Rows.Take(key, Ui.Divider);

    /// <summary>Checklist row.</summary>
    protected CheckLine Check(string key, string text, string value, ConditionState state, TooltipSpec? tip = null)
    {
        Log($"{(state == ConditionState.Met ? "+" : state == ConditionState.Missing ? "x" : "lock")} {text} {value}");
        return Rows.Take(key, () => new CheckLine()).Set(text, value, state, tip);
    }

    /// <summary>Footer button of <paramref name="kind"/>; primary and secondary are 40 high, the danger icon is square.</summary>
    protected ActionButton FooterButton(string key, ButtonKind kind, string text, Action? onClick, string? icon = null,
        string? disabledReason = null, TooltipSpec? tip = null, bool expand = false)
    {
        var b = Buttons.Take(key, () =>
        {
            var btn = new ActionButton(text, kind, ButtonSize.Regular, icon);
            btn.CustomMinimumSize = new Vector2(0, 40);
            return btn;
        });
        b.SizeFlagsHorizontal = expand ? SizeFlags.ExpandFill : SizeFlags.Fill;
        b.SetIcon(icon);
        return b.Set(text, onClick, disabledReason, tip);
    }

    /// <summary>Square danger icon button at the end of the footer (Demolish, Dismiss).</summary>
    protected ActionButton FooterDanger(string key, string icon, string label, Action onClick, string? disabledReason = null, string? body = null)
    {
        var b = Buttons.Take(key, () =>
        {
            var btn = new ActionButton("", ButtonKind.Danger, ButtonSize.Regular) { IconAlignment = HorizontalAlignment.Center, ExpandIcon = false };
            btn.SetUiIcon(icon, 18);
            btn.CustomMinimumSize = new Vector2(46, 40);
            return btn;
        });
        b.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        var tip = new TooltipSpec(label, body);
        return b.Set("", onClick, disabledReason, tip);
    }

    /// <summary>Opens a confirmation for a destructive action (README rule 2).</summary>
    protected static void Confirm(string title, string body, string confirm, Action onConfirm)
    {
        var dialog = new ModalDialog(title, 520);
        dialog.Body.AddChild(Ui.Paragraph(body, TextStyle.Body, UiTokens.Text2));
        dialog.SetCancel("Keep");
        dialog.SetPrimary(confirm, () => { dialog.Close(); onConfirm(); });
        dialog.Open();
    }

    /// <summary>Number formatting like the old panels ("0.#" under 100).</summary>
    protected static string Fmt(double v) => Sel.N(v);
}
