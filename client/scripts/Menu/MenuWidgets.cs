using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Main menu entry (frame 01): 440 x 52, name in Source Sans 3 SemiBold 18 on the left and where it leads in
/// text3 13 on the right. Hover and keyboard focus raise the row. No tooltip needed: the hint says it.</summary>
public sealed partial class MenuEntry : Button
{
    private readonly KitLabel _hint;

    /// <summary>Creates an entry. <paramref name="quiet"/> is the smaller text3 style of "Quit to desktop".</summary>
    public MenuEntry(string text, string? hint, Action onPressed, bool quiet = false)
    {
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        CustomMinimumSize = new Vector2(0, quiet ? 44 : UiTokens.ButtonHeightMenu);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var hover = UiStyles.Box(new Color(UiTokens.Raised, 0.9f), null, 0, UiTokens.RadiusInput);
        AddThemeStyleboxOverride("normal", UiStyles.Empty());
        AddThemeStyleboxOverride("hover", hover);
        AddThemeStyleboxOverride("pressed", UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusInput));
        AddThemeStyleboxOverride("hover_pressed", hover);
        AddThemeStyleboxOverride("focus", UiStyles.Box(new Color(UiTokens.Raised, 0.9f), UiTokens.Focus, 1, UiTokens.RadiusInput));
        AddThemeStyleboxOverride("disabled", UiStyles.Empty());
        var row = Ui.HBox(UiTokens.S16);
        row.MouseFilter = MouseFilterEnum.Ignore;
        row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        row.OffsetLeft = 16;
        row.OffsetRight = -16;
        AddChild(row);
        var label = Ui.Text(text, TextStyle.Control, quiet ? UiTokens.Text3 : UiTokens.Text);
        label.AddThemeFontSizeOverride("font_size", quiet ? 15 : 18);
        label.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(label);
        _hint = Ui.Text(hint ?? "", TextStyle.Small, UiTokens.Text3, ellipsis: true);
        _hint.HorizontalAlignment = HorizontalAlignment.Right;
        _hint.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(_hint);
        Pressed += onPressed;
        if (quiet)
        {
            MouseEntered += () => Ui.Tint(label, UiTokens.Text2);
            MouseExited += () => Ui.Tint(label, UiTokens.Text3);
        }
    }

    /// <summary>Right-aligned hint ("3 saves").</summary>
    public string Hint { get => _hint.Text; set => _hint.Text = value; }
}

/// <summary>Label / value rows of a details panel ("Map  Generated (fair)"): labels text3 14 in a 112 px column,
/// values text 14, one row every 26 px. Long values are cut with three dots and show in full on hover.</summary>
public sealed partial class KeyValueList : GridContainer
{
    /// <summary>Creates an empty list. <paramref name="labelWidth"/> is the label column.</summary>
    public KeyValueList(int labelWidth = 112)
    {
        Columns = 2;
        AddThemeConstantOverride("h_separation", 0);
        AddThemeConstantOverride("v_separation", 9);
        LabelWidth = labelWidth;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
    }

    private int LabelWidth { get; }

    /// <summary>Adds a row. <paramref name="color"/> tints the value (danger for problems).</summary>
    public KitLabel Add(string label, string value, Color? color = null)
    {
        var l = Ui.Text(label, TextStyle.Secondary, UiTokens.Text3);
        l.CustomMinimumSize = new Vector2(LabelWidth, 0);
        l.VerticalAlignment = VerticalAlignment.Top;
        AddChild(l);
        var v = Ui.Text(value, TextStyle.Secondary, color ?? UiTokens.Text, ellipsis: true);
        v.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(v);
        return v;
    }

    /// <summary>Removes all rows.</summary>
    public void Clear()
    {
        foreach (var c in GetChildren()) { RemoveChild(c); c.QueueFree(); }
    }
}

