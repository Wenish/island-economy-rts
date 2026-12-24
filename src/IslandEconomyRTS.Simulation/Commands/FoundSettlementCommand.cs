using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Founds a settlement: places the Trading Post (settlement core) at <see cref="Origin"/> near the
/// ship, paying coins from the treasury and goods from the ship's cargo. Creates the settlement with its
/// island inventory, claims territory and moves the remaining cargo into the inventory (up to capacity;
/// the rest stays on the ship). Rules: <see cref="PlacementCheck.CheckFoundSettlement"/>. DD-109: when only the
/// distance is missing, the ship sails there (replacing its orders) and founds in range (<see cref="FoundingVoyageSystem"/>);
/// rejected as Unreachable without a water way.</summary>
[GameCommand("foundSettlement")]
public sealed record FoundSettlementCommand(int ShipId, TilePos Origin, int Rotation = 0) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var preview = new PlacementPreview();
        if (PlacementCheck.CheckFoundSettlement(sim, playerId, ShipId, Origin, Rotation, preview)) return CommandResult.Ok;
        if (preview.PrimaryReason != CommandRejectReason.OutOfRange) return CommandResult.Fail(preview.PrimaryReason, preview.Detail);
        return PlacementCheck.FoundingApproach(sim, sim.State.Ships[ShipId], Origin, Rotation) is null
            ? CommandResult.Fail(CommandRejectReason.Unreachable, $"ship {ShipId}")
            : CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var ship = sim.State.Ships[ShipId];
        if (PlacementCheck.InFoundingRange(sim, ship, Origin, Rotation))
        {
            // This order replaces a founding voyage to another site.
            if (ship.Orders.Any(o => o.Kind == ShipOrderKind.FoundSettlement)) MaritimeRules.StopShip(ship, manual: true);
            Found(sim, playerId, ship, Origin, Rotation);
            return;
        }
        var water = PlacementCheck.FoundingApproach(sim, ship, Origin, Rotation)!.Value;
        MaritimeRules.IssueOrder(sim, ship, new ShipOrder
        {
            Kind = ShipOrderKind.FoundSettlement,
            TargetX = water.X + 0.5,
            TargetY = water.Y + 0.5,
            Site = Origin,
            SiteRotation = Footprint.NormalizeRotation(Rotation),
        }, append: false);
    }

    /// <summary>Founds the player's settlement (validated by <see cref="PlacementCheck.CheckFoundSettlement"/>) and pays for it.</summary>
    internal static void Found(GameSimulation sim, int playerId, ShipState ship, TilePos origin, int rotation)
    {
        var state = sim.State;
        var def = sim.Content.SettlementCoreBuilding;
        var island = sim.Map.Islands[PlacementCheck.FoundingIslandIndex(sim, origin, rotation)]; // DD-022: origin may be a pier tile

        var player = state.Players[playerId];
        player.ExploredIslands.TryAdd(island.Id, state.Tick);
        player.Treasury -= def.BuildCost.Coins;
        player.Finance.CurrentWindow.Construction += def.BuildCost.Coins;
        player.Finance.Lifetime.Construction += def.BuildCost.Coins;
        var settlement = CreateSettlement(sim, playerId, ship, def, origin, rotation);

        DiplomacyRules.RecordSharedIslandProvocation(sim, playerId, island.Id);
        sim.Emit(new SimEvent(state.Tick, SimEventType.SettlementFounded, playerId) { EntityId = settlement.Id, Message = island.Id });
    }

    /// <summary>Creates the settlement with its Kontor <paramref name="def"/> (validated placement; coins already paid):
    /// takes the build goods from the ship's cargo, claims territory and moves the remaining cargo into the inventory
    /// (up to capacity). DD-069: pirate nests use it with their own Kontor.</summary>
    internal static SettlementState CreateSettlement(GameSimulation sim, int ownerId, ShipState ship, BuildingDefinition def, TilePos origin, int rotation)
    {
        var state = sim.State;
        var island = sim.Map.Islands[PlacementCheck.FoundingIslandIndex(sim, origin, rotation)];
        var settlement = new SettlementState
        {
            Id = state.AllocateEntityId(),
            OwnerId = ownerId,
            IslandId = island.Id,
            Name = island.Name,
            FoundedTick = state.Tick,
            TradingPostTier = 1,
        };
        settlement.Capacity = TradingPostRules.BaseCapacity(sim.Content, settlement);
        state.Settlements[settlement.Id] = settlement;
        foreach (var g in def.BuildCost.Goods) TakeFromCargo(ship, g.Resource, g.Amount);

        var tp = ConstructionRules.CreateBuilding(sim, def, ownerId, settlement.Id, origin, rotation);
        settlement.TradingPostBuildingId = tp.Id;
        ConstructionRules.RecomputeCapacity(sim, settlement);
        ClearPier(sim, settlement, tp, def);

        foreach (var slot in ship.Cargo)
        {
            if (slot.Resource is null || slot.Amount <= 0) continue;
            slot.Amount -= ConstructionRules.AddToInventory(settlement, slot.Resource, slot.Amount);
            if (slot.Amount == 0) slot.Resource = null;
        }
        return settlement;
    }

    /// <summary>Max Chebyshev radius searched for open water when a ship is pushed off a new pier.</summary>
    public const int PierEvictRadius = 8;

    /// <summary>DD-022: the quay row may stand on sea; those tiles now block ships (<see cref="WaterNavigation"/> refreshed
    /// in <see cref="GridIndex.AddBuilding"/>). Ships on a pier tile move to the centre of the nearest open tile (in the
    /// dock's water body if possible); ships whose remaining path crosses the pier request a new path. Ship id order.</summary>
    private static void ClearPier(GameSimulation sim, SettlementState settlement, BuildingState tp, BuildingDefinition def)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, tp.Rotation);
        var onWater = false;
        for (var y = 0; y < h && !onWater; y++)
        for (var x = 0; x < w && !onWater; x++)
            onWater = sim.Map.IsNavigable(tp.Origin.X + x, tp.Origin.Y + y);
        if (!onWater) return;

        var nav = WaterNavigation.For(sim);
        var dock = MaritimeRules.SettlementDockTile(sim, settlement);
        var dockComponent = dock is { } d ? nav.ComponentOf(d) : 0;
        foreach (var s in sim.State.Ships.Values)
        {
            var tile = WaterNavigation.TileAt(s.X, s.Y);
            var moved = false;
            if (sim.Grid.BuildingAt(tile) == tp.Id
                && (nav.NearestNavigable(tile, PierEvictRadius, dockComponent) ?? nav.NearestNavigable(tile, PierEvictRadius)) is { } free)
            {
                s.X = free.X + 0.5;
                s.Y = free.Y + 0.5;
                s.Speed = 0;
                moved = true;
            }
            if (s.Orders.Count > 0 && (moved || PathBlocked(nav, s))) MaritimeRules.ResetPath(sim, s);
        }
    }

    private static bool PathBlocked(WaterNavigation nav, ShipState s)
    {
        if (s.PathRequested || s.Path.Count == 0) return false;
        for (var i = Math.Max(1, s.PathIndex); i < s.Path.Count; i++)
            if (!nav.LineOfSight(s.Path[i - 1], s.Path[i], out _)) return true;
        return false;
    }

    private static void TakeFromCargo(ShipState ship, string resource, int amount)
    {
        foreach (var slot in ship.Cargo)
        {
            if (amount <= 0) break;
            if (slot.Resource != resource) continue;
            var take = Math.Min(amount, slot.Amount);
            slot.Amount -= take;
            amount -= take;
            if (slot.Amount == 0) slot.Resource = null;
        }
        if (amount > 0) throw new InvalidOperationException("Cargo underflow while founding a settlement.");
    }
}
