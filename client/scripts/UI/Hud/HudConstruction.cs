using Godot;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Construction part of the HUD (H01 to H03, DD-086): the <see cref="BuildDock"/> (Build, Road T, Quay K,
/// Bridge B, Demolish X), the <see cref="UI.BuildPanel"/> above it and the <see cref="PlacementOverlay"/> (mode
/// banner, cursor tooltip, producer badges). Rules: a card click starts placement and the tool stays active; an
/// unpinned panel closes after a placement, a pinned one (P) stays. Esc first cancels the tool, a second Esc
/// closes the panel only when it is not pinned. Test hooks: <see cref="ConstructionTabs"/>,
/// <see cref="InspectConstructionTab"/>, <see cref="ShowConstructionTab"/>.</summary>
public sealed partial class Hud
{
    private BuildPanel _buildPanel = null!;
    private BuildDock _dock = null!;
    private PlacementOverlay _placement = null!;
    private KitButton _roadButton = null!, _quayButton = null!, _bridgeButton = null!, _demolishButton = null!;
    private BuildingCategory _category = BuildingCategory.Production;

    internal BuildTool Tool => _tool;

    /// <summary>The H02 build panel.</summary>
    public BuildPanel Construction => _buildPanel;

    /// <summary>H03 mode banner, cursor tooltip and producer badges.</summary>
    public PlacementOverlay Placement => _placement;

    /// <summary>True while the build panel is open.</summary>
    public bool BuildMenuOpen => _buildPanel.Visible;

    /// <summary>Opens or closes the build panel (Build in the dock). An explicit toggle closes a pinned panel too.</summary>
    public void ToggleBuildMenu() => SetBuildMenu(!_buildPanel.Visible);

    internal void SetBuildMenu(bool open)
    {
        _buildPanel.Visible = open && !_driver.IsSpectator;
        if (!_buildPanel.Visible) _buildPanel.CloseSearch();
        _dock.Build.SetPressedNoSignal(_buildPanel.Visible);
    }

    private Control BuildConstructionMenu()
    {
        // Build dock (H01): Build opens the panel above it, the four tools sit next to it.
        _dock = new BuildDock();
        AddChild(_dock);
        _dock.Build.Pressed += ToggleBuildMenu;
        _roadButton = _dock.AddTool("road", "Road", "T", "Click or drag an L-shaped path. Buildings need a road to a warehouse.", () => Toggle(ToolMode.Road, _tool.SelectRoad));
        _quayButton = _dock.AddTool("quay", "Quay", "K", "Works like a road on the shore. The only path allowed on the coast.", () => Toggle(ToolMode.Quay, _tool.SelectQuay));
        _bridgeButton = _dock.AddTool("bridge", "Bridge", "B", $"A wooden bridge across a river. Works like a road. Cost per tile: {GameText.Cost(Sim, Sim.Content.Balance.BridgeCost)}.", () => Toggle(ToolMode.Bridge, _tool.SelectBridge));
        _demolishButton = _dock.AddTool("demolish", "Demolish", "X", "Removes buildings, roads, trees and fields in your territory. Del works too.", () => Toggle(ToolMode.Demolish, _tool.SelectDemolish));

        _buildPanel = new BuildPanel(this);
        AddChild(_buildPanel);
        _buildPanel.EntryActivated += OnEntryActivated;
        _buildPanel.CloseRequested += () => SetBuildMenu(false);
        _tool.Placed += () =>
        {
            if (!_buildPanel.Pinned) SetBuildMenu(false);
        };
        return _buildPanel;
    }

    /// <summary>Esc layering of the construction views (called once from <see cref="Initialize"/>).</summary>
    private void RegisterBuildEscape()
    {
        Escape.Register(EscLayer.Tooltip, () => _buildPanel.TooltipOpen, _buildPanel.CloseTooltip);
        Escape.Register(EscLayer.Popup, () => _buildPanel.Searching, _buildPanel.CloseSearch);
        Escape.Register(EscLayer.Popup, () => _buildPanel.Visible && !_buildPanel.Pinned && _tool.Mode == ToolMode.None, () => SetBuildMenu(false));
    }

    private void OnEntryActivated(BuildEntry e)
    {
        switch (e.Kind)
        {
            case BuildEntryKind.Building:
                var id = e.Def!.Id;
                if (_tool.BuildingId == id && _tool.Mode is ToolMode.Building or ToolMode.FoundSettlement) _tool.Cancel();
                else _tool.SelectBuilding(id);
                break;
            case BuildEntryKind.Tree:
            case BuildEntryKind.Field:
                if (_tool.Mode == ToolMode.Plant && _tool.PlantCrop == e.CropId) _tool.Cancel();
                else _tool.SelectPlant(e.CropId);
                break;
            case BuildEntryKind.Surface:
                if (_tool.Mode == ToolMode.Road && _tool.RoadSurface == e.Surface) _tool.Cancel();
                else _tool.SelectRoad(e.Surface);
                break;
        }
    }

    private void Toggle(ToolMode mode, Action select)
    {
        if (_tool.Mode == mode && (mode != ToolMode.Road || _tool.RoadSurface == RoadKind.Road)) _tool.Cancel();
        else select();
    }

    private void SelectCategory(BuildingCategory category)
    {
        _category = category;
        _buildPanel.ShowCategory(category);
    }

    /// <summary>Test hook (scenario test): shows a construction tab and returns the width the panel needs (tab row
    /// and buttons) and the card labels in order.</summary>
    public (float MinWidth, IReadOnlyList<string> Items) InspectConstructionTab(BuildingCategory category)
    {
        SelectCategory(category);
        return (_buildPanel.MinimumWidth, _buildPanel.CardNames);
    }

    public IReadOnlyList<BuildingCategory> ConstructionTabs => _buildPanel.Categories;

    public void ShowConstructionTab(BuildingCategory category) => SelectCategory(category);

    /// <summary>Card costs, missing materials and locks (HUD refresh).</summary>
    private void UpdateUnlocks() => _buildPanel.Refresh();

    private void SyncToolButtons()
    {
        _roadButton.SetPressedNoSignal(_tool.Mode == ToolMode.Road && _tool.RoadSurface == RoadKind.Road);
        _quayButton.SetPressedNoSignal(_tool.Mode == ToolMode.Quay);
        _bridgeButton.SetPressedNoSignal(_tool.Mode == ToolMode.Bridge);
        _demolishButton.SetPressedNoSignal(_tool.Mode == ToolMode.Demolish);
        _buildPanel.SyncPlacing();
    }

    /// <summary>Creates the H03 placement overlay (banner, cursor tooltip, badges).</summary>
    private void BuildTooltip()
    {
        _placement = new PlacementOverlay(_tool, _camera, () => Sim, () => _buildPanel.Visible ? _buildPanel.GetGlobalRect() : null);
        AddChild(_placement);
        // Badges and the cursor tooltip belong to the world layer: panels, dock and windows draw over them.
        MoveChild(_placement, 0);
    }

    private void UpdateTooltip() => _placement.UpdateFrame();
}