/// <summary>Square map preview well (bg #16343F, line outline, r4). <see cref="Show"/> renders a map id on a background
/// task (generated maps take up to 1.5 s) and shows "No preview" for unknown maps. Screens that generate the map
/// themselves (match setup) call <see cref="ShowResult"/>, <see cref="ShowBusy"/> or <see cref="ShowMessage"/>.
/// Start harbours are 8 px squares with a dark outline, white by default or in the colours of
/// <see cref="SetMarks"/> (start index order, null entries stay white = open slot).</summary>
public sealed partial class MapPreviewBox : PanelContainer
{
    private static readonly Color Sea = UiTokens.Hex("16343F");
    private static readonly Color MarkOutline = UiTokens.Hex("0B1418");
    private readonly TextureRect _image;
    private readonly KitLabel _empty;
    private readonly Marks _marks;
    private Task<MapPreview.Result>? _task;
    private string? _id;

    /// <summary>Creates the box <paramref name="size"/> px square.</summary>
    public MapPreviewBox(int size = 240)
    {
        CustomMinimumSize = new Vector2(size, size);
        SizeFlagsVertical = SizeFlags.ShrinkBegin;
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        AddThemeStyleboxOverride("panel", UiStyles.Box(Sea, UiTokens.Line, 1, UiTokens.RadiusInput, 1, 1));
        _image = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Linear,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_image);
        _marks = new Marks(this) { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_marks);
        _empty = Ui.Text("", TextStyle.Small, UiTokens.Text3);
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.VerticalAlignment = VerticalAlignment.Center;
        _empty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_empty);
        SetProcess(false);
    }

    /// <summary>Side length in UI px.</summary>
    public int Side
    {
        get => (int)CustomMinimumSize.X;
        set => CustomMinimumSize = new Vector2(value, value);
    }

    private IReadOnlyList<Vector2> _starts = [];
    private IReadOnlyList<Color?>? _colors;

    /// <summary>Colours of the start harbours in start index order; null (or a null entry) draws white.</summary>
    public void SetMarks(IReadOnlyList<Color?>? colors)
    {
        _colors = colors;
        _marks.QueueRedraw();
    }

    /// <summary>Shows the map <paramref name="mapId"/> (null: "No preview").</summary>
    public void Show(string? mapId)
    {
        if (mapId == _id) return;
        _id = mapId;
        _image.Texture = null;
        _starts = [];
        _marks.QueueRedraw();
        if (mapId is null || MatchLauncher.Content.FindMap(mapId) is null && !ProceduralMaps.TryParseIslesMapId(mapId, out IslesMapSpec _))
        {
            _empty.Text = "No preview";
            _task = null;
            SetProcess(false);
            return;
        }
        _empty.Text = "Drawing the map";
        var content = MatchLauncher.Content;
        _task = Task.Run(() => MapPreview.Build(content, mapId));
        SetProcess(true);
    }

    /// <summary>Shows a finished preview (the caller generated it).</summary>
    public void ShowResult(MapPreview.Result r)
    {
        _id = r.Id;
        _task = null;
        SetProcess(false);
        _image.Modulate = Colors.White;
        _image.Texture = MapPreview.ToTexture(r);
        _starts = r.Map is null ? [] : r.Starts;
        _empty.Text = r.Map is null ? "No map for this seed" : "";
        _marks.Visible = true;
        _marks.QueueRedraw();
    }

    /// <summary>Keeps the old image dimmed and says what is happening ("Drawing the map").</summary>
    public void ShowBusy(string text)
    {
        _image.Modulate = new Color(1, 1, 1, 0.35f);
        _marks.Visible = false;
        _empty.Text = text;
    }

    /// <summary>Clears the image and shows <paramref name="text"/> in the middle.</summary>
    public void ShowMessage(string text)
    {
        _id = null;
        _image.Texture = null;
        _starts = [];
        _empty.Text = text;
        _marks.QueueRedraw();
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (_task is not { IsCompleted: true } task) return;
        _task = null;
        SetProcess(false);
        var result = task.IsCompletedSuccessfully ? task.Result : null;
        if (result is null || result.Id != _id || result.Map is null)
        {
            if (result is null || result.Id == _id) _empty.Text = "No preview";
            return;
        }
        ShowResult(result);
    }

    /// <summary>Start harbour squares drawn over the image.</summary>
    private sealed partial class Marks : Control
    {
        private readonly MapPreviewBox _box;
        public Marks(MapPreviewBox box) => _box = box;

        public override void _Draw()
        {
            if (_box._image.Texture is not { } tex || _box._starts.Count == 0) return;
            var area = Size;
            var ts = tex.GetSize();
            var scale = Math.Min(area.X / ts.X, area.Y / ts.Y);
            var shown = ts * scale;
            var origin = (area - shown) / 2;
            for (var i = 0; i < _box._starts.Count; i++)
            {
                var p = origin + _box._starts[i] * shown;
                var color = _box._colors is { } c && i < c.Count && c[i] is { } col ? col : Colors.White;
                var rect = new Rect2(p - new Vector2(4, 4), new Vector2(8, 8));
                DrawRect(rect.Grow(1), MarkOutline);
                DrawRect(rect, color);
            }
        }
    }
}

