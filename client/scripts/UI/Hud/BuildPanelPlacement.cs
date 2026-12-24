using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI;

/// <summary>H03 placement feedback on top of the world while a tool is active:
/// <list type="bullet">
/// <item>Mode banner, top centre 16 px under the top bar: what is being placed and the three controls.</item>
/// <item>Info card (300 wide), fixed top left under the top bar so it never covers the building site: name, status
/// pill, reason as first line, cost with icons (missing red), rows such as producers in reach, road state and
/// expected output / min, short notes. Built from
/// <see cref="BuildTool.Tip"/>.</item>
/// <item>Producer badges over raw-good producers near a processor: goods icon with plus (in reach, green outline)
/// or cross (too far).</item>
/// </list>
/// Reads the tool only, never changes it.</summary>
public sealed partial class PlacementOverlay : Control
{
    private const int TipWidth = 300;

    private readonly BuildTool _tool;
    private readonly CameraRig _camera;
    private readonly Func<GameSimulation> _sim;
    private readonly PanelContainer _banner;
    private readonly HBoxContainer _bannerRow;
    private readonly PanelContainer _tip;
    private readonly VBoxContainer _tipCol;
    private readonly List<PanelContainer> _badges = new();
    private string _bannerKey = "";
    private int _tipVersion = -1;

    public PlacementOverlay(BuildTool tool, CameraRig camera, Func<GameSimulation> sim)
    {
        _tool = tool;
        _camera = camera;
        _sim = sim;
        Name = "PlacementOverlay";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        _banner = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false, Name = "ModeBanner" };
        _banner.AddThemeStyleboxOverride("panel", UiStyles.Box(new Color(UiTokens.Surface, 0.97f), UiTokens.Line, 1, 22, 16, 0));
        _banner.CustomMinimumSize = new Vector2(0, 44);
        _bannerRow = Ui.HBox(0);
        _bannerRow.MouseFilter = MouseFilterEnum.Ignore;
        _bannerRow.Alignment = BoxContainer.AlignmentMode.Center;
        _banner.AddChild(_bannerRow);
        AddChild(_banner);

