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

/// <summary>240 x 240 map preview well (bg #16343F, line outline, r4) that renders a map id on a background task
/// (generated maps take up to 1.5 s) and shows "No preview" for unknown maps.</summary>
public sealed partial class MapPreviewBox : PanelContainer
{
    private static readonly Color Sea = UiTokens.Hex("16343F");
    private readonly TextureRect _image;
    private readonly KitLabel _empty;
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
        _empty = Ui.Text("", TextStyle.Small, UiTokens.Text3);
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_empty);
        SetProcess(false);
    }

    /// <summary>Shows the map <paramref name="mapId"/> (null: "No preview").</summary>
    public void Show(string? mapId)
    {
        if (mapId == _id) return;
        _id = mapId;
        _image.Texture = null;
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
        _image.Texture = MapPreview.ToTexture(result);
        _empty.Text = "";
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

    /// <summary>"Normal, return up to 3 times", "Off".</summary>
    public static string Pirates(MatchConfig c)
    {
        if (!c.PiratesEnabled) return c.PeacefulMode ? "Off (peaceful mode)" : "Off";
        var mode = c.PirateMode == PirateMode.Plague ? "Plague" : "Normal";
        return c.PirateReturns == PirateReturns.Always ? $"{mode}, always return" : $"{mode}, return up to {c.PirateReturnLimit} times";
    }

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