/// <summary>Colour select of a players table row (52 x 32 well with a 14 px swatch and a chevron). Opens a list of
/// the player colours: taken colours stay visible, disabled, with the name of whoever has them (rule 2). The list
/// shows at most 8 rows, then scrolls, and opens upward when there is no room below. Read-only pickers show the
/// swatch only.</summary>
public sealed partial class SwatchPicker : Button
{
    /// <summary>One colour of the list.</summary>
    public sealed record Choice(string Name, Color Color, string? TakenBy);

    private readonly ColorRect _swatch;
    private readonly TextureRect _chevron;
    private readonly Func<IReadOnlyList<Choice>> _choices;
    private PopupHandle? _popup;
    private bool _editable = true;

    /// <summary>Raised with the picked colour index.</summary>
    public event Action<int>? Picked;

    /// <summary>Creates a picker; <paramref name="choices"/> is read each time the list opens.</summary>
    public SwatchPicker(Func<IReadOnlyList<Choice>> choices)
    {
        _choices = choices;
        CustomMinimumSize = new Vector2(52, 32);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        _swatch = new ColorRect { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_swatch);
        _swatch.Position = new Vector2(10, 9);
        _swatch.Size = new Vector2(14, 14);
        _chevron = Ui.Icon("chevronDown", 16, UiTokens.Text2);
        AddChild(_chevron);
        _chevron.Position = new Vector2(30, 8);
        _chevron.Size = new Vector2(16, 16);
        Paint();
        Pressed += Open;
    }

    /// <summary>Swatch colour.</summary>
    public Color Color { get => _swatch.Color; set => _swatch.Color = value; }

    /// <summary>False: plain swatch, no well, no list (other players' rows, guests, saves).</summary>
    public bool Editable
    {
        get => _editable;
        set { _editable = value; Paint(); }
    }

    private void Paint()
    {
        var well = UiStyles.Box(UiTokens.Bg, UiTokens.Line, 1, UiTokens.RadiusInput);
        var hover = UiStyles.Box(UiTokens.Bg, UiTokens.Text3, 1, UiTokens.RadiusInput);
        foreach (var s in new[] { "normal", "pressed", "disabled" }) AddThemeStyleboxOverride(s, _editable ? well : UiStyles.Empty());
        AddThemeStyleboxOverride("hover", _editable ? hover : UiStyles.Empty());
        AddThemeStyleboxOverride("hover_pressed", _editable ? hover : UiStyles.Empty());
        AddThemeStyleboxOverride("focus", _editable ? UiStyles.FocusRing() : UiStyles.Empty());
        _chevron.Visible = _editable;
        Disabled = !_editable;
        FocusMode = _editable ? FocusModeEnum.All : FocusModeEnum.None;
        MouseDefaultCursorShape = _editable ? CursorShape.PointingHand : CursorShape.Arrow;
    }

