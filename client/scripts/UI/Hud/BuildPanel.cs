using Godot;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Content;

namespace IslandEconomyRTS.Client.UI;

/// <summary>H02 / H02b build panel (DD-086): one 1000 x 212 panel bottom centre, 8 px above the build dock.
/// Tab row with all 7 categories (locked ones in text3, unlock in the tooltip), search (icon only, letter keys
/// stay with the camera and hotkeys; matches name, good or tier word and replaces the tab row), Keep open (P) and
/// Close. Cards grouped by the tier that unlocks them, the card row scrolls sideways (wheel, chevrons, drag) and
/// fades at the edges. Hover raises a card, the card being placed has a brass outline, Enter picks the hovered
/// card, the building tooltip opens above the panel after 400 ms. Never overlaps the selection panel (left 420)
/// or the map cluster (right 260): on narrow screens the panel gets narrower and the cards scroll.</summary>
public sealed partial class BuildPanel : Control
{
    public const int DesignWidth = 1000;
    public const int PanelHeight = 212;
    /// <summary>Space kept free on the left for the selection panel (16 + 420 + 16).</summary>
    public const int SelectionZone = 16 + 420 + 16;
    /// <summary>Space kept free on the right for the map cluster (16 + 260 + 16).</summary>
    public const int MapZone = 16 + 260 + 16;
    /// <summary>Gap between panel and build dock (dock 64 high, 16 from the bottom).</summary>
    public const int DockClearance = 64 + 16 + 8;
    private const int CardGap = 6;
    private const int RightButtons = 3 * 32 + 2 * 6;

    /// <summary>Panel width on a canvas of <paramref name="canvasWidth"/> UI px: 1000, narrower when the selection
    /// panel and map cluster would otherwise be covered.</summary>
    public static float WidthFor(float canvasWidth) => Math.Min(DesignWidth, Math.Max(560, canvasWidth - SelectionZone - MapZone));

    /// <summary>Kept for the session: the player's last Keep open choice.</summary>
    private static bool _pinnedSession;

    private readonly Hud _hud;
    private readonly HBoxContainer _tabs;
    private readonly HBoxContainer _searchRow;
    private readonly LineEdit _search;
    private readonly Label _searchCount;
    private readonly BuildPanelTipButton _searchButton, _pinButton, _closeButton;
    private readonly ScrollContainer _scroll;
    private readonly HBoxContainer _groups;
    private readonly Label _empty;
    private readonly TextureRect _fadeLeft, _fadeRight;
    private readonly BuildPanelTipButton _chevronLeft, _chevronRight;
    private readonly BuildPanelTooltip _tooltip;
    private readonly Dictionary<BuildingCategory, BuildPanelTipButton> _tabButtons = new();
    private readonly Dictionary<BuildingCategory, List<BuildEntry>> _entries = new();
    private readonly List<BuildPanelCard> _cards = new();
    private readonly ButtonGroup _tabGroup = new();

    private BuildingCategory _category = BuildingCategory.Production;
    private bool _searching;
    private BuildPanelCard? _hovered;
    private double _hoverTime;
    private bool _pressing, _dragged, _suppressClick;
    private float _pressX;
    private int _pressScroll;
    private Vector2 _laidOutFor;
    private double _tabRefresh;
    private Tween? _scrollTween;

    /// <summary>A card was clicked or picked with Enter (not for locked cards).</summary>
    public event Action<BuildEntry>? EntryActivated;
    /// <summary>Close (X) was pressed.</summary>
    public event Action? CloseRequested;

