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
    private (int Ship, TilePos At, Vector3? Site) _foundSite;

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
        var spot = SpotFor(Guide.Target);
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

    /// <summary>Ship, its button, then a good free coast near it.</summary>
    private GuideSpot FoundSpot(int shipId)
    {
        if (_tool.Mode == ToolMode.FoundSettlement) return new GuideSpot(World: FoundingSite(shipId));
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

    /// <summary>The valid site near the ship with the most free land around it. Without one in reach: the coast of the home
    /// island on the ship's side.</summary>
    private Vector3? FoundingSite(int shipId)
    {
        if (!Sim.State.Ships.TryGetValue(shipId, out var ship)) return null;
        var at = new TilePos((int)ship.X, (int)ship.Y);
        if (_foundSite.Ship == shipId && _foundSite.At == at) return _foundSite.Site;
        var map = Sim.Map;
        var core = Sim.Content.SettlementCoreBuilding.Footprint;
        var scratch = new PlacementPreview();
        var r = (int)Sim.Content.Balance.FoundSettlementMaxShipDistance;
        TilePos? best = null;
        var bestLand = 0;
        for (var y = at.Y - r; y <= at.Y + r; y++)
        for (var x = at.X - r; x <= at.X + r; x++)
        {
            var origin = new TilePos(x, y);
            if (!map.InBounds(origin) || PlacementCheck.FoundingRotation(Sim, Player, shipId, origin, scratch) < 0) continue;
            var land = 0;
            for (var dy = -8; dy <= 8; dy++)
            for (var dx = -8; dx <= 8; dx++)
                if (map.InBounds(x + dx, y + dy) && TerrainInfo.IsBuildable(map.GetTerrain(x + dx, y + dy))) land++;
            if (land > bestLand) (best, bestLand) = (origin, land);
        }
        Vector3? site = null;
        if (best is { } b) site = new Vector3(b.X + core.Width / 2f, TerrainHeights.LandLevel + 0.4f, b.Y + core.Height / 2f);
        else if (Sim.State.Players.TryGetValue(Player, out var me) && map.Definition.StartPositions.FirstOrDefault(p => p.Index == me.StartPositionIndex) is { } start
            && map.GetIsland(start.HomeIslandId) is { } island)
        {
            var from = new Vector2(at.X, at.Y);
            var to = new Vector2(island.Anchor.X, island.Anchor.Y);
            var steps = Mathf.Max(1, Mathf.CeilToInt(from.DistanceTo(to)));
            for (var i = 0; i <= steps && site is null; i++)
            {
                var p = from.Lerp(to, i / (float)steps);
                if (map.IsLand(new TilePos((int)p.X, (int)p.Y))) site = new Vector3(p.X, TerrainHeights.LandLevel + 0.4f, p.Y);
            }
        }
        _foundSite = (shipId, at, site);
        return site;
    }
}
