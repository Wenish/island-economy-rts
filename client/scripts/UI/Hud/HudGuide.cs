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
        _tool.Suggester = sites;
        _tool.SuggestFor = CurrentSettlement;
    }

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

    /// <summary>With a build tool in hand: the suggested site, or where the suggested road starts.</summary>
    private GuideSpot? SuggestedSpot()
    {
        if (_tool.SuggestedSites is [var site, ..])
        {
            var def = Sim.Content.GetBuilding(site.BuildingId);
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, site.Rotation);
            return new GuideSpot(World: new Vector3(site.Origin.X + w / 2f, TerrainHeights.LandLevel + 1.6f, site.Origin.Y + h / 2f), Label: "Build here");
        }
        if (_tool.SuggestedRoad is not { } road) return null;
        var quay = road.Roads.Count + road.Bridges.Count == 0;
        if (quay && _tool.Mode != ToolMode.Quay) return new GuideSpot(_quayButton, Label: "The shore needs a quay");
        if (!quay && _tool.Mode != ToolMode.Road) return new GuideSpot(_roadButton, Label: "Now the road");
        var tiles = quay ? road.Quays : road.Roads.Count > 0 ? road.Roads : road.Bridges;
        return new GuideSpot(World: new Vector3(tiles[^1].X + 0.5f, TerrainHeights.LandLevel + 0.6f, tiles[^1].Y + 0.5f), Label: "Drag along the yellow tiles");
    }

    private GuideSpot SpotFor(GuideTarget target) => target.Kind switch
    {
        GuideTargetKind.Found => FoundSpot(target.Entity),
        GuideTargetKind.Build => BuildSpot(target.DefId),
        GuideTargetKind.Road => _tool.Mode == ToolMode.Road ? Over(target.Entity) : new GuideSpot(_roadButton),
        GuideTargetKind.Unload => UnloadSpot(target.Entity),
        GuideTargetKind.Finance => new GuideSpot(_topBar.Treasury),
        GuideTargetKind.ToolsOffer => ToolsSpot(target.Entity),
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

    private GuideSpot BuildSpot(string defId)
    {
        // The player places it: only show the way home when the settlement is out of view.
        if (_tool.Mode == ToolMode.Building && _tool.BuildingId == defId)
            return CurrentSettlement() is { } home ? Over(home.TradingPostBuildingId) with { OnlyOffScreen = true } : default;
        if (!_buildPanel.Visible) return new GuideSpot(_dock.Build);
        var key = $"{defId}|{_buildPanel.Category}";
        var control = _buildPanel.FindEntry(defId, reveal: _guideRevealed != key);
        _guideRevealed = key;
        return new GuideSpot(control);
    }

    private GuideSpot UnloadSpot(int shipId)
    {
        if (_selection.ShipId != shipId) return new GuideSpot(World: AboveShip(shipId));
        if (_actions.DockedSettlement(shipId) is not null) return new GuideSpot(ShipPanel.FindButton("Unload all"));
        return CurrentSettlement() is { } home ? Over(home.TradingPostBuildingId) : default;
    }

    private GuideSpot ToolsSpot(int settlementId)
    {
        if (TradeMenu.Visible)
        {
            var (control, label) = TradeMenu.NextForBuying("tools");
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