    public BuildPanel(Hud hud)
    {
        _hud = hud;
        Name = "BuildPanel";
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        Size = new Vector2(DesignWidth, PanelHeight);
        foreach (var cat in BuildCatalog.CategoryOrder)
        {
            var list = BuildCatalog.Entries(hud.GameSim, cat);
            if (list.Count > 0) _entries[cat] = list;
        }

        var bg = new Panel { MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        bg.AddThemeStyleboxOverride("panel", UiStyles.Box(new Color(UiTokens.Surface, 0.98f), UiTokens.Line, 1, UiTokens.RadiusPanel).WithShadow(12, 8));
        AddChild(bg);

        // Tab row (8 px inset), replaced by the search row while searching.
        _tabs = new HBoxContainer { Position = new Vector2(8, 8), MouseFilter = MouseFilterEnum.Ignore };
        _tabs.AddThemeConstantOverride("separation", 2);
        AddChild(_tabs);
        foreach (var cat in BuildCatalog.CategoryOrder)
        {
            if (!_entries.ContainsKey(cat)) continue;
            var c = cat;
            var tab = new BuildPanelTipButton
            {
                Text = BuildCatalog.CategoryName(cat),
                ToggleMode = true,
                ButtonGroup = _tabGroup,
                FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new Vector2(0, 32),
                Icon = UiIcons.Icon(BuildCatalog.CategoryIcon(cat), 18, Colors.White),
                Name = "Tab_" + cat,
                Spec = TooltipSpec.Label(BuildCatalog.CategoryName(cat)),
            };
            StyleTab(tab, false);
            tab.Pressed += () => ShowCategory(c);
            _tabs.AddChild(tab);
            _tabButtons[cat] = tab;
        }

        _searchRow = new HBoxContainer { Position = new Vector2(8, 8), Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        _searchRow.AddThemeConstantOverride("separation", 8);
        _searchRow.AddChild(Ui.Gap(4));
        _searchRow.AddChild(Ui.Icon("search", 18, UiTokens.Text3));
        _search = new LineEdit
        {
            PlaceholderText = "Search by building, good or tier",
            CustomMinimumSize = new Vector2(0, 32),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClearButtonEnabled = false,
            Name = "BuildSearch",
        };
        foreach (var s in new[] { "normal", "focus", "read_only" })
            _search.AddThemeStyleboxOverride(s, UiStyles.Empty(4, 0));
        _search.AddThemeFontOverride("font", UiFonts.Regular);
        _search.AddThemeFontSizeOverride("font_size", 15);
        _search.AddThemeColorOverride("font_color", UiTokens.Text);
        _search.AddThemeColorOverride("font_placeholder_color", UiTokens.Text3);
        _search.TextChanged += _ => RebuildCards();
        _search.TextSubmitted += _ => ActivateFirstResult();
        _search.GuiInput += OnSearchInput;
        _searchRow.AddChild(_search);
        _searchCount = new Label { VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        _searchCount.AddThemeFontOverride("font", UiFonts.Regular);
        _searchCount.AddThemeFontSizeOverride("font_size", 13);
        _searchCount.AddThemeColorOverride("font_color", UiTokens.Text3);
        _searchRow.AddChild(_searchCount);
        AddChild(_searchRow);

        // Search, Keep open (P), Close, 12 px from the right edge.
        var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        buttons.AddThemeConstantOverride("separation", 6);
        buttons.SetAnchorsPreset(LayoutPreset.TopRight);
        buttons.OffsetLeft = -(12 + RightButtons);
        buttons.OffsetRight = -12;
        buttons.OffsetTop = 8;
        buttons.OffsetBottom = 40;
        AddChild(buttons);
        _searchButton = IconButton("search", new TooltipSpec("Search", "Find a building by name, good or tier word.", null, null, TooltipKind.Mechanic));
        _searchButton.Pressed += () => { if (_searching) CloseSearch(); else OpenSearch(); };
        _searchButton.Name = "SearchButton";
        buttons.AddChild(_searchButton);
        _pinButton = IconButton("pin", new TooltipSpec("Keep open", "The panel stays open after you place a building and after Esc.", null, "P", TooltipKind.Mechanic));
        _pinButton.Pressed += () => Pinned = !Pinned;
        _pinButton.Name = "PinButton";
        buttons.AddChild(_pinButton);
        _closeButton = IconButton("close", TooltipSpec.Label("Close", "Esc"));
        _closeButton.Pressed += () => CloseRequested?.Invoke();
        _closeButton.Name = "CloseButton";
        buttons.AddChild(_closeButton);

        var divider = new ColorRect { Color = UiTokens.Line, MouseFilter = MouseFilterEnum.Ignore };
        divider.SetAnchorsPreset(LayoutPreset.TopWide);
        divider.OffsetTop = 48;
        divider.OffsetBottom = 49;
        AddChild(divider);

        // Card row: scrolls sideways only, without a bar (wheel, chevrons and drag).
        _scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            MouseFilter = MouseFilterEnum.Pass,
            Name = "CardRow",
        };
        _scroll.SetAnchorsPreset(LayoutPreset.FullRect);
        _scroll.OffsetLeft = 1;
        _scroll.OffsetRight = -1;
        _scroll.OffsetTop = 52;
        _scroll.OffsetBottom = -6;
        _scroll.GuiInput += OnRowInput;
        AddChild(_scroll);
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Pass };
        margin.AddThemeConstantOverride("margin_left", 11);
        margin.AddThemeConstantOverride("margin_right", 52);
        margin.AddThemeConstantOverride("margin_top", 4);
        _scroll.AddChild(margin);
        _groups = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass };
        _groups.AddThemeConstantOverride("separation", 0);
        margin.AddChild(_groups);

        _empty = new Label { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visible = false, MouseFilter = MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _empty.SetAnchorsPreset(LayoutPreset.FullRect);
        _empty.OffsetTop = 52;
        _empty.OffsetLeft = 24;
        _empty.OffsetRight = -24;
        _empty.AddThemeFontOverride("font", UiFonts.Regular);
        _empty.AddThemeFontSizeOverride("font_size", 14);
        _empty.AddThemeColorOverride("font_color", UiTokens.Text2);
        AddChild(_empty);

        _fadeRight = Fade(false);
        _fadeRight.SetAnchorsPreset(LayoutPreset.RightWide);
        _fadeRight.OffsetLeft = -49;
        _fadeRight.OffsetRight = -1;
        AddChild(_fadeRight);
        _fadeLeft = Fade(true);
        _fadeLeft.SetAnchorsPreset(LayoutPreset.LeftWide);
        _fadeLeft.OffsetLeft = 1;
        _fadeLeft.OffsetRight = 49;
        AddChild(_fadeLeft);
        foreach (var f in new[] { _fadeLeft, _fadeRight })
        {
            f.OffsetTop = 52;
            f.OffsetBottom = -6;
        }
        _chevronRight = IconButton("chevronRight", TooltipSpec.Label("More buildings"));
        _chevronRight.CustomMinimumSize = new Vector2(28, 40);
        _chevronRight.SetAnchorsPreset(LayoutPreset.TopRight);
        _chevronRight.OffsetLeft = -40;
        _chevronRight.OffsetRight = -12;
        _chevronRight.OffsetTop = 112;
        _chevronRight.OffsetBottom = 152;
        _chevronRight.Pressed += () => ScrollBy(3 * (BuildPanelCard.CardWidth + CardGap));
        AddChild(_chevronRight);
        _chevronLeft = IconButton("chevronLeft", TooltipSpec.Label("Back"));
        _chevronLeft.CustomMinimumSize = new Vector2(28, 40);
        _chevronLeft.Position = new Vector2(12, 112);
        _chevronLeft.Size = new Vector2(28, 40);
        _chevronLeft.Pressed += () => ScrollBy(-3 * (BuildPanelCard.CardWidth + CardGap));
        AddChild(_chevronLeft);

        _tooltip = new BuildPanelTooltip();
        AddChild(_tooltip);
        Pinned = _pinnedSession;
        VisibilityChanged += () =>
        {
            if (Visible) Refresh();
            else
            {
                _tooltip.Close();
                _hovered = null;
            }
        };
        ShowCategory(_category);
    }

    // ---------------------------------------------------------------- public state

    /// <summary>Categories that have cards (tab order).</summary>
    public IReadOnlyList<BuildingCategory> Categories => _tabButtons.Keys.ToList();

    public BuildingCategory Category => _category;

    /// <summary>Keep open (P): stays open after placing and after Esc.</summary>
    public bool Pinned
    {
        get => _pinnedSession;
        set
        {
            _pinnedSession = value;
            _pinButton.SetPressedNoSignal(value);
            _pinButton.Icon = UiIcons.Icon(value ? "pinned" : "pin", 18, Colors.White);
            var on = UiStyles.Box(UiTokens.BrassDisabled, UiTokens.Brass, 1, UiTokens.RadiusInput);
            var off = UiStyles.Box(UiTokens.Raised, UiTokens.LineStrong, 1, UiTokens.RadiusInput);
            var hover = UiStyles.Box(UiTokens.RaisedHover, UiTokens.LineStrong, 1, UiTokens.RadiusInput);
            _pinButton.AddThemeStyleboxOverride("normal", value ? on : off);
            _pinButton.AddThemeStyleboxOverride("hover", value ? on : hover);
            _pinButton.AddThemeStyleboxOverride("pressed", value ? on : off);
            _pinButton.AddThemeStyleboxOverride("hover_pressed", value ? on : hover);
            foreach (var c in new[] { "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_hover_pressed_color" })
                _pinButton.AddThemeColorOverride(c, value ? UiTokens.Brass : UiTokens.Text);
        }
    }

    public bool Searching => _searching;
    public bool TooltipOpen => _tooltip.Visible;
    public void CloseTooltip() => _tooltip.Close();

    /// <summary>Labels of the shown cards in order (tests).</summary>
    public IReadOnlyList<string> CardNames => _cards.Select(c => c.Entry.Name).ToList();

    /// <summary>The shown cards (tests and screenshots).</summary>
    public IReadOnlyList<BuildPanelCard> Cards => _cards;

    /// <summary>Width the tab row and the three buttons need (the panel must never be narrower).</summary>
    public float MinimumWidth => 8 + _tabs.GetCombinedMinimumSize().X + 16 + RightButtons + 12;

    /// <summary>Height the content needs (tabs, divider, overline and cards), must fit <see cref="PanelHeight"/>.</summary>
    public float ContentHeight => 52 + 4 + _groups.GetCombinedMinimumSize().Y + 6;

    // ---------------------------------------------------------------- layout

    public override void _Process(double delta)
    {
        if (!Visible) return;
        var vp = GetViewportRect().Size;
        if (vp != _laidOutFor) LayOut(vp);
        UpdateScrollHints();
        if (_pendingTooltip is { } pending && _cards.FirstOrDefault(c => c.Entry.Def?.Id == pending) is { } preview)
        {
            _pendingFrames--;
            if (_pendingFrames == 1) _scroll.EnsureControlVisible(preview);
            if (_pendingFrames <= 0)
            {
                _pendingTooltip = null;
                OpenTooltip(preview);
            }
        }
        if (_hovered is not null && !_dragged && !_tooltip.Visible)
        {
            _hoverTime += delta;
            if (_hoverTime >= 0.4) OpenTooltip(_hovered);
        }
        _tabRefresh -= delta;
        if (_tabRefresh <= 0)
        {
            _tabRefresh = 1;
            RefreshTabs();
        }
    }

    /// <summary>Places the panel bottom centre above the dock, between selection panel and map cluster.</summary>
    public void LayOut(Vector2 canvas)
    {
        _laidOutFor = canvas;
        var width = WidthFor(canvas.X);
        var left = (float)SelectionZone;
        var right = canvas.X - MapZone;
        var x = Mathf.Clamp(canvas.X / 2 - width / 2, left, Math.Max(left, right - width));
        if (canvas.X < width) x = 0;
        Position = new Vector2(Mathf.Round(x), canvas.Y - DockClearance - PanelHeight);
        Size = new Vector2(width, PanelHeight);
        _searchRow.Size = new Vector2(width - 8 - 16 - RightButtons - 12, 32);
    }

    private void UpdateScrollHints()
    {
        var bar = _scroll.GetHScrollBar();
        var max = bar.MaxValue - bar.Page;
        var canRight = _scroll.ScrollHorizontal < max - 1;
        var canLeft = _scroll.ScrollHorizontal > 1;
        _fadeRight.Visible = _chevronRight.Visible = canRight && _cards.Count > 0;
        _fadeLeft.Visible = _chevronLeft.Visible = canLeft && _cards.Count > 0;
    }

    private void ScrollBy(int px)
    {
        _scrollTween?.Kill();
        var bar = _scroll.GetHScrollBar();
        var target = (int)Math.Clamp(_scroll.ScrollHorizontal + px, 0, Math.Max(0, bar.MaxValue - bar.Page));
        _scrollTween = CreateTween();
        _scrollTween.TweenProperty(_scroll, "scroll_horizontal", target, 0.18).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    // ---------------------------------------------------------------- content

    /// <summary>Shows a category tab (closes the search).</summary>
    public void ShowCategory(BuildingCategory category)
    {
        if (!_entries.ContainsKey(category)) category = _entries.Keys.FirstOrDefault();
        _category = category;
        if (_searching) SetSearching(false);
        foreach (var (cat, tab) in _tabButtons)
        {
            tab.SetPressedNoSignal(cat == category);
            tab.AddThemeFontOverride("font", cat == category ? UiFonts.Bold : UiFonts.SemiBold);
        }
        _scroll.ScrollHorizontal = 0;
        RebuildCards();
    }

    private void RebuildCards()
    {
        _tooltip.Close();
        _hovered = null;
        foreach (var child in _groups.GetChildren())
        {
            _groups.RemoveChild(child);
            child.QueueFree();
        }
        _cards.Clear();
        var list = _searching ? SearchResults(_search.Text) : _entries.TryGetValue(_category, out var l) ? l : [];
        if (_searching)
        {
            var query = _search.Text.Trim();
            _searchCount.Text = query.Length == 0 ? "" : list.Count == 1 ? "1 found" : $"{list.Count} found";
            _empty.Visible = query.Length > 0 && list.Count == 0;
            _empty.Text = $"Nothing matches {query}. Try a good like Wool or a tier like Settlers.";
        }
        else _empty.Visible = false;
        var first = true;
        foreach (var group in list.GroupBy(e => (e.Group, e.GroupTitle)))
        {
            if (!first)
            {
                _groups.AddChild(Ui.Gap(4));
                var sep = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
                sep.AddThemeConstantOverride("separation", 0);
                sep.AddChild(Ui.Gap(0, 4));
                sep.AddChild(new ColorRect { Color = UiTokens.Line, CustomMinimumSize = new Vector2(1, 140), MouseFilter = MouseFilterEnum.Ignore });
                _groups.AddChild(sep);
                _groups.AddChild(Ui.Gap(9));
            }
            first = false;
            var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Pass };
            col.AddThemeConstantOverride("separation", 3);
            col.AddChild(Ui.Overline(group.Key.GroupTitle, true));
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass };
            row.AddThemeConstantOverride("separation", CardGap);
            foreach (var entry in group)
            {
                var card = new BuildPanelCard(entry);
                card.Pressed += () => OnCardPressed(card);
                card.GuiInput += OnRowInput;
                card.MouseEntered += () => { _hovered = card; _hoverTime = 0; _tooltip.Close(); };
                card.MouseExited += () => { if (_hovered == card) { _hovered = null; _tooltip.Close(); } };
                row.AddChild(card);
                _cards.Add(card);
            }
            col.AddChild(row);
            _groups.AddChild(col);
        }
        Refresh();
        SyncPlacing();
    }

