using Godot;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>Overlay layers above every scene: popups (dropdown lists, row menus, stock dropdown) and modals.
/// Popups open below their anchor, flip above when there is no room, keep 16 px to every screen edge, close on a
/// click outside or Esc (rule 8, rule 6), never on the mouse wheel. Everything lives in UI coordinates, so the UI scale applies.</summary>
public static class PopupLayer
{
    private static CanvasLayer? _popups, _modals;

    /// <summary>Layer for dialogs (<see cref="ModalDialog"/>), above the HUD and windows.</summary>
    public static CanvasLayer Modals => _modals = Layer(_modals, "UiModals", 90);

    /// <summary>Layer for popups, above modals so a dropdown inside a dialog works.</summary>
    public static CanvasLayer Popups => _popups = Layer(_popups, "UiPopups", 100);

    private static CanvasLayer Layer(CanvasLayer? existing, string name, int layer)
    {
        if (existing is not null && GodotObject.IsInstanceValid(existing) && existing.IsInsideTree()) return existing;
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        var l = new CanvasLayer { Name = name, Layer = layer };
        root.CallDeferred(Node.MethodName.AddChild, l);
        return l;
    }

    /// <summary>Opens <paramref name="content"/> next to <paramref name="anchor"/> (below, flipped above when needed,
    /// left aligned, at least as wide as the anchor when <paramref name="matchWidth"/>). Returns a handle to close it.</summary>
    public static PopupHandle Open(Control anchor, Control content, bool matchWidth = true, Action? onClosed = null)
    {
        var host = new PopupHost(anchor, content, matchWidth, onClosed);
        var layer = Popups;
        if (layer.IsInsideTree()) layer.AddChild(host);
        else layer.CallDeferred(Node.MethodName.AddChild, host);
        return new PopupHandle(host);
    }

    /// <summary>Viewport rect in UI coordinates.</summary>
    public static Rect2 Screen(Node any) => any.GetViewport().GetVisibleRect();

    /// <summary>Positions a rect of <paramref name="size"/> next to <paramref name="anchor"/> on a
    /// <paramref name="screen"/>: below, else above, clamped to 16 px edges.</summary>
    public static Vector2 Place(Rect2 anchor, Vector2 size, Rect2 screen, float gap = 4)
    {
        var e = UiTokens.PopupEdge;
        var x = Math.Clamp(anchor.Position.X, screen.Position.X + e, Math.Max(screen.Position.X + e, screen.End.X - e - size.X));
        var below = anchor.End.Y + gap;
        var above = anchor.Position.Y - gap - size.Y;
        var y = below + size.Y <= screen.End.Y - e || above < screen.Position.Y + e ? below : above;
        y = Math.Clamp(y, screen.Position.Y + e, Math.Max(screen.Position.Y + e, screen.End.Y - e - size.Y));
        return new Vector2(x, y);
    }
}

/// <summary>Full-screen click catcher that hosts one popup.</summary>
internal sealed partial class PopupHost : Control
{
    private readonly Control _anchor;
    private readonly Control _content;
    private readonly bool _matchWidth;
    private readonly Action? _onClosed;
    private bool _closed;

    public PopupHost(Control anchor, Control content, bool matchWidth, Action? onClosed)
    {
        _anchor = anchor;
        _content = content;
        _matchWidth = matchWidth;
        _onClosed = onClosed;
        Theme = UiTheme.Get();
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(content);
        content.MinimumSizeChanged += Reposition;
    }

    public override void _Ready()
    {
        Reposition();
        Callable.From(Reposition).CallDeferred();
    }

    // A popup never outlives its anchor: closes when the screen or panel that opened it goes away or hides.
    public override void _Process(double delta)
    {
        if (!GodotObject.IsInstanceValid(_anchor) || !_anchor.IsVisibleInTree()) Close();
    }

    private void Reposition()
    {
        if (!GodotObject.IsInstanceValid(_anchor) || !_anchor.IsInsideTree()) { Close(); return; }
        var a = _anchor.GetGlobalRect();
        var min = _content.GetCombinedMinimumSize();
        var size = new Vector2(_matchWidth ? Math.Max(min.X, a.Size.X) : min.X, min.Y);
        _content.Size = size;
        _content.Position = PopupLayer.Place(a, size, GetViewportRect());
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } button) return;
        AcceptEvent();
        // The wheel is a mouse button too, and a list at its end passes it on to here: that is no click outside.
        if (button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight) return;
        Close();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e.IsActionPressed("ui_cancel"))
        {
            GetViewport().SetInputAsHandled();
            Close();
        }
    }

    public void Close()
    {
        if (_closed) return;
        _closed = true;
        QueueFree();
        _onClosed?.Invoke();
    }
}

/// <summary>Handle of an open popup.</summary>
public sealed class PopupHandle
{
    private readonly PopupHost _host;
    internal PopupHandle(PopupHost host) => _host = host;

    /// <summary>True while the popup is open.</summary>
    public bool IsOpen => GodotObject.IsInstanceValid(_host) && !_host.IsQueuedForDeletion();

