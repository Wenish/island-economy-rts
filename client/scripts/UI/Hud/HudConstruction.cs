using System.Text;
using Godot;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Build menu of the HUD (kept from the old HUD until WP-4b rebuilds it as the 1000 x 212 build panel):
/// categories, building and planting entries with unlock state, road surfaces. Opened with Build in the
/// <see cref="BuildDock"/>, which also holds the Road, Quay, Bridge and Demolish tools. Test hooks:
/// <see cref="ConstructionTabs"/>, <see cref="InspectConstructionTab"/>, <see cref="ShowConstructionTab"/>.</summary>
public sealed partial class Hud
{
    /// <summary>Every entry of the construction grid (buildings, trees, fields) has this fixed size, so the menu
    /// never grows wider than <see cref="ItemColumns"/> slots, whatever the names and costs.</summary>
    private static readonly Vector2 ItemSize = new(140, 56);
    private const int ItemColumns = 2;
    private const float MenuWidth = 2 * 140 + 4 + 16 + 20;

    private static readonly BuildingCategory[] CategoryOrder =
        [BuildingCategory.Infrastructure, BuildingCategory.Residence, BuildingCategory.Production, BuildingCategory.Public, BuildingCategory.Storage, BuildingCategory.Maritime, BuildingCategory.Military];

    private GridContainer _items = null!;
    private Button _roadButton = null!, _quayButton = null!, _bridgeButton = null!, _demolishButton = null!;
    private readonly List<(string? Crop, Button Button)> _plantButtons = new();
    private readonly Dictionary<RoadKind, Button> _surfaceButtons = new();
    private readonly Dictionary<BuildingCategory, Button> _categoryButtons = new();
    private readonly Dictionary<string, Button> _buildingButtons = new(StringComparer.Ordinal);
    private BuildingCategory _category = BuildingCategory.Infrastructure;

    private PanelContainer _menuPanel = null!;
    private BuildDock _dock = null!;

    /// <summary>Height of the build menu above the dock.</summary>
    private const float MenuHeight = 520;

    /// <summary>True while the build menu is open.</summary>
    public bool BuildMenuOpen => _menuPanel.Visible;

    /// <summary>Opens or closes the build menu (Build in the dock).</summary>
    public void ToggleBuildMenu() => SetBuildMenu(!_menuPanel.Visible);

    private void SetBuildMenu(bool open)
    {
        _menuPanel.Visible = open && !_driver.IsSpectator;
        _dock.Build.SetPressedNoSignal(_menuPanel.Visible);
    }

    private PanelContainer BuildConstructionMenu()
    {
        // Build dock (H01): Build opens the menu above it, the four tools sit next to it.
        _dock = new BuildDock();
        AddChild(_dock);
        _dock.Build.Pressed += ToggleBuildMenu;
        _roadButton = _dock.AddTool("road", "Road", "T", "Click or drag an L-shaped path. Buildings need a road to a warehouse.", () => Toggle(ToolMode.Road, _tool.SelectRoad));
        _quayButton = _dock.AddTool("quay", "Quay", "K", "Works like a road on the beach. The only path allowed on the coast.", () => Toggle(ToolMode.Quay, _tool.SelectQuay));
        _bridgeButton = _dock.AddTool("bridge", "Bridge", "B", $"A wooden bridge across a river. Works like a road. Cost per tile: {GameText.Cost(Sim, Sim.Content.Balance.BridgeCost)}.", () => Toggle(ToolMode.Bridge, _tool.SelectBridge));
        _demolishButton = _dock.AddTool("demolish", "Demolish", "X", "Removes buildings, roads, trees and fields in your territory. Del works too.", () => Toggle(ToolMode.Demolish, _tool.SelectDemolish));

        // Temporary build menu (WP-4b replaces it with the build panel): centred above the dock, closed by default.
        var panel = new PanelContainer { Visible = false };
        panel.AnchorLeft = panel.AnchorRight = 0.5f;
        panel.AnchorTop = panel.AnchorBottom = 1;
        panel.OffsetLeft = -MenuWidth / 2;
        panel.OffsetRight = MenuWidth / 2;
        panel.OffsetBottom = -(64 + 16 + 8);
        panel.OffsetTop = panel.OffsetBottom - MenuHeight;
        panel.GrowHorizontal = GrowDirection.Both;
        panel.GrowVertical = GrowDirection.Begin;
        AddChild(panel);
        _menuPanel = panel;
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 6);
        panel.AddChild(col);