    private List<BuildEntry> SearchResults(string query)
    {
        var words = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<(BuildEntry Entry, int Cat, int Index)>();
        if (words.Length == 0) return [];
        var ci = 0;
        foreach (var (cat, list) in _entries)
        {
            ci++;
            for (var i = 0; i < list.Count; i++)
            {
                var e = list[i];
                var id = e.Def?.Id ?? e.Key;
                if (!words.All(w => e.Search.Contains(w, StringComparison.Ordinal)) || !seen.Add(id)) continue;
                result.Add((e, ci, i));
            }
        }
        return result.OrderBy(r => r.Entry.Group).ThenBy(r => r.Cat).ThenBy(r => r.Index).Select(r => r.Entry).ToList();
    }

    /// <summary>Updates costs, missing materials and locks of the shown cards (HUD refresh, 5 per second).</summary>
    public void Refresh()
    {
        if (!Visible) return;
        var sim = _hud.GameSim;
        var settlement = _hud.CurrentSettlement();
        foreach (var card in _cards)
        {
            // An open tooltip follows its card, so both always show the same numbers (DD-127).
            if (card.SetState(BuildCatalog.State(sim, _hud.LocalPlayer, settlement, card.Entry)) && _tooltip.Visible && card == _tooltipCard)
                OpenTooltip(card);
        }
    }