    /// <summary>Opens the colour list (also used by the dev screenshots).</summary>
    public void Open()
    {
        if (!_editable) return;
        if (_popup?.IsOpen == true) { _popup.Close(); return; }
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Popup, UiTokens.LineStrong, 1, UiTokens.RadiusInput, 4, 4).WithShadow(16, 12));
        var scroll = new ScrollRegion(2);
        var choices = _choices();
        var visible = Math.Min(choices.Count, UiTokens.DropdownMaxItems);
        scroll.CustomMinimumSize = new Vector2(252, visible * 34 + Math.Max(0, visible - 1) * 2);
        panel.AddChild(scroll);
        Button? current = null;
        for (var i = 0; i < choices.Count; i++)
        {
            var c = choices[i];
            var index = i;
            var mine = c.Color.IsEqualApprox(Color);
            var taken = c.TakenBy is not null && !mine;
            var b = new Button { FocusMode = FocusModeEnum.All, CustomMinimumSize = new Vector2(0, 34), SizeFlagsHorizontal = SizeFlags.ExpandFill, Disabled = taken };
            b.AddThemeStyleboxOverride("normal", mine ? UiStyles.Box(UiTokens.Raised, null, 0, 3) : UiStyles.Empty());
            b.AddThemeStyleboxOverride("hover", UiStyles.Box(UiTokens.Raised, null, 0, 3));
            b.AddThemeStyleboxOverride("pressed", UiStyles.Box(UiTokens.Raised, null, 0, 3));
            b.AddThemeStyleboxOverride("disabled", UiStyles.Empty());
            b.AddThemeStyleboxOverride("focus", UiStyles.Outline(UiTokens.Focus, 1, 3));
            if (taken) b.TooltipText = $"{c.Name} is taken by {c.TakenBy}.";
            var row = Ui.HBox(12);
            row.MouseFilter = MouseFilterEnum.Ignore;
            row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            row.OffsetLeft = 12; row.OffsetRight = -12;
            b.AddChild(row);
            row.AddChild(new ColorRect
            {
                Color = taken ? c.Color.Darkened(0.55f) : c.Color, CustomMinimumSize = new Vector2(14, 14),
                SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore,
            });
            var name = Ui.Text(c.Name, TextStyle.Secondary, taken ? UiTokens.Text3 : UiTokens.Text);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            name.MouseFilter = MouseFilterEnum.Ignore;
            row.AddChild(name);
            if (taken)
            {
                var who = Ui.Text(c.TakenBy!, TextStyle.Caption, UiTokens.Text3, ellipsis: true);
                who.HorizontalAlignment = HorizontalAlignment.Right;
                who.MouseFilter = MouseFilterEnum.Ignore;
                who.CustomMinimumSize = new Vector2(0, 0);
                row.AddChild(who);
            }
            b.Pressed += () =>
            {
                _popup?.Close();
                if (!mine) Picked?.Invoke(index);
            };
            scroll.Content.AddChild(b);
            if (mine) current = b;
        }
        _popup = PopupLayer.Open(this, panel, false, () => { if (IsInstanceValid(this) && IsInsideTree()) GrabFocus(); });
        if (current is not null) Callable.From(() => { if (IsInstanceValid(current)) current.GrabFocus(); }).CallDeferred();
    }
}

/// <summary>Small building blocks of the menu screens.</summary>
public static partial class MenuParts
{
    /// <summary>Centred empty or offline state for a list area: icon, title, one or two sentences and an optional
    /// action button.</summary>
    public static Control EmptyState(string icon, string title, string body, KitButton? action = null, bool busy = false)
    {
        var col = Ui.VBox(UiTokens.S8);
        col.Alignment = BoxContainer.AlignmentMode.Center;
        col.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        col.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        Control mark = busy ? new StepIndicator(StepState.Active) : Ui.Icon(icon, 28, UiTokens.Text3);
        mark.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        col.AddChild(mark);
        col.AddChild(Ui.Gap(0, 4));
        var t = Ui.Text(title, TextStyle.BodyStrong);
        t.AddThemeFontSizeOverride("font_size", 16);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(t);
        var b = Ui.Text(body, TextStyle.Secondary, UiTokens.Text2);
        b.HorizontalAlignment = HorizontalAlignment.Center;
        b.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        b.CustomMinimumSize = new Vector2(360, 0);
        b.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        col.AddChild(b);
        if (action is not null)
        {
            col.AddChild(Ui.Gap(0, 8));
            action.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            col.AddChild(action);
        }
        return col;
    }