        _tip = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false, Name = "PlacementInfo" };
        _tip.AddThemeStyleboxOverride("panel", UiStyles.Box(new Color(UiTokens.Popup, 0.97f), UiTokens.LineStrong, 1, UiTokens.RadiusCard, 14, 12).WithShadow(12, 8));
        _tipCol = Ui.VBox(6);
        _tipCol.MouseFilter = MouseFilterEnum.Ignore;
        _tip.AddChild(_tipCol);
        AddChild(_tip);
    }

    /// <summary>True while the info card is shown (tests).</summary>
    public bool TooltipShown => _tip.Visible;

    /// <summary>Lower edge of what is taken at the top left: the top bar, plus the info card while a tool is active. It
    /// stays reserved while the card is hidden for a moment (cursor over the HUD), so nothing below it jumps.</summary>
    public float TopLeftBottom => _tool.Mode == ToolMode.None || _tipVersion < 0
        ? UiTokens.TopBarHeight
        : UiTokens.TopBarHeight + 16 + _tip.Size.Y;

    /// <summary>Text of the mode banner title (tests).</summary>
    public string BannerTitle { get; private set; } = "";

    public void UpdateFrame()
    {
        UpdateBanner();
        UpdateTip();
        UpdateBadges();
    }

    // ---------------------------------------------------------------- banner

    private void UpdateBanner()
    {
        var mode = _tool.Mode;
        if (mode == ToolMode.None)
        {
            _banner.Visible = false;
            _bannerKey = "";
            return;
        }
        var key = $"{mode}:{_tool.BuildingId}:{_tool.PlantCrop}:{_tool.RoadSurface}";
        if (key != _bannerKey)
        {
            _bannerKey = key;
            BuildBanner();
        }
        _banner.Visible = true;
        _banner.ResetSize();
        var size = _banner.GetCombinedMinimumSize();
        _banner.Size = size;
        _banner.Position = new Vector2(Mathf.Round((Size.X - size.X) / 2), UiTokens.TopBarHeight + 16);
    }

    private void BuildBanner()
    {
        foreach (var c in _bannerRow.GetChildren())
        {
            _bannerRow.RemoveChild(c);
            c.QueueFree();
        }
        var sim = _sim();
        var def = _tool.BuildingId is { } id ? sim.Content.FindBuilding(id) : null;
        string title;
        Control icon;
        var controls = new List<(string Key, string Text)>();
        switch (_tool.Mode)
        {
            case ToolMode.Building when def is not null:
            {
                title = "Placing " + def.Name;
                var good = def.Recipe?.Outputs.FirstOrDefault()?.Resource
                    ?? (def.Harvest?.Crop is { } crop ? sim.Content.FindCrop(crop)?.Resource : null);
                icon = good is not null && UiIcons.HasGoods(good) ? Ui.Goods(good, 24) : Ui.Icon(BuildCatalog.CategoryIcon(def.Category), 22, UiTokens.Text2);
                controls.Add(("Click", "place"));
                if (def.IsResidence) controls.Add(("Drag", "fill an area"));
                else if (def.Category == BuildingCategory.Military && def.Footprint is { Width: 1, Height: 1 } && def.Defense is not null && !def.TrainsUnits)
                    controls.Add(("Drag", "build a line"));
                controls.Add(("R", "rotate"));
                break;
            }
            case ToolMode.FoundSettlement:
                title = "Founding a settlement";
                icon = Ui.Icon("anchor", 22, UiTokens.Text2);
                controls.Add(("Click", "found here"));
                controls.Add(("R", "other water side"));
                break;
            case ToolMode.Road:
                title = "Building " + (RoadTypes.Definition(sim.Content.Balance, _tool.RoadSurface)?.Name ?? "Road");
                icon = Ui.Icon("road", 22, UiTokens.Text2);
                controls.Add(("Drag", "draw a path"));
                break;
            case ToolMode.Quay:
                title = "Building a quay";
                icon = Ui.Icon("quay", 22, UiTokens.Text2);
                controls.Add(("Drag", "draw along the shore"));
                break;
            case ToolMode.Demolish:
                title = "Demolishing";
                icon = Ui.Icon("demolish", 22, UiTokens.Text2);
                controls.Add(("Click", "remove"));
                controls.Add(("Drag", "clear an area"));
                break;
            case ToolMode.Plant:
            {
                var crop = _tool.PlantCrop is { } c ? sim.Content.FindCrop(c) : null;
                title = crop is null ? "Planting trees" : $"Planting {GameText.ResourceName(sim, crop.Resource)} fields";
                var good = crop?.Resource ?? "wood";
                icon = UiIcons.HasGoods(good) ? Ui.Goods(good, 24) : Ui.Icon("build", 22, UiTokens.Text2);
                controls.Add(("Click", "plant"));
                controls.Add(("Drag", "fill an area"));
                break;
            }
            default:
                title = "Building";
                icon = Ui.Icon("build", 22, UiTokens.Text2);
                break;
        }
        controls.Add(("Esc", "or right click to stop"));
        BannerTitle = title;
        icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _bannerRow.AddChild(icon);
        _bannerRow.AddChild(Ui.Gap(8));
        var t = Label(title, UiFonts.Bold, 15, UiTokens.Text);
        _bannerRow.AddChild(t);
        _bannerRow.AddChild(Ui.Gap(32));
        for (var i = 0; i < controls.Count; i++)
        {
            if (i > 0) _bannerRow.AddChild(Ui.Gap(20));
            var cap = new Keycap(controls[i].Key) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
            _bannerRow.AddChild(cap);
            _bannerRow.AddChild(Ui.Gap(8));
            _bannerRow.AddChild(Label(controls[i].Text, UiFonts.Regular, 13, UiTokens.Text2));
        }
        _bannerRow.AddChild(Ui.Gap(4));
    }

    // ---------------------------------------------------------------- info card

    private void UpdateTip()
    {
        if (!_tool.TooltipVisible || _tool.Tip.Title.Length == 0)
        {
            _tip.Visible = false;
            return;
        }
        if (_tool.TipVersion != _tipVersion)
        {
            _tipVersion = _tool.TipVersion;
            BuildTip(_tool.Tip);
        }
        _tip.Visible = true;
        _tip.Size = new Vector2(TipWidth, 0);
        _tip.ResetSize();
        var size = new Vector2(TipWidth, _tip.GetCombinedMinimumSize().Y);
        _tip.Size = size;
        // Always the same free corner: next to the cursor it hid the building site.
        _tip.Position = new Vector2(UiTokens.PopupEdge, UiTokens.TopBarHeight + 16);
    }

    private void BuildTip(PlacementTip tip)
    {
        foreach (var c in _tipCol.GetChildren())
        {
            _tipCol.RemoveChild(c);
            c.QueueFree();
        }
        var head = Ui.HBox(8);
        head.MouseFilter = MouseFilterEnum.Ignore;
        var title = Label(tip.Title, UiFonts.Bold, 15, UiTokens.Text);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        title.Ellipsis = true;
        title.MouseFilter = MouseFilterEnum.Ignore;
        head.AddChild(title);
        if (tip.Status.Length > 0) head.AddChild(new Pill(tip.Status, tip.StatusTone));
        _tipCol.AddChild(head);
        if (tip.Reason is { Length: > 0 } reason)
        {
            var r = Label(reason, UiFonts.SemiBold, 13, ToneColor(tip.ReasonTone));
            r.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            r.CustomMinimumSize = new Vector2(TipWidth - 28, 0);
            _tipCol.AddChild(r);
        }
        if (tip.HasCost && (tip.Coins > 0 || tip.Goods.Count > 0))
        {
            var cost = Ui.HBox(4);
            cost.MouseFilter = MouseFilterEnum.Ignore;
            if (tip.Coins > 0) AddCost(cost, "coins", tip.Coins, tip.CoinsMissing);
            foreach (var (res, amount, missing) in tip.Goods) AddCost(cost, res, amount, missing);
            _tipCol.AddChild(Ui.Gap(0, 2));
            _tipCol.AddChild(cost);
        }
        if (tip.Rows.Count > 0)
        {
            _tipCol.AddChild(Ui.Gap(0, 2));
            foreach (var (label, value, tone) in tip.Rows)
            {
                var row = Ui.HBox(8);
                row.MouseFilter = MouseFilterEnum.Ignore;
                var l = Label(label, UiFonts.Regular, 13, UiTokens.Text2);
                l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                l.Ellipsis = true;
                l.MouseFilter = MouseFilterEnum.Ignore;
                row.AddChild(l);
                var v = Label(value, UiFonts.SemiBoldTabular, 13, tone == Tone.Neutral ? UiTokens.Text : ToneColor(tone));
                v.HorizontalAlignment = HorizontalAlignment.Right;
                row.AddChild(v);
                _tipCol.AddChild(row);
            }
        }
        if (tip.Notes.Count > 0)
        {
            _tipCol.AddChild(Ui.Gap(0, 2));
            foreach (var note in tip.Notes)
            {
                var n = Label(note, UiFonts.Regular, 12, UiTokens.Text3);
                n.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                n.CustomMinimumSize = new Vector2(TipWidth - 28, 0);
                _tipCol.AddChild(n);
            }
        }
    }

    private static void AddCost(HBoxContainer row, string resource, int amount, bool missing)
    {
        row.AddChild(Ui.Goods(resource, 18));
        var l = Label(amount.ToString(CultureInfo.InvariantCulture), missing ? UiFonts.BoldTabular : UiFonts.SemiBoldTabular, 13, missing ? UiTokens.DangerText : UiTokens.Text);
        row.AddChild(l);
        row.AddChild(Ui.Gap(10));
    }

    private static Color ToneColor(Tone tone) => tone switch
    {
        Tone.Success => UiTokens.Success,
        Tone.Warning => UiTokens.Warning,
        Tone.Danger => UiTokens.DangerText,
        _ => UiTokens.Text2,
    };

    private static KitLabel Label(string text, Font font, int size, Color color)
    {
        var l = new KitLabel { Text = text, MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
        l.AddThemeFontOverride("font", font);
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    // ---------------------------------------------------------------- producer badges

    private void UpdateBadges()
    {
        var badges = _tool.Mode == ToolMode.Building ? _tool.Badges : [];
        var cam = _camera.Camera;
        var shown = 0;
        foreach (var b in badges)
        {
            if (cam.IsPositionBehind(b.World)) continue;
            var screen = cam.UnprojectPosition(b.World);
            if (screen.X < -40 || screen.Y < -40 || screen.X > Size.X + 40 || screen.Y > Size.Y + 40) continue;
            var badge = Badge(shown++, b);
            badge.Position = (screen - badge.Size / 2).Round();
        }
        for (var i = shown; i < _badges.Count; i++) _badges[i].Visible = false;
    }

    private PanelContainer Badge(int index, BuildTool.SupplierBadge b)
    {
        PanelContainer badge;
        if (index < _badges.Count) badge = _badges[index];
        else
        {
            badge = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(44, 28) };
            var row = Ui.HBox(0);
            row.MouseFilter = MouseFilterEnum.Ignore;
            row.Alignment = BoxContainer.AlignmentMode.Center;
            badge.AddChild(row);
            AddChild(badge);
            MoveChild(badge, 0);
            _badges.Add(badge);
        }
        var key = $"{b.Resource}:{b.InReach}";
        if ((string?)badge.GetMeta("key", "").AsString() != key)
        {
            badge.SetMeta("key", key);
            badge.AddThemeStyleboxOverride("panel", UiStyles.Box(new Color(UiTokens.Surface, 0.95f), b.InReach ? UiTokens.Success : UiTokens.Line, 1, 14, 6, 4));
            var row = (HBoxContainer)badge.GetChild(0);
            foreach (var c in row.GetChildren())
            {
                row.RemoveChild(c);
                c.QueueFree();
            }
            row.AddChild(Ui.Goods(b.Resource, 20));
            row.AddChild(Ui.Icon(b.InReach ? "plus" : "close", 14, b.InReach ? UiTokens.Success : UiTokens.Text3));
            badge.TooltipText = "";
        }
        badge.Visible = true;
        badge.Size = badge.GetCombinedMinimumSize();
        return badge;
    }
}