    private void RefreshTabs()
    {
        var sim = _hud.GameSim;
        foreach (var (cat, tab) in _tabButtons)
        {
            BuildEntry? firstLocked = null;
            string? detail = null;
            var allLocked = true;
            foreach (var e in _entries[cat])
            {
                if (BuildCatalog.Lock(sim, _hud.LocalPlayer, e) is not { } l) { allLocked = false; break; }
                if (firstLocked is null || e.UnlockResidents < firstLocked.UnlockResidents) { firstLocked = e; detail = l.Detail; }
            }
            StyleTab(tab, allLocked);
            var name = BuildCatalog.CategoryName(cat);
            tab.Spec = allLocked
                ? new TooltipSpec(name, $"Nothing to build here yet. {detail ?? ""}".Trim(), "You can still look at the buildings.", null, TooltipKind.Mechanic)
                : TooltipSpec.Label(name);
        }
    }

    /// <summary>Beginner guide (DD-118): the card of building or crop <paramref name="id"/>, or the tab it is on. <paramref name="reveal"/>
    /// scrolls to the card. Null while the search or the scroll position hides it.</summary>
    internal Control? FindEntry(string id, bool reveal)
    {
        bool Is(BuildEntry e) => e.Kind == BuildEntryKind.Field ? e.CropId == id : e.Def?.Id == id;
        if (_cards.FirstOrDefault(c => Is(c.Entry)) is { } card)
        {
            if (reveal) _scroll.EnsureControlVisible(card);
            return _scroll.GetGlobalRect().Grow(4).Encloses(card.GetGlobalRect()) ? card : null;
        }
        if (_searching) return null;
        foreach (var (cat, list) in _entries)
            if (list.Any(Is)) return _tabButtons[cat];
        return null;
    }