        // DD-058: paved road and plazas, drawn with the road tool.
        var surfaces = new HBoxContainer();
        surfaces.AddThemeConstantOverride("separation", 4);
        col.AddChild(surfaces);
        foreach (var kind in new[] { RoadKind.Paved, RoadKind.Plaza1, RoadKind.Plaza2, RoadKind.Plaza3 })
        {
            if (Simulation.World.RoadTypes.Definition(Sim.Content.Balance, kind) is not { } def) continue;
            var k = kind;
            var unlock = def.Unlock is { } u ? $"\nNeeds {u.MinResidents} {Sim.Content.FindTier(u.TierId)?.Name ?? u.TierId}" : "";
            var speed = def.SpeedFactor.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            var b = ToolButton(kind == RoadKind.Paved ? "Paved" : def.Name,
                $"{def.Name}: carts and carriers move {speed}x faster on it. Draw over existing roads to pave them. " +
                $"Cost per tile: {GameText.Cost(Sim, def.Cost)}{unlock}",
                () => { if (_tool.Mode == ToolMode.Road && _tool.RoadSurface == k) _tool.Cancel(); else _tool.SelectRoad(k); });
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            surfaces.AddChild(b);
            _surfaceButtons[kind] = b;
        }
        col.AddChild(new HSeparator());
        col.AddChild(UiTheme.Label("Buildings", 12, Palette.UiTextDim));
        var cats = new GridContainer { Columns = 3 };
        cats.AddThemeConstantOverride("h_separation", 4);
        cats.AddThemeConstantOverride("v_separation", 4);
        col.AddChild(cats);
        var catGroup = new ButtonGroup();
        foreach (var cat in CategoryOrder)
        {
            if (!Sim.Content.Buildings.Any(b => b.Category == cat && b.FactionOnly is null && (b.Placeable || b.IsSettlementCore))) continue;
            var b = new Button { Text = CategoryName(cat), ToggleMode = true, ButtonGroup = catGroup, FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var c = cat;
            b.Pressed += () => SelectCategory(c);
            cats.AddChild(b);
            _categoryButtons[cat] = b;
        }
        col.AddChild(new HSeparator());

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        col.AddChild(scroll);
        _items = new GridContainer { Columns = ItemColumns };
        _items.AddThemeConstantOverride("h_separation", 4);
        _items.AddThemeConstantOverride("v_separation", 4);
        scroll.AddChild(_items);
        return panel;
    }

    private Button ToolButton(string text, string tooltip, Action onPressed)
    {
        var b = new Button { Text = text, ToggleMode = true, TooltipText = tooltip, FocusMode = FocusModeEnum.None };
        b.Pressed += onPressed;
        return b;
    }

    private void TogglePlant(string? crop)
    {
        if (_tool.Mode == ToolMode.Plant && _tool.PlantCrop == crop) _tool.Cancel();
        else _tool.SelectPlant(crop);
    }

    private void Toggle(ToolMode mode, Action select)
    {
        if (_tool.Mode == mode) _tool.Cancel();
        else select();
    }

    private static string CategoryName(BuildingCategory c) => c switch
    {
        BuildingCategory.Infrastructure => "Infrastructure",
        BuildingCategory.Residence => "Residences",
        BuildingCategory.Production => "Production",
        BuildingCategory.Public => "Public",
        BuildingCategory.Storage => "Storage",
        BuildingCategory.Maritime => "Maritime",
        BuildingCategory.Military => "Military",
        _ => c.ToString(),
    };

    private void SelectCategory(BuildingCategory category)
    {
        _category = category;
        if (_categoryButtons.TryGetValue(category, out var cb)) cb.ButtonPressed = true;
        foreach (var child in _items.GetChildren())
        {
            _items.RemoveChild(child); // detach now so the menu's minimum size reflects the new tab immediately
            child.QueueFree();
        }
        _buildingButtons.Clear();
        _plantButtons.Clear();
        var shownCrops = new HashSet<string>(StringComparer.Ordinal);
        var treeShown = false;
        foreach (var def in Sim.Content.Buildings)
        {
            // DD-076: the player watchtower defends land too, so the Military tab lists it as well.
            var alsoMilitary = category == BuildingCategory.Military && def.Id == Sim.Content.Military?.TowerBuildingId;
            if ((def.Category != category && !alsoMilitary) || def.FactionOnly is not null || !(def.Placeable || def.IsSettlementCore)) continue;
            if (_buildingButtons.ContainsKey(def.Id)) continue;
            var b = ItemButton($"{def.Name}\n{ShortCost(def.BuildCost)}", BuildingTooltip(def));
            var id = def.Id;
            b.Pressed += () =>
            {
                if (_tool.BuildingId == id && _tool.Mode is ToolMode.Building or ToolMode.FoundSettlement) _tool.Cancel();
                else _tool.SelectBuilding(id);
            };
            _items.AddChild(b);
            _buildingButtons[id] = b;
            // DD-011: the planting tool sits right next to the building that harvests it.
            if (def.Harvest is { Target: HarvestTarget.Tree } && !treeShown)
            {
                AddPlantButton(null);
                treeShown = true;
            }
            else if (def.Harvest is { Target: HarvestTarget.Field, Crop: { } crop } && shownCrops.Add(crop))
                AddPlantButton(crop);
        }
        if (category == BuildingCategory.Production)
        {
            // Crops or trees no building harvests yet still get a tool (data-driven content).
            if (!treeShown) AddPlantButton(null);
            foreach (var crop in Sim.Content.Crops)
                if (shownCrops.Add(crop.Id)) AddPlantButton(crop.Id);
        }
        SyncToolButtons();
        UpdateUnlocks();
    }

