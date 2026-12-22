using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Natives;

/// <summary>DD-083 barter (docs/design/NativeSystem.md, "Tauschhandel"), shared by the commands, routes, AI and client.
/// <list type="bullet">
/// <item>Delivery: cloth or alcohol from the cargo of a ship or market cart into the village stock, at most the barter
/// demand (<see cref="NativeVillageRules.Demand"/>). Each delivered ton credits the player with the rate of the
/// friendship tier reached before that ton (1.5 at Fremd up to 2.0 at Vertraut); the credit keeps fractions, and ton by
/// ton the result does not depend on how a delivery is split.</item>
/// <item>Pickup: the tribe's good from the real village stock into the cargo, limited by whole tons of credit, the
/// stock and the free cargo space.</item>
/// <item>Every traded ton (delivered or picked up) adds trade.friendshipPerTon friendship points; the tier is the
/// highest whose minTons the traded tons (points / friendshipPerTon) reach.</item>
/// <item>A ship barters within its docking range plus trade.shipRangeMargin of a coastal chief hut (or docked at the
/// village); a cart within marketCart.tradeRange of the chief hut on its island.</item>
/// <item>War with a tribe blocks barter with that tribe only.</item>
/// </list></summary>
public static class NativeTradeRules
{
    private const double Epsilon = 1e-9;

    public static NativeTradeDefinition Def(GameSimulation sim) => sim.Content.Natives.Trade;

    /// <summary>Index into trade.friendshipTiers the relation has reached (0 = Fremd, also without a relation).</summary>
    public static int FriendshipTier(GameSimulation sim, NativeRelationState? relation) =>
        TierAt(Def(sim), relation?.Friendship ?? 0);

    private static int TierAt(NativeTradeDefinition trade, double friendship)
    {
        var tons = trade.FriendshipPerTon > 0 ? friendship / trade.FriendshipPerTon : 0;
        var tier = 0;
        for (var i = 0; i < trade.FriendshipTiers.Count; i++)
            if (tons + Epsilon >= trade.FriendshipTiers[i].MinTons) tier = i;
        return tier;
    }

    /// <summary>Credit per delivered ton at the relation's current tier.</summary>
    public static double CreditPerTon(GameSimulation sim, NativeRelationState? relation) =>
        Def(sim).FriendshipTiers[FriendshipTier(sim, relation)].CreditPerDeliveredTon;

    /// <summary>Credit <paramref name="tons"/> delivered tons would give now (ton by ton across tier thresholds).</summary>
    public static double CreditFor(GameSimulation sim, NativeRelationState? relation, int tons)
    {
        var trade = Def(sim);
        var friendship = relation?.Friendship ?? 0;
        var credit = 0.0;
        for (var i = 0; i < tons; i++)
        {
            credit += trade.FriendshipTiers[TierAt(trade, friendship)].CreditPerDeliveredTon;
            friendship += trade.FriendshipPerTon;
        }
        return credit;
    }

    /// <summary>Stock of the tribe's good the village offers now (real stock, minus reservations).</summary>
    public static int Offer(GameSimulation sim, NativeTribeState tribe) =>
        NativeVillageRules.Village(sim.State, tribe) is { } village ? ConstructionRules.Available(village, tribe.OfferResource) : 0;

    /// <summary>Whole tons of credit the player can pick up (fractions stay as credit).</summary>
    public static int WholeCredit(NativeRelationState? relation) =>
        relation is null ? 0 : (int)Math.Floor(relation.Credit + Epsilon);

    /// <summary>Largest delivery of <paramref name="resource"/> from <paramref name="cargoAmount"/> the tribe takes now.</summary>
    public static int MaxDelivery(GameSimulation sim, NativeTribeState tribe, string resource, int cargoAmount) =>
        Math.Max(0, Math.Min(cargoAmount, NativeVillageRules.Demand(sim, tribe, resource)));

    /// <summary>Largest pickup now: whole credit, village stock and free cargo space.</summary>
    public static int MaxPickup(GameSimulation sim, NativeTribeState tribe, int playerId, int freeCargo) =>
        Math.Max(0, Math.Min(Math.Min(WholeCredit(tribe.FindRelation(playerId)), Offer(sim, tribe)), freeCargo));

    // ---- validation ----

