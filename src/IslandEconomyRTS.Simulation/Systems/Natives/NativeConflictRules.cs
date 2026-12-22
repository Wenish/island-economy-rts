using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;

namespace IslandEconomyRTS.Simulation.Systems.Natives;

/// <summary>DD-083 conflict and curse (docs/design/NativeSystem.md, "Konflikt").
/// <list type="bullet">
/// <item>No accidental war: native buildings and warriors can only be targeted by an attack command flagged
/// <c>confirmed</c>, never in peaceful mode. Executing it puts the player at war with exactly that tribe
/// (<see cref="NativeRelationState.AtWar"/>); other tribes keep trading. Proximity, carts and trees never start a war.
/// At war, the tribe's warriors defend the village against that player (<see cref="DiplomacyRules.AreHostile"/>).</item>
/// <item>Chief hut destroyed: the village (buildings, footpaths, fields, warriors, territory) is gone, its planted
/// trees turn natural, the tribe is <see cref="NativeTribeStatus.Destroyed"/> and the gold deposits of its island
/// disappear (curse.removeGoldDeposits). The player whose ship or unit fired the last shot is cursed for
/// curse.durationSeconds: drought on his settlement with the most farms (ties: more buildings, then lower id), and
/// with disasters on, fire and plague chances × curse.fireChanceFactor / plagueChanceFactor.</item>
/// <item>Drought: farms of the cursed settlement (field harvesters, buildings with a required fertility, buildings on
/// curse.droughtNaturalResources) advance their cycle only on the ticks where ⌊(t + 1) · droughtFactor⌋ grows.</item>
/// </list></summary>
public static class NativeConflictRules
{
    // ---- attack and war ----