    /// <summary>Closes the popup.</summary>
    public void Close()
    {
        if (IsOpen) _host.Close();
    }
}

/// <summary>One entry of a <see cref="Dropdown"/>.</summary>
/// <param name="Text">Item label.</param>
/// <param name="Note">Right-aligned note in text3 ("Later", "Mara").</param>
/// <param name="Disabled">Visible but not selectable (rule 2), say why in <paramref name="Note"/>.</param>
/// <param name="Swatch">Optional colour square (player colours).</param>
public sealed record DropdownItem(string Text, string? Note = null, bool Disabled = false, Color? Swatch = null);

/// <summary>Select / dropdown: 40 px input well with chevron. The list shows at most 8 items then scrolls, opens
/// below or flips above, keeps 16 px to the screen edges, supports arrow keys, Enter and Esc. Disabled items stay
/// visible with their reason.</summary>
public sealed partial class Dropdown : Button
{
    private readonly List<DropdownItem> _items = new();
    private readonly TextureRect _chevron;
    private ColorRect? _swatch;
    private PopupHandle? _popup;
    private int _selected = -1;

    /// <summary>Raised when the player picks an item (index).</summary>
    public event Action<int>? ItemSelected;

    /// <summary>Creates a dropdown.</summary>
    public Dropdown(IEnumerable<DropdownItem>? items = null, int selected = 0)
    {
        ThemeTypeVariation = UiTheme.SelectButton;
        Alignment = HorizontalAlignment.Left;
        ClipText = true;
        CustomMinimumSize = new Vector2(120, UiTokens.InputHeight);
        FocusMode = FocusModeEnum.All;
        _chevron = Ui.Icon("chevronDown", 18, UiTokens.Text2);
        AddChild(_chevron, false, InternalMode.Front);
        _chevron.SetAnchorsPreset(LayoutPreset.CenterRight);
        _chevron.OffsetLeft = -30; _chevron.OffsetRight = -12; _chevron.OffsetTop = -9; _chevron.OffsetBottom = 9;
        foreach (var s in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
        {
            if (UiTheme.Get().GetStylebox(s, UiTheme.SelectButton).Duplicate() is StyleBox b) { b.ContentMarginRight = 36; _boxes.Add(b); AddThemeStyleboxOverride(s, b); }
        }
        AddThemeStyleboxOverride("focus", UiStyles.Outline(UiTokens.Focus, 1, UiTokens.RadiusInput));
        if (items is not null) foreach (var i in items) _items.Add(i);
        Selected = selected;
        Pressed += Open;
    }

    /// <summary>Convenience: items from plain strings.</summary>
    public Dropdown(IEnumerable<string> items, int selected = 0) : this(items.Select(t => new DropdownItem(t)), selected) { }

    /// <summary>Items (replace with <see cref="SetItems"/>).</summary>
    public IReadOnlyList<DropdownItem> Items => _items;

    /// <summary>Replaces the items and keeps the selection index when possible.</summary>
    public void SetItems(IEnumerable<DropdownItem> items, int selected = -2)
    {
        _items.Clear();
        _items.AddRange(items);
        Selected = selected == -2 ? Math.Min(_selected, _items.Count - 1) : selected;
    }

    /// <summary>Selected index (setting it does not raise <see cref="ItemSelected"/>).</summary>
    public int Selected
    {
        get => _selected;
        set
        {
            _selected = _items.Count == 0 ? -1 : Math.Clamp(value, 0, _items.Count - 1);
            var item = _selected >= 0 ? _items[_selected] : null;
            _label = item?.Text ?? "";
            FitLabel();
            if (item?.Swatch is { } c)
            {
                if (_swatch is null)
                {
                    _swatch = new ColorRect { MouseFilter = MouseFilterEnum.Ignore };
                    AddChild(_swatch, false, InternalMode.Front);
                    _swatch.SetAnchorsPreset(LayoutPreset.CenterLeft);
                    _swatch.OffsetLeft = 12; _swatch.OffsetRight = 24; _swatch.OffsetTop = -6; _swatch.OffsetBottom = 6;
                }
                _swatch.Color = c;
                _swatch.Visible = true;
            }
            else if (_swatch is not null) _swatch.Visible = false;
            FitLabel();
        }
    }

    private string _label = "";
    private readonly List<StyleBox> _boxes = new();

    /// <inheritdoc/>
    public override void _Notification(int what)
    {
        if (what == NotificationResized) FitLabel();
    }

    /// <inheritdoc/>
    public override string _GetTooltip(Vector2 atPosition) => Text != _label ? _label : TooltipText;

    private void FitLabel()
    {
        var swatch = _swatch is { Visible: true };
        foreach (var b in _boxes) b.ContentMarginLeft = swatch ? 32 : 12;
        var avail = Size.X > 0 ? Size.X - (swatch ? 32 : 12) - 36 : float.MaxValue;
        var font = GetThemeFont("font");
        var size = GetThemeFontSize("font_size");
        Text = avail < float.MaxValue ? TextFit.Fit(_label, font, size, avail) : _label;
    }

    /// <summary>Row of item <paramref name="index"/> while the list is open, else null. The first call scrolls to it. When
    /// the player scrolled it out of view, the whole list.</summary>
    internal Control? OpenRow(int index) => _popup?.IsOpen == true && _list is not null && IsInstanceValid(_list) ? _list.Row(index) : null;

    private DropdownList? _list;

    private void Open()
    {
        if (_popup?.IsOpen == true) { _popup.Close(); return; }
        var list = _list = new DropdownList(this);
        _popup = PopupLayer.Open(this, list, true, () => GrabFocus());
    }

    internal void Pick(int index)
    {
        _popup?.Close();
        if (index < 0 || index >= _items.Count || _items[index].Disabled) return;
        var changed = index != _selected;
        Selected = index;
        if (changed) ItemSelected?.Invoke(index);
    }

    private sealed partial class DropdownList : PanelContainer
    {
        private readonly Dropdown _owner;
        private readonly List<Button> _rows = new();
        private readonly ScrollRegion _scroll;
        private ulong _shownAt;
        private bool _revealed;

        /// <summary>See <see cref="OpenRow"/>. The list first scrolls to its selected row, so it reveals two frames later.</summary>
        public Control? Row(int index)
        {
            if (index < 0 || index >= _rows.Count || !IsVisibleInTree()) return null;
            var row = _rows[index];
            if (!_revealed)
            {
                if (Engine.GetProcessFrames() < _shownAt + 2) return this;
                _revealed = true;
                _scroll.EnsureControlVisible(row);
            }
            return _scroll.GetGlobalRect().Grow(4).Encloses(row.GetGlobalRect()) ? row : this;
        }

        public DropdownList(Dropdown owner)
        {
            _owner = owner;
            AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Popup, UiTokens.LineStrong, 1, UiTokens.RadiusInput, 4, 4).WithShadow(16, 12));
            var scroll = _scroll = new ScrollRegion(2);
            var visible = Math.Min(owner._items.Count, UiTokens.DropdownMaxItems);
            scroll.CustomMinimumSize = new Vector2(0, visible * UiTokens.DropdownItemHeight + Math.Max(0, visible - 1) * 2);
            AddChild(scroll);
            for (var i = 0; i < owner._items.Count; i++)
            {
                var item = owner._items[i];
                var index = i;
                var b = new Button { FocusMode = FocusModeEnum.All, CustomMinimumSize = new Vector2(0, UiTokens.DropdownItemHeight), SizeFlagsHorizontal = SizeFlags.ExpandFill };
                var sel = index == owner._selected;
                b.AddThemeStyleboxOverride("normal", sel ? UiStyles.Box(UiTokens.Raised, null, 0, 3) : UiStyles.Empty());
                b.AddThemeStyleboxOverride("hover", UiStyles.Box(UiTokens.Raised, null, 0, 3));
                b.AddThemeStyleboxOverride("pressed", UiStyles.Box(UiTokens.Raised, null, 0, 3));
                b.AddThemeStyleboxOverride("disabled", UiStyles.Empty());
                b.AddThemeStyleboxOverride("focus", UiStyles.Outline(UiTokens.Focus, 1, 3));
                b.Disabled = item.Disabled;
                var row = Ui.HBox(10);
                row.MouseFilter = MouseFilterEnum.Ignore;
                row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
                row.OffsetLeft = 12; row.OffsetRight = -10;
                b.AddChild(row);
                if (item.Swatch is { } c) row.AddChild(new ColorRect { Color = c, CustomMinimumSize = new Vector2(12, 12), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore });
                var text = Ui.Text(item.Text, TextStyle.Body, item.Disabled ? UiTokens.Text3 : sel ? UiTokens.Text : UiTokens.Text2, ellipsis: true);
                text.MouseFilter = MouseFilterEnum.Ignore;
                row.AddChild(text);
                if (item.Note is not null)
                {
                    var note = Ui.Text(item.Note, TextStyle.Caption);
                    note.HorizontalAlignment = HorizontalAlignment.Right;
                    row.AddChild(note);
                }
                b.CustomMinimumSize = new Vector2(row.GetCombinedMinimumSize().X + 22, UiTokens.DropdownItemHeight);
                b.MouseEntered += () => Ui.Tint(text, item.Disabled ? UiTokens.Text3 : UiTokens.Text);
                b.MouseExited += () => Ui.Tint(text, item.Disabled ? UiTokens.Text3 : index == owner._selected ? UiTokens.Text : UiTokens.Text2);
                b.Pressed += () => owner.Pick(index);
                scroll.Content.AddChild(b);
                _rows.Add(b);
            }
        }

        public override void _Ready()
        {
            _shownAt = Engine.GetProcessFrames();
            var i = Math.Max(0, _owner._selected);
            if (i < _rows.Count) Callable.From(() => { if (IsInstanceValid(_rows[i])) _rows[i].GrabFocus(); }).CallDeferred();
        }
    }
}