    /// <summary>The tribe exists, lives in its village with an intact chief hut (also while it prepares a relocation) and
    /// is not at war with the player.</summary>
    public static CommandResult CheckTribe(GameSimulation sim, int playerId, int tribeId, out NativeTribeState tribe,
        out SettlementState village, out BuildingState chiefHut)
    {
        village = null!;
        chiefHut = null!;
        tribe = sim.State.FindNativeTribe(tribeId)!;
        if (tribe is null) return CommandResult.Fail(CommandRejectReason.NotFound, $"tribe {tribeId}");
        if (tribe.Status == NativeTribeStatus.Destroyed || NativeVillageRules.Village(sim.State, tribe) is not { } v
            || !sim.State.Buildings.TryGetValue(tribe.ChiefHutBuildingId, out var hut)
            || hut.Construction != ConstructionState.Completed || hut.IsRuin)
            return CommandResult.Fail(CommandRejectReason.InvalidState, "the village has no chief hut");
        if (tribe.IsAtWarWith(playerId)) return CommandResult.Fail(CommandRejectReason.NotAuthorized, "at war with this tribe");
        village = v;
        chiefHut = hut;
        return CommandResult.Ok;
    }

    /// <summary>Distance from a point to the footprint rectangle of <paramref name="b"/> (0 inside).</summary>
    public static double DistanceToFootprint(GameSimulation sim, double x, double y, BuildingState b)
    {
        var def = sim.Content.GetBuilding(b.DefId);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var dx = Math.Max(0, Math.Max(b.Origin.X - x, x - (b.Origin.X + w)));
        var dy = Math.Max(0, Math.Max(b.Origin.Y - y, y - (b.Origin.Y + h)));
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>The ship may barter with the tribe: coastal chief hut and the ship docked at the village or within its
    /// docking range plus trade.shipRangeMargin of the chief hut.</summary>
    public static CommandResult CheckShipRange(GameSimulation sim, ShipState ship, ShipDefinition def, NativeTribeState tribe, BuildingState chiefHut)
    {
        if (!tribe.Coastal) return CommandResult.Fail(CommandRejectReason.NotCoastal, "the chief hut is inland (use a market cart)");
        if (ship.DockedAtId == tribe.SettlementId) return CommandResult.Ok;
        return DistanceToFootprint(sim, ship.X, ship.Y, chiefHut) <= def.DockingRange + Def(sim).ShipRangeMargin
            ? CommandResult.Ok
            : CommandResult.Fail(CommandRejectReason.OutOfRange, "ship is not next to the chief hut");
    }

    /// <summary>The market cart stands on the village island within trade range of the chief hut.</summary>
    public static CommandResult CheckCartRange(GameSimulation sim, MarketCartState cart, NativeTribeState tribe, BuildingState chiefHut)
    {
        if (cart.IslandId != tribe.IslandId || !MarketCartRules.InRange(sim, cart, chiefHut, sim.Content.GetBuilding(chiefHut.DefId)))
            return CommandResult.Fail(CommandRejectReason.OutOfRange, "market cart is not next to the chief hut");
        return CommandResult.Ok;
    }

    /// <summary>Own vehicle within barter range of the tribe's chief hut; returns its cargo list and slot capacity.</summary>
    public static CommandResult CheckVehicle(GameSimulation sim, int playerId, TradeVehicle vehicle, int vehicleId, NativeTribeState tribe,
        BuildingState chiefHut, out List<CargoSlot> cargo, out int slotCapacity)
    {
        cargo = null!;
        slotCapacity = 0;
        switch (vehicle)
        {
            case TradeVehicle.Ship:
            {
                var r = MaritimeRules.ValidateOwnShip(sim, playerId, vehicleId, out var ship, out var def);
                if (!r.Success) return r;
                r = CheckShipRange(sim, ship, def, tribe, chiefHut);
                if (!r.Success) return r;
                cargo = ship.Cargo;
                slotCapacity = def.SlotCapacity;
                return CommandResult.Ok;
            }
            case TradeVehicle.MarketCart:
            {
                var r = MarketCartRules.ValidateOwnCart(sim, playerId, vehicleId, out var cart);
                if (!r.Success) return r;
                r = CheckCartRange(sim, cart, tribe, chiefHut);
                if (!r.Success) return r;
                cargo = cart.Cargo;
                slotCapacity = MarketCartRules.Def(sim).SlotCapacity;
                return CommandResult.Ok;
            }
            default:
                return CommandResult.Fail(CommandRejectReason.InvalidArgument, "vehicle");
        }
    }

    public static CommandResult CheckDelivery(GameSimulation sim, NativeTribeState tribe, string resource, int amount, int cargoAmount)
    {
        if (!Def(sim).AcceptedGoods.Contains(resource)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"the tribe does not take {resource}");
        if (amount <= 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "amount must be > 0");
        if (cargoAmount < amount) return CommandResult.Fail(CommandRejectReason.CargoEmpty, resource);
        var demand = NativeVillageRules.Demand(sim, tribe, resource);
        if (demand < amount) return CommandResult.Fail(CommandRejectReason.LimitReached, $"the tribe needs only {demand} t of {resource}");
        return CommandResult.Ok;
    }

    public static CommandResult CheckPickup(GameSimulation sim, int playerId, NativeTribeState tribe, int amount, int freeCargo)
    {
        if (amount <= 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "amount must be > 0");
        if (WholeCredit(tribe.FindRelation(playerId)) < amount) return CommandResult.Fail(CommandRejectReason.InsufficientFunds, "not enough barter credit");
        if (Offer(sim, tribe) < amount) return CommandResult.Fail(CommandRejectReason.InsufficientResources, tribe.OfferResource);
        if (freeCargo < amount) return CommandResult.Fail(CommandRejectReason.CargoFull);
        return CommandResult.Ok;
    }

    // ---- mutation (command Execute or system Update only) ----

    /// <summary>Moves <paramref name="amount"/> (already checked) from the cargo into the village and credits the
    /// player ton by ton.</summary>
    public static void Deliver(GameSimulation sim, int playerId, NativeTribeState tribe, SettlementState village,
        List<CargoSlot> cargo, string resource, int amount)
    {
        MaritimeRules.RemoveCargo(cargo, resource, amount);
        ConstructionRules.AddToInventory(village, resource, amount);
        var trade = Def(sim);
        var relation = tribe.Relation(playerId);
        for (var i = 0; i < amount; i++)
        {
            relation.Credit += trade.FriendshipTiers[TierAt(trade, relation.Friendship)].CreditPerDeliveredTon;
            relation.Friendship += trade.FriendshipPerTon;
        }
        relation.DeliveredTons += amount;
        Discover(sim, tribe, playerId);
    }

    /// <summary>Moves <paramref name="amount"/> (already checked) of the tribe's good from the village into the cargo.</summary>
    public static void PickUp(GameSimulation sim, int playerId, NativeTribeState tribe, SettlementState village,
        List<CargoSlot> cargo, int slotCapacity, int amount)
    {
        ConstructionRules.RemoveFromInventory(village, tribe.OfferResource, amount);
        MaritimeRules.AddCargo(cargo, slotCapacity, tribe.OfferResource, amount);
        var relation = tribe.Relation(playerId);
        relation.Credit = Math.Max(0, relation.Credit - amount);
        if (relation.Credit < Epsilon) relation.Credit = 0;
        relation.Friendship += amount * Def(sim).FriendshipPerTon;
        relation.PickedUpTons += amount;
        Discover(sim, tribe, playerId);
    }

    /// <summary>Marks the village as discovered by the player; emits <see cref="SimEventType.NativeVillageDiscovered"/>
    /// the first time.</summary>
    public static void Discover(GameSimulation sim, NativeTribeState tribe, int playerId)
    {
        if (!sim.State.Players.ContainsKey(playerId) || tribe.FindRelation(playerId)?.Discovered == true) return;
        tribe.Relation(playerId).Discovered = true;
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.NativeVillageDiscovered, playerId)
        {
            EntityId = tribe.SettlementId, Value = tribe.Id, Message = tribe.Name,
        });
    }

    /// <summary>A ship of <paramref name="playerId"/> at <paramref name="center"/> discovers every active village whose
    /// chief hut lies within trade.discoveryRadius (ExplorationRules.Survey).</summary>
    internal static void DiscoverNear(GameSimulation sim, int playerId, TilePos center)
    {
        if (sim.State.NativeTribes.Count == 0 || !sim.State.Players.ContainsKey(playerId)) return;
        var radius = Def(sim).DiscoveryRadius;
        foreach (var tribe in sim.State.NativeTribes)
        {
            if (tribe.Status == NativeTribeStatus.Destroyed || tribe.FindRelation(playerId)?.Discovered == true) continue;
            if (!sim.State.Buildings.TryGetValue(tribe.ChiefHutBuildingId, out var hut)) continue;
            if (DistanceToFootprint(sim, center.X + 0.5, center.Y + 0.5, hut) <= radius) Discover(sim, tribe, playerId);
        }
    }
}