    /// <summary>Validates an attack of <paramref name="playerId"/> on an entity of tribe <paramref name="ownerId"/>.</summary>
    public static CommandResult CheckAttack(GameSimulation sim, int playerId, int ownerId, bool confirmed)
    {
        if (sim.State.FindNativeTribe(ownerId) is not { Status: not NativeTribeStatus.Destroyed })
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, "tribe is gone");
        if (!sim.State.Players.ContainsKey(playerId)) return CommandResult.Fail(CommandRejectReason.UnknownPlayer);
        if (sim.State.Match.PeacefulMode) return CommandResult.Fail(CommandRejectReason.NotAuthorized, "peaceful mode: natives cannot be attacked");
        if (!confirmed) return CommandResult.Fail(CommandRejectReason.InvalidState, "an attack on natives must be confirmed");
        return CommandResult.Ok;
    }

    /// <summary>Puts <paramref name="playerId"/> at war with tribe <paramref name="ownerId"/> (once; emits
    /// <see cref="SimEventType.NativeWarDeclared"/>).</summary>
    public static void DeclareWar(GameSimulation sim, int playerId, int ownerId)
    {
        if (sim.State.FindNativeTribe(ownerId) is not { } tribe) return;
        var relation = tribe.Relation(playerId);
        if (relation.AtWar) return;
        relation.AtWar = true;
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.NativeWarDeclared, playerId)
        {
            EntityId = tribe.SettlementId, Value = tribe.Id, Message = tribe.Name,
        });
    }

    // ---- destruction and curse ----

    /// <summary>Hook of <see cref="Maritime.BuildingCombatRules.Destroy"/>: a destroyed chief hut ends the tribe and
    /// curses the owner of <paramref name="attackerId"/> (ship or unit).</summary>
    internal static void OnBuildingDestroyed(GameSimulation sim, BuildingState b, int attackerId)
    {
        if (!SimConstants.IsNative(b.OwnerId) || sim.State.FindNativeTribe(b.OwnerId) is not { } tribe || tribe.ChiefHutBuildingId != b.Id) return;
        var attacker = sim.State.Ships.TryGetValue(attackerId, out var ship) ? ship.OwnerId
            : sim.State.Units.TryGetValue(attackerId, out var unit) ? unit.OwnerId : SimConstants.NoPlayer;
        var cursed = sim.State.Players.ContainsKey(attacker) ? attacker : SimConstants.NoPlayer;
        var settlement = 0;
        if (cursed != SimConstants.NoPlayer)
        {
            settlement = DroughtSettlement(sim, cursed);
            var relation = tribe.Relation(cursed);
            relation.CurseExpiresTick = sim.State.Tick + SimTime.SecondsToTicks(sim.Content.Natives.Curse.DurationSeconds);
            relation.CurseSettlementId = settlement;
        }
        DestroyTribe(sim, tribe);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.NativeVillageDestroyed, cursed)
        {
            EntityId = settlement, Value = tribe.Id, Message = tribe.Name,
        });
    }

    /// <summary>Removes the whole village of the tribe and marks it destroyed (see the class summary).</summary>
    public static void DestroyTribe(GameSimulation sim, NativeTribeState tribe)
    {
        var state = sim.State;
        if (NativeVillageRules.Village(state, tribe) is { } village)
        {
            var buildings = new List<BuildingState>();
            foreach (var b in state.Buildings.Values)
                if (b.SettlementId == village.Id) buildings.Add(b);
            ReleasePlants(sim, tribe);
            DemolishBuildingCommand.AbandonSettlement(sim, village);
            foreach (var b in buildings)
            {
                if (!b.IsRuin) sim.Emit(new SimEvent(state.Tick, SimEventType.BuildingDestroyed, b.OwnerId) { EntityId = b.Id, Message = b.DefId });
                sim.Grid.RemoveBuilding(b);
                CarrierRules.OnProcessorRemoved(sim, b, village);
            }
            village.Inventory.Clear();
            village.ReservedIn.Clear();
            village.ReservedOut.Clear();
            state.Settlements.Remove(village.Id);
        }
        ReleasePlants(sim, tribe);
        var warriors = new List<UnitState>();
        foreach (var u in state.Units.Values)
            if (u.OwnerId == tribe.Id) warriors.Add(u);
        foreach (var u in warriors) LandCombatRules.KillUnit(sim, u, 0);

        tribe.Status = NativeTribeStatus.Destroyed;
        tribe.SettlementId = 0;
        tribe.ChiefHutBuildingId = 0;
        tribe.Workforce = 0;
        tribe.RelocationRequestedBy = 0;
        tribe.RelocationIslandId = null;
        tribe.RelocationSiteX = 0;
        tribe.RelocationSiteY = 0;
        sim.Grid.RecomputeTerritory();
        sim.Grid.BuildingStateChanged();
    }

    /// <summary>The tribe's fields are removed; its planted trees become natural trees.</summary>
    internal static void ReleasePlants(GameSimulation sim, NativeTribeState tribe)
    {
        List<int>? fields = null;
        foreach (var (idx, veg) in sim.State.Vegetation)
        {
            if (veg.OwnerId != tribe.Id) continue;
            if (veg.Crop is not null) (fields ??= []).Add(idx);
            else veg.OwnerId = null;
        }
        if (fields is null) return;
        foreach (var idx in fields) sim.Grid.RemoveVegetation(idx);
    }

    /// <summary>True for farms and plantations (see the class summary).</summary>
    public static bool IsFarm(NativeCurseDefinition curse, BuildingDefinition def) =>
        def.Harvest is { Target: HarvestTarget.Field } || def.RequiredFertility is not null
        || (def.NaturalResource is { } nr && curse.DroughtNaturalResources.Contains(nr.Resource));

    /// <summary>The player's settlement with the most completed farms (ties: more buildings, then lower id); 0 if none.</summary>
    public static int DroughtSettlement(GameSimulation sim, int playerId)
    {
        var curse = sim.Content.Natives.Curse;
        var farms = new SortedDictionary<int, (int Farms, int Buildings)>();
        foreach (var s in sim.State.Settlements.Values)
            if (s.OwnerId == playerId) farms[s.Id] = (0, 0);
        if (farms.Count == 0) return 0;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.OwnerId != playerId || b.IsRuin || b.Construction != ConstructionState.Completed || !farms.TryGetValue(b.SettlementId, out var n)) continue;
            var farm = sim.Content.FindBuilding(b.DefId) is { } def && IsFarm(curse, def);
            farms[b.SettlementId] = (n.Farms + (farm ? 1 : 0), n.Buildings + 1);
        }
        var best = 0;
        (int Farms, int Buildings) bestScore = (-1, -1);
        foreach (var (id, score) in farms)
        {
            if (score.Farms < bestScore.Farms || (score.Farms == bestScore.Farms && score.Buildings <= bestScore.Buildings)) continue;
            best = id;
            bestScore = score;
        }
        return best;
    }

    /// <summary>Settlements under a drought now (settlement id → production factor).</summary>
    public static void CollectDroughts(GameSimulation sim, Dictionary<int, double> droughts)
    {
        droughts.Clear();
        var tick = sim.State.Tick;
        foreach (var tribe in sim.State.NativeTribes)
            foreach (var relation in tribe.Relations.Values)
                if (relation.IsCursed(tick) && relation.CurseSettlementId != 0)
                    droughts[relation.CurseSettlementId] = sim.Content.Natives.Curse.DroughtFactor;
    }

    /// <summary>Whether a building working at <paramref name="factor"/> advances on <paramref name="tick"/>.</summary>
    public static bool AdvancesOn(long tick, double factor) =>
        factor >= 1 || (factor > 0 && Math.Floor((tick + 1) * factor) > Math.Floor(tick * factor));

    /// <summary>Players under a curse now.</summary>
    public static void CollectCursedPlayers(GameSimulation sim, HashSet<int> players)
    {
        players.Clear();
        var tick = sim.State.Tick;
        foreach (var tribe in sim.State.NativeTribes)
            foreach (var (playerId, relation) in tribe.Relations)
                if (relation.IsCursed(tick)) players.Add(playerId);
    }

    /// <summary>The player's earliest curse end tick, or 0 without a curse (HUD remaining time).</summary>
    public static long CurseEndTick(GameSimulation sim, int playerId)
    {
        long end = 0;
        foreach (var tribe in sim.State.NativeTribes)
            if (tribe.FindRelation(playerId) is { } r && r.IsCursed(sim.State.Tick)) end = Math.Max(end, r.CurseExpiresTick);
        return end;
    }

    /// <summary>True if a destroyed tribe took the gold deposits of the island with it.</summary>
    public static bool GoldRemoved(GameSimulation sim, string islandId)
    {
        if (!sim.Content.Natives.Curse.RemoveGoldDeposits) return false;
        foreach (var tribe in sim.State.NativeTribes)
            if (tribe.Status == NativeTribeStatus.Destroyed && tribe.IslandId == islandId) return true;
        return false;
    }
}