    /// <summary>Test hook (scenario test): shows a construction tab and returns the bottom bar's minimum width
    /// and the labels of its grid entries in order.</summary>
    public (float MinWidth, IReadOnlyList<string> Items) InspectConstructionTab(BuildingCategory category)
    {
        SelectCategory(category);
        var items = _items.GetChildren().OfType<Button>().Select(b => b.Text.Split('\n')[0]).ToList();
        return (Math.Max(_menuPanel.GetCombinedMinimumSize().X, _bottom.GetCombinedMinimumSize().X), items);
    }

    public IReadOnlyList<BuildingCategory> ConstructionTabs => _categoryButtons.Keys.ToList();

    public void ShowConstructionTab(BuildingCategory category) => SelectCategory(category);

    /// <summary>One construction grid entry with the shared fixed size; long names are cut with an ellipsis.</summary>
    private static Button ItemButton(string text, string tooltip)
    {
        var b = new Button
        {
            Text = text,
            ToggleMode = true,
            FocusMode = FocusModeEnum.None,
            TooltipText = tooltip,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            CustomMinimumSize = ItemSize,
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
        };
        b.AddThemeFontSizeOverride("font_size", 12);
        return b;
    }

    private void AddPlantButton(string? cropId)
    {
        Button button;
        if (cropId is null)
        {
            var cost = GameText.Cost(Sim, Sim.Content.Balance.TreePlantCost);
            button = ItemButton($"Tree\n{cost} each",
                $"Plant trees on free land: click or drag an area ({cost} per tree). Grown after {Sim.Content.Balance.TreeGrowthSeconds:0} s. Felled trees regrow.");
        }
        else
        {
            var crop = Sim.Content.FindCrop(cropId);
            if (crop is null) return;
            var name = GameText.ResourceName(Sim, crop.Resource);
            button = ItemButton($"{name} Field\n{GameText.Cost(Sim, crop.PlantCost)} each",
                $"Plant {name.ToLowerInvariant()} fields on grass: click or drag an area ({GameText.Cost(Sim, crop.PlantCost)} per field). " +
                $"Ripe after {crop.GrowthSeconds:0} s ({Sim.Content.Balance.BrownSoilGrowthFactor:0.#}x longer on brown soil), regrows after harvest. " +
                $"Needs island fertility: {Sim.Content.FindFertility(crop.Fertility)?.Name ?? crop.Fertility}.");
        }
        button.Pressed += () => TogglePlant(cropId);
        _items.AddChild(button);
        _plantButtons.Add((cropId, button));
    }

    private string ShortCost(CostDefinition cost)
    {
        _sb.Clear();
        if (cost.Coins > 0) _sb.Append(cost.Coins).Append('c');
        foreach (var g in cost.Goods)
        {
            if (_sb.Length > 0) _sb.Append(cost.Goods.Count >= 3 && g == cost.Goods[1] ? '\n' : ' ');
            _sb.Append(g.Amount).Append(' ').Append(GameText.ResourceName(Sim, g.Resource));
        }
        return _sb.ToString();
    }