    /// <summary>Player line of a details panel: optional slot number, colour dot (outline for an open slot), name and a
    /// right-aligned note ("Host", "you", "AI, Medium").</summary>
    public static Control PlayerLine(int? slot, Color? color, string name, string note, bool open = false, int height = 36)
    {
        var row = Ui.HBox(UiTokens.S12);
        row.CustomMinimumSize = new Vector2(0, height);
        if (slot is { } n)
        {
            var num = Ui.Text(n.ToString(CultureInfo.InvariantCulture), TextStyle.Secondary, UiTokens.Text3);
            num.CustomMinimumSize = new Vector2(16, 0);
            row.AddChild(num);
        }
        row.AddChild(new Dot(color, open) { CustomMinimumSize = new Vector2(12, 12), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        var label = Ui.Text(name, open ? TextStyle.Body : TextStyle.BodyStrong, open ? UiTokens.Text3 : UiTokens.Text, ellipsis: true);
        row.AddChild(label);
        if (note.Length > 0)
        {
            var nl = Ui.Text(note, TextStyle.Small, UiTokens.Text3);
            nl.HorizontalAlignment = HorizontalAlignment.Right;
            row.AddChild(nl);
        }
        return row;
    }

    /// <summary>One action of a row menu. <paramref name="Danger"/> paints it in the danger text colour (Kick).</summary>
    public sealed record MenuAction(string Text, Action OnPressed, bool Danger = false, string? DisabledReason = null);

    /// <summary>Row menu trigger (three dots, 32 x 32, label tooltip). <paramref name="actions"/> is read when it
    /// opens, so the list always fits the current state.</summary>
    public static KitButton RowMenu(string label, Func<IReadOnlyList<MenuAction>> actions)
    {
        KitButton? button = null;
        button = Ui.IconBtn("more", label, () => OpenMenu(button!, actions()), bare: true, iconSize: 20);
        button.CustomMinimumSize = new Vector2(32, 32);
        button.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        return button;
    }

    /// <summary>Opens a small action list under <paramref name="anchor"/> (flips above without room).</summary>
    public static PopupHandle OpenMenu(Control anchor, IReadOnlyList<MenuAction> actions)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Popup, UiTokens.LineStrong, 1, UiTokens.RadiusInput, 4, 4).WithShadow(16, 12));
        var col = Ui.VBox(2);
        col.CustomMinimumSize = new Vector2(200, 0);
        panel.AddChild(col);
        PopupHandle? handle = null;
        foreach (var a in actions)
        {
            var b = new KitButton(a.Text, ButtonKind.Ghost, ButtonSize.Compact) { Alignment = HorizontalAlignment.Left };
            b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            if (a.Danger) b.AddThemeColorOverride("font_color", UiTokens.DangerText);
            b.DisabledReason = a.DisabledReason;
            var act = a.OnPressed;
            b.Pressed += () => { handle?.Close(); act(); };
            col.AddChild(b);
        }
        handle = PopupLayer.Open(anchor, panel, false);
        return handle;
    }

    /// <summary>Panel title (Spectral Medium 22) for detail panels.</summary>
    public static KitLabel DetailTitle(string text)
    {
        var l = Ui.Text(text, TextStyle.SectionTitle, ellipsis: true);
        return l;
    }

    /// <summary>Filled colour dot, or an outlined ring for open slots.</summary>
    public sealed partial class Dot : Control
    {
        private readonly Color? _color;
        private readonly bool _open;

        /// <summary>Creates a dot.</summary>
        public Dot(Color? color, bool open)
        {
            _color = color;
            _open = open;
            MouseFilter = MouseFilterEnum.Ignore;
        }

        /// <inheritdoc/>
        public override void _Draw()
        {
            var c = Size / 2;
            var r = Math.Min(Size.X, Size.Y) / 2;
            if (_open || _color is null) DrawArc(c, r - 0.5f, 0, Mathf.Tau, 24, UiTokens.LineStrong, 1, true);
            else DrawCircle(c, r, _color.Value, true, -1, true);
        }
    }
}