    /// <summary>Marks the card whose building, field, tree or surface the tool is placing.</summary>
    public void SyncPlacing()
    {
        var tool = _hud.Tool;
        foreach (var card in _cards)
        {
            var e = card.Entry;
            card.Placing = e.Kind switch
            {
                BuildEntryKind.Building => tool.Mode is ToolMode.Building or ToolMode.FoundSettlement && tool.BuildingId == e.Def!.Id,
                BuildEntryKind.Tree => tool.Mode == ToolMode.Plant && tool.PlantCrop is null,
                BuildEntryKind.Field => tool.Mode == ToolMode.Plant && tool.PlantCrop == e.CropId,
                BuildEntryKind.Surface => tool.Mode == ToolMode.Road && tool.RoadSurface == e.Surface,
                _ => false,
            };
        }
    }

    // ---------------------------------------------------------------- input

    private void OnCardPressed(BuildPanelCard card)
    {
        if (_suppressClick)
        {
            _suppressClick = false;
            return;
        }
        if (card.Locked)
        {
            OpenTooltip(card);
            Core.SoundFx.Play(Core.Sfx.Reject);
            return;
        }
        _tooltip.Close();
        if (_search.HasFocus()) _search.ReleaseFocus();
        EntryActivated?.Invoke(card.Entry);
    }