    private string BuildingTooltip(BuildingDefinition def)
    {
        var sb = new StringBuilder();
        sb.Append(def.Name);
        if (def.Description.Length > 0) sb.Append('\n').Append(def.Description);
        sb.Append("\nSize: ").Append(def.Footprint.Width).Append('x').Append(def.Footprint.Height).Append(" tiles");
        sb.Append("\nCost: ").Append(GameText.Cost(Sim, def.BuildCost));
        if (def.UpkeepPerMinute > 0) sb.Append("\nUpkeep: ").Append(def.UpkeepPerMinute.ToString("0.#")).Append(" coins/min");
        if (def.Recipe is { } r)
        {
            sb.Append("\nProduces: ");
            sb.Append(string.Join(", ", r.Outputs.Select(o => $"{o.Amount} {GameText.ResourceName(Sim, o.Resource)}")));
            if (r.Inputs.Count > 0) sb.Append(" from ").Append(string.Join(", ", r.Inputs.Select(i => $"{i.Amount} {GameText.ResourceName(Sim, i.Resource)}")));
            sb.Append(" every ").Append(r.CycleSeconds.ToString("0.#")).Append(" s");
        }
        if (def.Mining != null)
            sb.Append("\nBuild on surveyed iron rock. Connect the blue entrance tile for cart pickup.");
        if (def.QuarrySlots > 0)
            sb.Append("\nMountain edge, ").Append(def.QuarrySlots).Append(" workplaces. Leave the blue entrance open.");
        if (def.QuarryRange > 0)
            sb.Append("\nNeeds a quarry within ").Append(def.QuarryRange).Append(" walking tiles. Carts collect bricks here.");
        if (def.FetchRadius > 0 && def.Recipe is { } fetch)
            sb.Append("\nA carrier fetches ").Append(string.Join(", ", fetch.Inputs.Select(i => GameText.ResourceName(Sim, i.Resource))))
                .Append(" from producers within ").Append(def.FetchRadius).Append(" tiles (else from a marketplace in reach).");
        else if (!def.RequiresRoad && def.Recipe is { Outputs.Count: > 0 } && !def.IsMountainSite)
            sb.Append("\nNo road needed: processors in reach send carriers.");
        if (def.RequiredFertility is { } f) sb.Append("\nNeeds island fertility: ").Append(Sim.Content.FindFertility(f)?.Name ?? f);
        if (def.NaturalResource is { } nr) sb.Append("\nFull output with ").Append(nr.MinTiles).Append(" ").Append(Sim.Content.FindNaturalResource(nr.Resource)?.Name ?? nr.Resource).Append(" tiles within ").Append(nr.Radius).Append(" tiles. Overlaps share yield.");
        if (def.Harvest is { } hv)
            sb.Append(hv.Target == HarvestTarget.Tree
                    ? "\nA forester fells grown trees within "
                    : "\nA farmer harvests ripe " + (hv.Crop is { } c && Sim.Content.FindCrop(c) is { } crop ? GameText.ResourceName(Sim, crop.Resource).ToLowerInvariant() : "") + " fields within ")
                .Append(hv.Radius).Append(" tiles. ")
                .Append(hv.Target == HarvestTarget.Tree ? "Felled trees regrow. Plant more with the Tree tool." : "Plant fields with the Field tool. They regrow after harvest.");
        sb.Append(def.RequiresCoast ? "\nOn the coast: must touch water, may cover beach" : "\nNot on beach (reserved for coastal buildings)");
        if (def.RequiresLandAccess) sb.Append("\nNeeds grass or forest next to it for a normal road (no beach corners)");
        if (def.RequiresRiver) sb.Append("\nMust sit half on a straight river");
        if (def.RequiresRoad) sb.Append("\nNeeds a road connection to a warehouse");
        if (def.Unlock is { } u) sb.Append("\nUnlocks at ").Append(u.MinResidents).Append(' ').Append(Sim.Content.FindTier(u.TierId)?.Name ?? u.TierId).Append(" residents");
        if (def.IsSettlementCore) sb.Append("\nFounds a settlement from your ship (select the ship first)");
        // DD-071 military buildings.
        if (def.Defense is { } defense && def.FactionOnly is null) sb.Append("\nHealth: ").Append(defense.MaxHealth);
        if (def.TrainsUnits)
            sb.Append("\nTrains land units: up to ").Append(def.UnitsPerOrder).Append(" per order, ")
                .Append(def.TrainSecondsPerUnit.ToString("0")).Append(" s per unit (weapons from the island storage)");
        if (def.Heals) sb.Append("\nWounded units heal inside");
        if (def.Gate) sb.Append("\nLets your and allied units pass, blocks enemies. Can be closed for everyone");
        if (def.Category == BuildingCategory.Military && def.Footprint is { Width: 1, Height: 1 } && def.Defense is not null)
            sb.Append("\nDrag to build a line (like roads)");
        return sb.ToString();
    }


