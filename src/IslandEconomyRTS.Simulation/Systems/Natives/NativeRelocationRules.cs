using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Simulation.Systems.Natives;

/// <summary>DD-083 peaceful relocation (docs/design/NativeSystem.md, "Friedliche Umsiedlung").
/// <list type="bullet">
/// <item>Request: a player at friendship tier relocation.minFriendshipTier or higher (not at war) pays relocation.cost
/// from a ship or market cart in barter range into the village stock. The full cost must fit into the free village
/// storage (else rejected with StorageFull), so no payment is lost. The tribe is
/// <see cref="NativeTribeStatus.Relocating"/>; it keeps working and bartering until it moves.</item>
/// <item>Site (<see cref="FindSite"/>): the best free site on its own island (<see cref="NativePlacementRules.BestSiteOnIsland"/>,
/// outside every territory), else the best site on a free island (a placement candidate without any settlement and not
/// the target of another relocation) offering the same good, ranked like at match start.</item>
/// <item>Move, at the next village step once the stock plus the old village's demolition refund covers the chief
/// hut and one hut per completed hut: the old buildings refund balance.demolishRefundFraction of their build goods
/// (construction sites all of it, ruins nothing) plus their stored goods into the stock; footpaths and fields go, planted
/// trees turn natural, the old territory is freed. The chief hut is paid and stands at once at the new site; the huts are
/// paid and placed by the village layout and take the old residents (as many as fit). Warriors walk over to the new
/// chief hut (or are lost without ground there). Workshops follow through the build list with normal build costs.
/// Friendship, credit and route stops (tribe id) stay.</item>
/// <item>No site left at move time: the relocation is cancelled (the payment stays in the village stock).</item>
/// </list></summary>
public static class NativeRelocationRules
{
    /// <summary>Validates a relocation request of <paramref name="playerId"/> paid from the vehicle.</summary>
    public static CommandResult CheckRequest(GameSimulation sim, int playerId, int tribeId, TradeVehicle vehicle, int vehicleId,
        out NativeTribeState tribe, out SettlementState village, out List<CargoSlot> cargo, out NativeVillageSite site)
    {
        cargo = null!;
        site = default;
        var r = NativeTradeRules.CheckTribe(sim, playerId, tribeId, out tribe, out village, out var chiefHut);
        if (!r.Success) return r;
        if (tribe.Status == NativeTribeStatus.Relocating) return CommandResult.Fail(CommandRejectReason.InvalidState, "the tribe is already moving");
        var natives = sim.Content.Natives;
        if (NativeTradeRules.FriendshipTier(sim, tribe.FindRelation(playerId)) < natives.Relocation.MinFriendshipTier)
            return CommandResult.Fail(CommandRejectReason.NotAuthorized,
                $"needs friendship tier {natives.Trade.FriendshipTiers[natives.Relocation.MinFriendshipTier].Name}");
        r = NativeTradeRules.CheckVehicle(sim, playerId, vehicle, vehicleId, tribe, chiefHut, out cargo, out _);
        if (!r.Success) return r;
        foreach (var g in natives.Relocation.Cost)
            if (CargoAmount(cargo, g.Resource) < g.Amount) return CommandResult.Fail(CommandRejectReason.InsufficientResources, g.Resource);
        foreach (var g in natives.Relocation.Cost)
            if (ConstructionRules.FreeCapacity(village, g.Resource) < g.Amount)
                return CommandResult.Fail(CommandRejectReason.StorageFull, $"the village has no room for {g.Amount} {g.Resource}");
        if (FindSite(sim, tribe) is not { } s) return CommandResult.Fail(CommandRejectReason.InvalidPlacement, "no free site for the village");
        site = s;
        return CommandResult.Ok;
    }

    private static int CargoAmount(List<CargoSlot> cargo, string resource)
    {
        var n = 0;
        foreach (var slot in cargo)
            if (slot.Resource == resource) n += slot.Amount;
        return n;
    }