/// <summary>Player-facing formatting for menu lists (dates, game time, maps, rules, population).</summary>
public static class MenuText
{
    private static readonly CultureInfo En = CultureInfo.InvariantCulture;

    /// <summary>"Today 21:47", "Yesterday", "3 days ago" style save time (local time).</summary>
    public static string Saved(DateTime utc, bool withTimeAlways = false)
    {
        var local = utc.ToLocalTime();
        var days = (DateTime.Now.Date - local.Date).Days;
        var time = local.ToString("HH:mm", En);
        return days switch
        {
            0 => $"Today {time}",
            1 => withTimeAlways ? $"Yesterday {time}" : "Yesterday",
            _ when local.Year == DateTime.Now.Year => local.ToString("d MMM", En) + (withTimeAlways ? $", {time}" : ""),
            _ => local.ToString("d MMM yyyy", En),
        };
    }

    /// <summary>"today 21:47", "yesterday", "3 days ago", "12 Dec" for recent hosts.</summary>
    public static string Ago(DateTime utc)
    {
        var local = utc.ToLocalTime();
        var days = (DateTime.Now.Date - local.Date).Days;
        return days switch
        {
            <= 0 => "today",
            1 => "yesterday",
            < 7 => $"{days} days ago",
            _ when local.Year == DateTime.Now.Year => local.ToString("d MMM", En),
            _ => local.ToString("d MMM yyyy", En),
        };
    }

    /// <summary>Game time "2:14:08" from a tick count.</summary>
    public static string GameTime(long tick)
    {
        var s = (long)SimTime.TicksToSeconds(tick);
        return Clock(s);
    }

    /// <summary>Game time "2:14:08" from seconds.</summary>
    public static string GameTime(double seconds) => Clock((long)seconds);

