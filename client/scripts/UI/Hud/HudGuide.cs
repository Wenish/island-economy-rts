using Godot;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.UI.Guide;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.UI.Panels;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Beginner guide part of the HUD (DD-118): its place next to the notifications, and the next control or
/// place that leads to a <see cref="GuideTarget"/>. The way follows what the player has open: Build button, tab, card.</summary>
public sealed partial class Hud
{
    /// <summary>Space the notifications need below the guide card, about two cards. With less they stand to its left.</summary>
    private const float NoticeSpace = 170;

    private ShipRenderer _ships = null!;
    private string _guideRevealed = "";

    /// <summary>Turns the building suggestions of the guide on or off (DD-130).</summary>
    internal void Suggest(GuideSites? sites)
    {
        _tool.Suggestions = sites is null ? null : new GuidePlan(() => Sim, Player, sites);
        _tool.SuggestFor = () => InHand(Guide.Target) || LeadsToRoad(Guide.Target) ? Place(Guide.Target) : CurrentSettlement();
        _tool.SuggestCount = () =>
        {
            // The card is only updated a few times a second, and the player may just have built what it asks for.
            Guide.Refresh();
            var target = Guide.Target;
            return target.Kind != GuideTargetKind.Build || !InHand(target) ? 0 : target.Count > 0 ? target.Count : GuideSites.HouseCount;
        };
        _tool.SuggestPlants = crop => InHand(Guide.Target) && Guide.Target.DefId == crop && Sim.State.Buildings.TryGetValue(Guide.Target.Entity, out var farm)
            ? Guide.Progress!.PlantTiles(farm) : [];
    }

    /// <summary>The tool does what the guide asks for right now.</summary>
    private bool InHand(GuideTarget target) => target.Kind switch
    {
        GuideTargetKind.Build => _tool.Mode == ToolMode.Building && _tool.BuildingId == target.DefId,
        GuideTargetKind.Road => _tool.Mode is ToolMode.Road or ToolMode.Quay,
        GuideTargetKind.Plant => _tool.Mode == ToolMode.Plant && _tool.PlantCrop == target.DefId,
        _ => false,
    };

    /// <summary>The guide asks for the road to a building like the one in hand.</summary>
    private bool LeadsToRoad(GuideTarget target) => target.Kind == GuideTargetKind.Road && _tool.Mode == ToolMode.Building
        && Sim.State.Buildings.TryGetValue(target.Entity, out var b) && b.DefId == _tool.BuildingId;

    /// <summary>Settlement a target belongs to.</summary>
    private SettlementState? Place(GuideTarget target) => target.Settlement != 0 ? Sim.State.Settlements.GetValueOrDefault(target.Settlement)
        : Sim.State.Settlements.Values.FirstOrDefault(s => s.OwnerId == Player);

    /// <summary>Guide card top right (narrow next to an open window), notifications below it.</summary>
    private void ArrangeGuide()
    {
        float top = UiTokens.TopBarHeight + 16, right = -16;
        var card = Guide.Card;
        if (card.Visible)
        {
            var bottom = _mapCluster.GlobalPosition.Y - 16;
            var wide = new Rect2(Size.X - 16 - GuideCard.Wide, top, GuideCard.Wide, card.Size.Y);
            card.Arrange(WindowCovers(wide) ? GuideCard.Narrow : GuideCard.Wide, bottom - top);
            if (bottom - (top + card.Size.Y + 8) >= NoticeSpace) top += card.Size.Y + 8;
            else right -= card.Size.X + 8;
        }
        if (Notifications.OffsetTop == top && Notifications.OffsetRight == right) return;
        Notifications.OffsetTop = top;
        Notifications.OffsetRight = right;
        Notifications.OffsetLeft = right - 340;
    }

    /// <summary>What the pointer marks right now, default for nothing.</summary>
    internal GuideSpot NextGuideSpot()
    {
        if (!Guide.Active || Guide.Card.Collapsed || !IsVisibleInTree() || LargeMap.Visible || _driver.Sim is null) return default;
        if (!_buildPanel.Visible) _guideRevealed = "";
        var spot = SuggestedSpot() ?? SpotFor(Guide.Target);
        if (GuidePointer.InPopup(spot.Control)) return spot;
        if (spot.Control is { } c) return c.IsVisibleInTree() && !Covered(c.GetGlobalRect().GetCenter(), c) ? spot : default;
        if (spot.World is { } w && Covered(_camera.Camera.UnprojectPosition(w), null)) return default;
        return spot;
    }