    /// <summary>Pays the cost into the village and starts the relocation (validated before).</summary>
    public static void Request(GameSimulation sim, int playerId, NativeTribeState tribe, SettlementState village, List<CargoSlot> cargo,
        NativeVillageSite site)
    {
        foreach (var g in sim.Content.Natives.Relocation.Cost)
        {
            MaritimeRules.RemoveCargo(cargo, g.Resource, g.Amount);
            ConstructionRules.AddToInventory(village, g.Resource, g.Amount);
        }
        var island = sim.Map.Islands[site.IslandIndex].Id;
        tribe.Status = NativeTribeStatus.Relocating;
        tribe.RelocationRequestedBy = playerId;
        tribe.RelocationIslandId = island;
        tribe.RelocationSiteX = site.Origin.X;
        tribe.RelocationSiteY = site.Origin.Y;
        tribe.NextStepTick = sim.State.Tick;
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.NativeRelocationRequested, playerId)
        {
            EntityId = village.Id, Value = tribe.Id, Message = island,
        });
    }

    /// <summary>The site the tribe would move to now (see the class summary), or null.</summary>
    public static NativeVillageSite? FindSite(GameSimulation sim, NativeTribeState tribe)
    {
        var map = sim.Map;
        var own = map.GetIslandIndex(tribe.IslandId);
        if (own >= 0 && NativePlacementRules.BestSiteOnIsland(sim, own, new int[map.TileCount]) is { } here && here.Offer.Resource == tribe.OfferResource)
            return here;

        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in sim.State.Settlements.Values) taken.Add(s.IslandId);
        foreach (var other in sim.State.NativeTribes)
            if (other.Id != tribe.Id && other.Status == NativeTribeStatus.Relocating && other.RelocationIslandId is { } target) taken.Add(target);
        var free = new List<int>();
        foreach (var i in NativePlacementRules.CandidateIslands(sim))
            if (i != own && !taken.Contains(map.Islands[i].Id)) free.Add(i);
        foreach (var site in NativePlacementRules.ChooseSites(sim, free, free.Count))
            if (site.Offer.Resource == tribe.OfferResource) return site;
        return null;
    }

    /// <summary>Village step of a relocating tribe: moves when the stock allows it (see the class summary). Returns
    /// true if the village moved or the relocation ended.</summary>
    public static bool TryMove(GameSimulation sim, NativeTribeState tribe)
    {
        var state = sim.State;
        if (tribe.Status != NativeTribeStatus.Relocating || NativeVillageRules.Village(state, tribe) is not { } village) return false;
        if (FindSite(sim, tribe) is not { } site)
        {
            var requester = tribe.RelocationRequestedBy;
            ClearRequest(tribe);
            tribe.Status = NativeTribeStatus.Active;
            sim.Emit(new SimEvent(state.Tick, SimEventType.Notification, requester)
            {
                Value = tribe.Id, Message = $"{tribe.Name}: no free site, the tribe stays.",
            });
            return true;
        }

        var content = sim.Content;
        var v = content.Natives.Village;
        var hutDef = content.GetBuilding(v.HutBuildingId);
        var chiefDef = NativePlacementRules.ChiefHutDefinition(content);
        var old = new List<BuildingState>();
        foreach (var b in state.Buildings.Values)
            if (b.SettlementId == village.Id) old.Add(b);

        var returned = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var residents = 0;
        var huts = 0;
        var fraction = content.Balance.DemolishRefundFraction;
        foreach (var b in old)
        {
            var def = content.GetBuilding(b.DefId);
            if (b.Residence is { } r && b.Construction == ConstructionState.Completed && !b.IsRuin)
            {
                residents += r.Residents;
                huts++;
            }
            if (b.IsRuin) continue;
            var share = b.Construction == ConstructionState.Completed ? fraction : 1.0;
            foreach (var g in def.BuildCost.Goods) Add(returned, g.Resource, (int)Math.Floor(g.Amount * share));
            foreach (var (res, amount) in b.InputStorage) Add(returned, res, amount);
            foreach (var (res, amount) in b.OutputStorage) Add(returned, res, amount);
        }

        // Stock after the move (reservations end with the old village; the capacity stays).
        var need = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var g in chiefDef.BuildCost.Goods) Add(need, g.Resource, g.Amount);
        foreach (var g in hutDef.BuildCost.Goods) Add(need, g.Resource, g.Amount * huts);
        foreach (var (res, amount) in need)
            if (Math.Min(village.Capacity, village.GetAmount(res) + returned.GetValueOrDefault(res)) < amount) return false;

        var payer = tribe.RelocationRequestedBy;
        NativeConflictRules.ReleasePlants(sim, tribe);
        DemolishBuildingCommand.AbandonSettlement(sim, village);
        foreach (var b in old)
        {
            sim.Grid.RemoveBuilding(b);
            CarrierRules.OnProcessorRemoved(sim, b, village);
            sim.Emit(new SimEvent(state.Tick, SimEventType.BuildingDemolished, b.OwnerId) { EntityId = b.Id, Message = b.DefId });
        }
        village.ReservedIn.Clear();
        village.ReservedOut.Clear();
        foreach (var (res, amount) in returned) ConstructionRules.AddToInventory(village, res, amount);

        var island = sim.Map.Islands[site.IslandIndex].Id;
        tribe.IslandId = island;
        village.IslandId = island;
        tribe.Coastal = site.Coastal;
        sim.Grid.RecomputeTerritory();

        Pay(village, chiefDef.BuildCost);
        var chiefHut = ConstructionRules.CreateBuilding(sim, chiefDef, tribe.Id, village.Id, site.Origin, 0);
        if (chiefHut.Construction != ConstructionState.Completed) ConstructionRules.OnCompleted(sim, chiefHut, chiefDef);
        village.TradingPostBuildingId = chiefHut.Id;
        tribe.ChiefHutBuildingId = chiefHut.Id;
        ConstructionRules.RecomputeCapacity(sim, village);

        var workforce = 0;
        for (var i = 0; i < huts; i++)
        {
            if (!CanPay(village, hutDef.BuildCost)) break;
            if (NativeVillageLayout.TryBuild(sim, tribe, village, chiefHut, hutDef, startVillage: true) is not { Residence: { } r }) break;
            Pay(village, hutDef.BuildCost);
            r.Residents = Math.Min(r.MaxResidents, residents);
            residents -= r.Residents;
            workforce += r.Residents;
        }
        tribe.Workforce = workforce;

        var warriors = new List<UnitState>();
        foreach (var u in state.Units.Values)
            if (u.OwnerId == tribe.Id) warriors.Add(u);
        foreach (var u in warriors)
        {
            UnitRules.Stop(u);
            if (UnitRules.GroundNextTo(sim, chiefHut, chiefDef, tribe.Id) is { } tile)
            {
                u.X = tile.X + 0.5;
                u.Y = tile.Y + 0.5;
            }
            else LandCombatRules.KillUnit(sim, u, 0);
        }

        ClearRequest(tribe);
        tribe.Status = NativeTribeStatus.Active;
        tribe.NextStepTick = state.Tick;
        sim.Grid.BuildingStateChanged();
        sim.Emit(new SimEvent(state.Tick, SimEventType.NativeVillageRelocated, payer)
        {
            EntityId = chiefHut.Id, Value = tribe.Id, Message = island,
        });
        return true;
    }

    private static void ClearRequest(NativeTribeState tribe)
    {
        tribe.RelocationRequestedBy = 0;
        tribe.RelocationIslandId = null;
        tribe.RelocationSiteX = 0;
        tribe.RelocationSiteY = 0;
    }

    private static void Add(SortedDictionary<string, int> map, string resource, int amount)
    {
        if (amount > 0) map[resource] = map.GetValueOrDefault(resource) + amount;
    }

    private static bool CanPay(SettlementState village, CostDefinition cost)
    {
        foreach (var g in cost.Goods)
            if (village.GetAmount(g.Resource) < g.Amount) return false;
        return true;
    }

    private static void Pay(SettlementState village, CostDefinition cost)
    {
        foreach (var g in cost.Goods) ConstructionRules.RemoveFromInventory(village, g.Resource, g.Amount);
    }
}