    private static string Clock(long s) => $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}";

    /// <summary>Short map label for lists: "Four Isles", "Generated, fair".</summary>
    public static string MapShort(ContentDatabase content, string mapId)
    {
        if (ProceduralMaps.TryParseIslesMapId(mapId, out IslesMapSpec spec))
            return spec.Mode == IslesMode.Fair ? "Generated, fair" : "Generated, random";
        return content.Maps.FirstOrDefault(m => m.Id == mapId)?.Name ?? (mapId.Length > 0 ? mapId : "Unknown map");
    }

    /// <summary>Map line for details: "Generated (fair), 24 islands" or the map name.</summary>
    public static string MapLong(ContentDatabase content, string mapId)
    {
        if (!ProceduralMaps.TryParseIslesMapId(mapId, out IslesMapSpec spec)) return MapShort(content, mapId);
        var mode = spec.Mode == IslesMode.Fair ? "Generated (fair)" : "Generated (random)";
        return spec.Islands == ProceduralMaps.IslesAutoIslands ? mode : $"{mode}, {spec.Islands} islands";
    }

    /// <summary>"Small to Large" for generated maps, null otherwise.</summary>
    public static string? IslandSizes(string mapId) =>
        ProceduralMaps.TryParseIslesMapId(mapId, out IslesMapSpec spec) ? $"{spec.Min} to {spec.Max}" + (spec.Shared ? ", shared start" : "") : null;

    /// <summary>"North / South" for generated maps, null otherwise.</summary>
    public static string? Climate(string mapId) =>
        ProceduralMaps.TryParseIslesMapId(mapId, out IslesMapSpec spec)
            ? spec.Climate switch { ClimateMode.NorthSouth => "North / South", ClimateMode.Fair => "Fair", _ => "Random" }
            : null;

    /// <summary>"Skirmish, 140 Settlers" or "Continuous".</summary>
    public static string Victory(ContentDatabase content, string? victoryId, int? targetOverride = null)
    {
        if (victoryId is null) return "Unknown";
        var v = content.FindVictoryCondition(victoryId);
        if (v is null) return victoryId;
        if (v.Type == VictoryType.None) return "Continuous";
        var target = targetOverride ?? v.DefaultTarget;
        var tier = v.TierId is { } t ? content.FindTier(t)?.Name ?? t : "residents";
        return target > 0 ? $"Skirmish, {target:N0} {tier}" : "Skirmish";
    }

    /// <summary>"Standard (8,000 coins)".</summary>
    public static string Start(ContentDatabase content, MatchConfig c)
    {
        var start = content.StartingConditions.FirstOrDefault(s => s.Id == c.StartingConditionsId);
        var coins = c.StartingTreasuryOverride ?? start?.Treasury;
        return (start?.Name ?? c.StartingConditionsId) + (coins is { } t ? $" ({t:N0} coins)" : "");
    }

    /// <summary>"Normal, return up to 2 times", "Off".</summary>
    public static string Pirates(MatchConfig c)
    {
        if (!c.PiratesEnabled) return c.PeacefulMode ? "Off (peaceful mode)" : "Off";
        var mode = c.PirateMode == PirateMode.Plague ? "Plague" : "Normal";
        return $"{mode}, " + PirateReturnText(c.PirateReturns, c.PirateReturnLimit).ToLowerInvariant();
    }

    /// <summary>How often a defeated pirate crew comes back. A limit of N means the Nth defeat is final
    /// (<c>PirateWaveSystem.DefeatWave</c>), so the crew returns N - 1 times: "Never return", "Return once",
    /// "Return up to 2 times", "Always return".</summary>
    public static string PirateReturnText(PirateReturns returns, int limit) => returns == PirateReturns.Always
        ? "Always return"
        : (limit - 1) switch
        {
            <= 0 => "Never return",
            1 => "Return once",
            var n => $"Return up to {n} times",
        };

    /// <summary>"412 Settlers, 96 Merchants" from a header summary in tier order, "Unknown" for older saves.</summary>
    public static string Population(ContentDatabase content, SaveHeaderPlayer? player)
    {
        if (player?.Population is not { } tiers) return "Unknown";
        if (tiers.Count == 0) return "No residents yet";
        var order = content.Tiers.Select((t, i) => (t.Id, i)).ToDictionary(x => x.Id, x => x.i);
        return string.Join(", ", tiers
            .OrderBy(t => order.GetValueOrDefault(t.TierId, int.MaxValue))
            .Select(t => $"{t.Residents:N0} {content.FindTier(t.TierId)?.Name ?? t.TierId}"));
    }

    /// <summary>The player a save belongs to locally: first human, else the first player.</summary>
    public static SaveHeaderPlayer? LocalPlayer(SaveHeader h) =>
        h.Players.FirstOrDefault(p => !p.IsAi) ?? h.Players.FirstOrDefault();

    /// <summary>Colour from "#RRGGBB" or the slot's player colour.</summary>
    public static Color PlayerColor(string? hex, int slotIndex) =>
        hex is { Length: > 0 } && Color.HtmlIsValid(hex) ? Color.FromHtml(hex) : UiTokens.PlayerColor(slotIndex + 1);

    /// <summary>"AI, Medium" for AI players.</summary>
    public static string AiNote(ContentDatabase content, string? difficultyId)
    {
        if (difficultyId is null) return "AI";
        var name = content.FindAiDifficulty(difficultyId)?.Name ?? difficultyId;
        var cut = name.IndexOf(" (", StringComparison.Ordinal);
        return "AI, " + (cut > 0 ? name[..cut] : name);
    }

    /// <summary>"8,340 coins" or "Unknown".</summary>
    public static string Coins(int? coins) => coins is { } c ? $"{c:N0} coins" : "Unknown";
}