    private void ActivateFirstResult()
    {
        var card = _cards.FirstOrDefault(c => !c.Locked);
        _search.ReleaseFocus();
        if (card is not null) EntryActivated?.Invoke(card.Entry);
    }

    /// <summary>Press, drag and wheel on the card row (cards forward their input here).</summary>
    private void OnRowInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mb:
                if (mb.Pressed)
                {
                    _pressing = true;
                    _dragged = false;
                    _suppressClick = false;
                    _pressX = mb.GlobalPosition.X;
                    _pressScroll = _scroll.ScrollHorizontal;
                }
                else
                {
                    _pressing = false;
                    if (_dragged) _suppressClick = true;
                    _dragged = false;
                }
                break;
            case InputEventMouseMotion mm when _pressing && (mm.ButtonMask & MouseButtonMask.Left) != 0:
            {
                var dx = mm.GlobalPosition.X - _pressX;
                if (!_dragged && Math.Abs(dx) > 8)
                {
                    _dragged = true;
                    _tooltip.Close();
                }
                if (_dragged) _scroll.ScrollHorizontal = (int)(_pressScroll - dx);
                break;
            }
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelLeft } when e is InputEventMouseButton w && !w.IsCommandOrControlPressed():
                if (_cards.Count == 0) break;
                _scroll.ScrollHorizontal -= BuildPanelCard.CardWidth + CardGap;
                _tooltip.Close();
                AcceptEvent();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown or MouseButton.WheelRight } when e is InputEventMouseButton w2 && !w2.IsCommandOrControlPressed():
                if (_cards.Count == 0) break;
                _scroll.ScrollHorizontal += BuildPanelCard.CardWidth + CardGap;
                _tooltip.Close();
                AcceptEvent();
                break;
        }
    }

    public override void _GuiInput(InputEvent e)
    {
        // Wheel over the panel background must not zoom the camera.
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight })
            AcceptEvent();
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible || e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.CtrlPressed || key.AltPressed || key.MetaPressed) return;
        if (key.Keycode is Key.Enter or Key.KpEnter && _hovered is { } hovered && !_search.HasFocus())
        {
            OnCardPressed(hovered);
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.P } key || key.CtrlPressed || key.AltPressed || key.MetaPressed || key.ShiftPressed) return;
        if (_hud.Driver.IsSpectator) return;
        if (!Visible)
        {
            Pinned = true;
            _hud.SetBuildMenu(true);
        }
        else Pinned = !Pinned;
        GetViewport().SetInputAsHandled();
    }

    private void OnSearchInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            CloseSearch();
            _search.AcceptEvent();
        }
    }

    /// <summary>Opens the empty search row and focuses it.</summary>
    public void OpenSearch()
    {
        SetSearching(true);
        _search.Text = "";
        _search.GrabFocus();
        _scroll.ScrollHorizontal = 0;
        RebuildCards();
    }

    public void CloseSearch()
    {
        if (!_searching) return;
        SetSearching(false);
        RebuildCards();
    }

    private void SetSearching(bool on)
    {
        _searching = on;
        _tabs.Visible = !on;
        _searchRow.Visible = on;
        _searchButton.SetPressedNoSignal(on);
        _searchButton.AddThemeStyleboxOverride("normal", UiStyles.Box(UiTokens.Raised, on ? UiTokens.Text3 : UiTokens.LineStrong, 1, UiTokens.RadiusInput));
        if (!on)
        {
            if (_search.HasFocus()) _search.ReleaseFocus();
            _search.Text = "";
            _empty.Visible = false;
        }
    }

    // ---------------------------------------------------------------- tooltip

    private void OpenTooltip(BuildPanelCard card)
    {
        _tooltipCard = card;
        var tool = _hud.Tool;
        var compact = tool.Mode != ToolMode.None;
        var state = BuildCatalog.State(_hud.GameSim, _hud.LocalPlayer, _hud.CurrentSettlement(), card.Entry);
        _tooltip.Open(_hud.GameSim, card.Entry, state, compact, card.Placing, card.GetGlobalRect(), GlobalPosition.Y - 12, GetViewportRect().Size);
    }

    /// <summary>Test and screenshot hook: scrolls to the card with this building id and shows its tooltip.</summary>
    public bool PreviewTooltip(string buildingId)
    {
        if (_cards.All(c => c.Entry.Def?.Id != buildingId)) return false;
        _pendingTooltip = buildingId;
        _pendingFrames = 3;
        return true;
    }

    private BuildPanelCard? _tooltipCard;
    private string? _pendingTooltip;
    private int _pendingFrames;

    // ---------------------------------------------------------------- pieces

    private static void StyleTab(BuildPanelTipButton tab, bool locked)
    {
        tab.AddThemeStyleboxOverride("normal", UiStyles.Empty(9, 0));
        tab.AddThemeStyleboxOverride("hover", Pad(UiStyles.Box(new Color(UiTokens.Raised, 0.55f), null, 0, UiTokens.RadiusInput)));
        tab.AddThemeStyleboxOverride("pressed", Pad(UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusInput)));
        tab.AddThemeStyleboxOverride("hover_pressed", Pad(UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusInput)));
        tab.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        var idle = locked ? UiTokens.Text3 : UiTokens.Text2;
        foreach (var c in new[] { "font_color", "icon_normal_color" }) tab.AddThemeColorOverride(c, idle);
        foreach (var c in new[] { "font_hover_color", "icon_hover_color" }) tab.AddThemeColorOverride(c, locked ? UiTokens.Text2 : UiTokens.Text);
        foreach (var c in new[] { "font_pressed_color", "font_hover_pressed_color", "icon_pressed_color", "icon_hover_pressed_color" }) tab.AddThemeColorOverride(c, UiTokens.Text);
        tab.AddThemeFontSizeOverride("font_size", 13);
        if (!tab.HasThemeFontOverride("font")) tab.AddThemeFontOverride("font", UiFonts.SemiBold);
        tab.AddThemeConstantOverride("h_separation", 5);
        tab.AddThemeConstantOverride("icon_max_width", 18);
    }

    private static StyleBoxFlat Pad(StyleBoxFlat box)
    {
        box.ContentMarginLeft = 9;
        box.ContentMarginRight = 10;
        return box;
    }

    private static BuildPanelTipButton IconButton(string icon, TooltipSpec tip)
    {
        var b = new BuildPanelTipButton
        {
            Icon = UiIcons.Icon(icon, 18, Colors.White),
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(32, 32),
            IconAlignment = HorizontalAlignment.Center,
            ExpandIcon = false,
            Spec = tip,
        };
        b.AddThemeStyleboxOverride("normal", UiStyles.Box(UiTokens.Raised, UiTokens.LineStrong, 1, UiTokens.RadiusInput));
        b.AddThemeStyleboxOverride("hover", UiStyles.Box(UiTokens.RaisedHover, UiTokens.LineStrong, 1, UiTokens.RadiusInput));
        b.AddThemeStyleboxOverride("pressed", UiStyles.Box(UiTokens.Raised, UiTokens.Text3, 1, UiTokens.RadiusInput));
        b.AddThemeStyleboxOverride("hover_pressed", UiStyles.Box(UiTokens.RaisedHover, UiTokens.Text3, 1, UiTokens.RadiusInput));
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        foreach (var c in new[] { "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_hover_pressed_color" })
            b.AddThemeColorOverride(c, UiTokens.Text);
        b.AddThemeConstantOverride("icon_max_width", 18);
        return b;
    }

    /// <summary>Edge fade over the card row: transparent to surface (the row continues under it).</summary>
    private static TextureRect Fade(bool left)
    {
        var gradient = new Gradient();
        var solid = new Color(UiTokens.Surface, 0.96f);
        var clear = new Color(UiTokens.Surface, 0f);
        gradient.SetColor(0, left ? solid : clear);
        gradient.SetColor(1, left ? clear : solid);
        gradient.SetOffset(1, 1);
        return new TextureRect
        {
            Texture = new GradientTexture2D { Gradient = gradient, Width = 48, Height = 8, FillFrom = new Vector2(0, 0), FillTo = new Vector2(1, 0) },
            StretchMode = TextureRect.StretchModeEnum.Scale,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
    }
}

/// <summary>Button with a kit rich tooltip (<see cref="RichTooltip"/>), for the build panel tabs and icon buttons.</summary>
public sealed partial class BuildPanelTipButton : Button
{
    private TooltipSpec? _spec;

    public TooltipSpec? Spec
    {
        get => _spec;
        set
        {
            _spec = value;
            TooltipText = value?.PlainText ?? "";
        }
    }

    public override GodotObject? _MakeCustomTooltip(string forText) => _spec is null ? null : RichTooltip.Build(_spec);
}