    /// <summary>Unlock state per building button across the player's islands: locked buttons are dimmed and the
    /// tooltip says how many residents are missing. Still clickable: the preview shows the reason in red.</summary>
    private void UpdateUnlocks()
    {
        foreach (var (id, button) in _buildingButtons)
        {
            var def = Sim.Content.FindBuilding(id);
            if (def is null) continue;
            if (SpecialBuildingLock(def) is { } special)
            {
                var (lockText, lockTip) = special;
                var label = lockText is null ? $"{def.Name}\n{ShortCost(def.BuildCost)}" : $"{def.Name}\n{lockText}";
                if (button.Text != label) button.Text = label;
                button.Modulate = lockText is null ? Colors.White : new Color(1, 1, 1, 0.55f);
                var specialTip = BuildingTooltip(def) + lockTip;
                if (button.TooltipText != specialTip) button.TooltipText = specialTip;
                continue;
            }
            if (def.Unlock is not { } u) continue;
            var have = ConstructionRules.PlayerResidentsAtOrAbove(Sim, _driver.LocalPlayerId, u.TierId);
            var locked = have < u.MinResidents;
            var tierName = Sim.Content.FindTier(u.TierId)?.Name ?? u.TierId;
            var text = locked ? $"{def.Name}\n{have}/{u.MinResidents} {tierName}" : $"{def.Name}\n{ShortCost(def.BuildCost)}";
            if (button.Text != text) button.Text = text;
            button.Modulate = locked ? new Color(1, 1, 1, 0.55f) : Colors.White;
            var tip = BuildingTooltip(def) + (locked ? $"\nLOCKED: needs {u.MinResidents} {tierName} residents across all islands (you have {have})" : "");
            if (button.TooltipText != tip) button.TooltipText = tip;
        }
    }

    /// <summary>DD-063 button state of the monument (unlock progress) and once-per-player buildings that already exist:
    /// (null = available, else short locked text; tooltip suffix). Null when the normal resident unlock applies.</summary>
    private (string? Text, string Tip)? SpecialBuildingLock(BuildingDefinition def)
    {
        var playerId = _driver.LocalPlayerId;
        if (def.MaxPerPlayer > 0 && MonumentRules.CountForPlayer(Sim, playerId, def.Id) >= def.MaxPerPlayer)
            return ("Already built", $"\nLOCKED: only {def.MaxPerPlayer} per player");
        if (!Sim.State.Players.TryGetValue(playerId, out var player)) return null;
        if (def.RequiresTriumphCredit)
        {
            var owned = MonumentRules.CountForPlayer(Sim, playerId, def.Id);
            var credits = player.TriumphalArchCredits;
            return owned < credits
                ? (null, $"\nArches: {owned}/{credits}")
                : ($"{owned}/{credits} arches", $"\nLOCKED: Defeat an opponent to unlock ({owned}/{credits}). Conquer at least one of their settlements first.");
        }
        if (!def.RequiresMonumentUnlock) return null;
        if (player.MonumentUnlocked) return (null, "\nUnlocked");
        var rule = Sim.Content.Balance.MonumentUnlock;
        var tierName = Sim.Content.FindTier(rule.TierId)?.Name ?? rule.TierId;
        var happy = MonumentRules.HappyResidents(Sim, playerId);
        var minutesLeft = (int)Math.Ceiling(MonumentRules.SecondsUntilUnlock(Sim, player) / 60);
        return happy < rule.MinResidents
            ? ($"{happy}/{rule.MinResidents} happy", $"\nLOCKED: needs {rule.MinResidents} {tierName} (or higher) with happiness {rule.MinHappiness}+ for {rule.Seconds / 60:0} minutes (you have {happy})")
            : ($"{minutesLeft} min left", $"\nLOCKED: keep {rule.MinResidents} happy {tierName} for {minutesLeft} more minutes");
    }

    private void SyncToolButtons()
    {
        _roadButton.SetPressedNoSignal(_tool.Mode == ToolMode.Road && _tool.RoadSurface == RoadKind.Road);
        foreach (var (kind, b) in _surfaceButtons)
            b.SetPressedNoSignal(_tool.Mode == ToolMode.Road && _tool.RoadSurface == kind);
        _quayButton.SetPressedNoSignal(_tool.Mode == ToolMode.Quay);
        _bridgeButton.SetPressedNoSignal(_tool.Mode == ToolMode.Bridge);
        _demolishButton.SetPressedNoSignal(_tool.Mode == ToolMode.Demolish);
        foreach (var (crop, b) in _plantButtons)
            b.SetPressedNoSignal(_tool.Mode == ToolMode.Plant && _tool.PlantCrop == crop);
        foreach (var (id, b) in _buildingButtons)
            b.SetPressedNoSignal(_tool.Mode is ToolMode.Building or ToolMode.FoundSettlement && _tool.BuildingId == id);
    }
}