    /// <summary>An open window lies over <paramref name="point"/>, unless <paramref name="inside"/> belongs to it.</summary>
    private bool Covered(Vector2 point, Control? inside)
    {
        foreach (var child in GetChildren())
            if (child is UiWindow { Visible: true } w && w.GetGlobalRect().HasPoint(point) && (inside is null || !w.IsAncestorOf(inside))) return true;
        return false;
    }

    /// <summary>An open window lies there, an arrow at the screen edge would hide its text.</summary>
    internal bool UnderWindow(Vector2 point) => Covered(point, null);

    /// <summary>With a build tool in hand: the suggested site, or where the suggested road starts.</summary>
    private GuideSpot? SuggestedSpot()
    {
        if (_tool.SuggestedSites is [var site, ..])
        {
            var def = Sim.Content.GetBuilding(site.BuildingId);
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, site.Rotation);
            return new GuideSpot(World: new Vector3(site.Origin.X + w / 2f, TerrainHeights.LandLevel + 1.6f, site.Origin.Y + h / 2f), Label: "Build here");
        }
        if (_tool.SuggestedPlants is { Count: > 0 } plants)
        {
            var (x, y) = (plants.Average(t => t.X), plants.Average(t => t.Y));
            var middle = plants.MinBy(t => (t.X - x) * (t.X - x) + (t.Y - y) * (t.Y - y));
            return new GuideSpot(World: new Vector3(middle.X + 0.5f, TerrainHeights.LandLevel + 0.6f, middle.Y + 0.5f), Label: "Drag over the yellow tiles");
        }
        if (_tool.SuggestedRoad is not { } road) return null;
        var quay = road.Roads.Count + road.Bridges.Count == 0;
        if (quay && _tool.Mode != ToolMode.Quay) return new GuideSpot(_quayButton, Label: "The shore needs a quay");
        if (!quay && _tool.Mode != ToolMode.Road) return new GuideSpot(_roadButton, Label: "Now the road");
        var tiles = quay ? road.Quays : road.Roads.Count > 0 ? road.Roads : road.Bridges;
        return new GuideSpot(World: new Vector3(tiles[^1].X + 0.5f, TerrainHeights.LandLevel + 0.6f, tiles[^1].Y + 0.5f), Label: "Drag along the yellow tiles");
    }

    /// <summary>What to press for a target. Work on another island starts with the way there.</summary>
    private GuideSpot SpotFor(GuideTarget target) => target.Kind switch
    {
        GuideTargetKind.Build or GuideTargetKind.Road or GuideTargetKind.Plant when !InHand(target) && Place(target) is { } place && CurrentSettlement()?.Id != place.Id =>
            Over(place.TradingPostBuildingId) with { Label = $"Go on at {place.Name}", Away = $"Go on at {place.Name}" },
        GuideTargetKind.Found => FoundSpot(target.Entity),
        GuideTargetKind.Build or GuideTargetKind.Plant => BuildSpot(target),
        GuideTargetKind.Road => _tool.Mode == ToolMode.Road ? Over(target.Entity) : new GuideSpot(_roadButton),
        GuideTargetKind.Unload => UnloadSpot(target.Entity, Place(target)),
        GuideTargetKind.LoadShip => LoadSpot(target.Entity, target.DefId, Place(target)),
        GuideTargetKind.Explore => ExploreSpot(target.Entity),
        GuideTargetKind.Route => RouteSpot(target.Entity),
        GuideTargetKind.Demolish => _selection.BuildingId == target.Entity ? new GuideSpot(BuildingPanel.FindButton("Demolish")) : Over(target.Entity),
        GuideTargetKind.Finance => new GuideSpot(_topBar.Treasury),
        GuideTargetKind.BuyOffer => BuySpot(target.Entity, target.DefId),
        GuideTargetKind.Upgrade => UpgradeSpot(target.Entity),
        GuideTargetKind.House => _selection.BuildingId == target.Entity ? default : Over(target.Entity),
        _ => default,
    };

    /// <summary>Ship, then its button. After that the tool shows the site itself.</summary>
    private GuideSpot FoundSpot(int shipId)
    {
        if (_tool.Mode == ToolMode.FoundSettlement) return default;
        if (_selection.ShipId == shipId) return new GuideSpot(ShipPanel.FindButton("Found settlement"));
        return new GuideSpot(World: AboveShip(shipId));
    }

    private GuideSpot BuildSpot(GuideTarget target)
    {
        // The player places it: only show the way back when the settlement is out of view.
        if (InHand(target)) return Place(target) is { } place ? Over(place.TradingPostBuildingId) with { OnlyOffScreen = true } : default;
        if (!_buildPanel.Visible) return new GuideSpot(_dock.Build);
        var key = $"{target.DefId}|{_buildPanel.Category}";
        var control = _buildPanel.FindEntry(target.DefId, reveal: _guideRevealed != key);
        _guideRevealed = key;
        return new GuideSpot(control);
    }

    private GuideSpot UnloadSpot(int shipId, SettlementState? place)
    {
        if (_selection.ShipId != shipId) return new GuideSpot(World: AboveShip(shipId));
        return AtDock(shipId, place) ? new GuideSpot(ShipPanel.FindButton("Unload all")) : DockSpot(shipId, place);
    }

    /// <summary>Ship, the way to the dock, Transfer cargo, then the row of the good.</summary>
    private GuideSpot LoadSpot(int shipId, string good, SettlementState? place)
    {
        if (Cargo.Visible && Cargo.ShipId == shipId && place is not null)
        {
            var (control, label) = Cargo.NextForLoading(good, place.Id);
            return new GuideSpot(control, Label: label);
        }
        if (_selection.ShipId != shipId) return new GuideSpot(World: AboveShip(shipId));
        return AtDock(shipId, place) ? new GuideSpot(ShipPanel.FindButton("Transfer cargo")) : DockSpot(shipId, place);
    }

    private bool AtDock(int shipId, SettlementState? place) => place is not null && _actions.DockedSettlement(shipId)?.Id == place.Id;

    /// <summary>Where to right click, nothing while the ship is on its way there.</summary>
    private GuideSpot DockSpot(int shipId, SettlementState? place)
    {
        if (place is null || Sim.State.Ships[shipId].Orders.Any(o => o.Kind == ShipOrderKind.DockAtSettlement && o.TargetId == place.Id)) return default;
        return Over(place.TradingPostBuildingId) with { Label = "Right click here to dock", Away = $"To {place.Name}" };
    }

    /// <summary>Ship, then the water next to an unknown island.</summary>
    private GuideSpot ExploreSpot(int shipId)
    {
        if (_selection.ShipId != shipId) return new GuideSpot(World: AboveShip(shipId));
        return Guide.Progress?.NextWater is { } water
            ? new GuideSpot(World: new Vector3(water.X + 0.5f, 0.6f, water.Y + 0.5f), Label: "Right click here to sail", Away: "An unknown island") : default;
    }

    /// <summary>Ship, its route button, then through the route editor.</summary>
    private GuideSpot RouteSpot(int shipId)
    {
        if (Guide.Progress is not { } p) return default;
        if (Routes.Visible)
        {
            if (Place(default) is not { } home) return default;
            var (control, label) = Routes.NextForRoute(p.RouteLoads, home.Id, p.RouteWithoutShip);
            if (label.Length > 0) return new GuideSpot(control, Label: label);
        }
        if (_selection.ShipId != shipId) return new GuideSpot(World: AboveShip(shipId));
        return ShipPanel.RouteRow(p.RouteWithoutShip) is { } row ? new GuideSpot(row, Label: p.RouteWithoutShip == 0 ? "Start a new route" : "Pick this route")
            : new GuideSpot(ShipPanel.FindButton("Assign route") ?? ShipPanel.FindButton("Change route"));
    }

    private GuideSpot BuySpot(int settlementId, string good)
    {
        if (TradeMenu.Visible)
        {
            var (control, label) = TradeMenu.NextForBuying(good);
            return new GuideSpot(control, Label: label);
        }
        if (!Sim.State.Settlements.TryGetValue(settlementId, out var home)) return default;
        return _selection.BuildingId == home.TradingPostBuildingId
            ? new GuideSpot(BuildingPanel.FindButton("Trade menu")) : Over(home.TradingPostBuildingId);
    }

    /// <summary>Any own house whose Upgrade works will do. With the house selected its panel says what is missing.</summary>
    private GuideSpot UpgradeSpot(int houseId)
    {
        if (BuildingPanel.Visible && BuildingPanel.FindButton("Upgrade") is { Disabled: false } upgrade) return new GuideSpot(upgrade);
        return _selection.BuildingId == houseId ? default : Over(houseId);
    }

    private GuideSpot Over(int buildingId) =>
        BuildingCenter(buildingId) is { } p ? new GuideSpot(World: p + new Vector3(0, TerrainHeights.LandLevel + 1.6f, 0)) : default;

    private Vector3? AboveShip(int shipId) => _ships.GetShipPose(shipId) is { } p ? p.Position + new Vector3(0, p.Model.Height + 0.5f, 0) : null;
}
