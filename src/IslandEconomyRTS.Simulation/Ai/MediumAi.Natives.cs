using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Natives;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Ai;

/// <summary>DD-083 (docs/design/NativeSystem.md, "KI"): the Medium AI lives next to natives with the same commands as a
/// human and only with what it knows.
/// <list type="bullet">
/// <item>Islands: an island with a native village ranks <see cref="NativeIslandPenalty"/> lower (the village territory
/// blocks building there anyway).</item>
/// <item>Barter: when its residents need the tribe's good (tobacco products or spices) and the home stock of it is low,
/// the idle main ship loads surplus cloth/alcohol (home stock above <see cref="NativeSurplusReserve"/>, at most the
/// village's demand), sails to a discovered coastal village it is not at war with, delivers (deliverToNatives) and
/// picks up its whole credit (pickUpFromNatives), then unloads at home. Amounts follow
/// <see cref="NativeTradeRules.MaxDelivery"/> and <see cref="NativeTradeRules.MaxPickup"/>.</item>
/// <item>Never attacks natives: the AI sends no confirmed attack, so it never starts a war with a tribe.</item>
/// </list></summary>
public sealed partial class MediumAi
{
    /// <summary>Island ranking penalty for an island with a native village. Above the 3000 a colony island scores per
    /// missing crop group, so a native island never wins just for growing one crop.</summary>
    public const double NativeIslandPenalty = 4000;
    /// <summary>Home stock of cloth/alcohol the AI keeps for its own residents; only the rest is bartered.</summary>
    public const int NativeSurplusReserve = 30;
    /// <summary>Smallest delivery or pickup worth a voyage.</summary>
    public const int NativeMinBarter = 5;
    /// <summary>Earliest next barter voyage after one ended (or found nothing to do).</summary>
    public const double NativeBarterRetrySeconds = 180;
    /// <summary>A village the ship could not reach or trade with is skipped this long.</summary>
    public const double NativeSkipSeconds = 900;
    private const string TaskNatives = "NativeBarter";
    private const string NativeTaskTribeKey = "natTaskTribe";
    private const string NativeRetryKey = "natRetry";
    private const string NativeSkipKeyPrefix = "natSkip:";

    /// <summary>True if a native village (not destroyed) lies on the island.</summary>
    private bool HasNativeVillage(string islandId)
    {
        foreach (var t in _sim.State.NativeTribes)
            if (t.Status != NativeTribeStatus.Destroyed && t.IslandId == islandId) return true;
        return false;
    }

    /// <summary>Residents' goods (needs of the tiers the player's houses hold and upgrade to) whose home stock is below
    /// <see cref="NeedBuyLow"/>.</summary>
    private SortedSet<string> LowNeedGoods(SettlementState home)
    {
        var content = _sim.Content;
        var tiers = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.OwnerId != _pid || b.Residence is not { } r || content.FindTier(r.TierId) is not { } tier) continue;
            tiers.Add(tier.Id);
            if (tier.UpgradeToTierId is { } next && !(TierCapped && content.FindTier(next) is { } n && AboveTierLimit(n))) tiers.Add(next);
        }
        var goods = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var id in tiers)
        {
            if (content.FindTier(id) is not { } tier) continue;
            foreach (var need in tier.Needs)
                if (need.Kind == NeedKind.Good)
                    foreach (var g in need.IsEitherOr ? need.Targets : [need.Target])
                        if (home.GetAmount(g) < NeedBuyLow) goods.Add(g);
        }
        return goods;
    }

    /// <summary>Cloth/alcohol the home can spare for the tribe now (stock above the reserve, capped by the demand).</summary>
    private int NativeSurplus(SettlementState home, NativeTribeState tribe, string good) =>
        NativeTradeRules.MaxDelivery(_sim, tribe, good, ConstructionRules.Available(home, good) - NativeSurplusReserve);

    /// <summary>The best village for a barter voyage now (nearest to home first, ties by tribe order), or null.</summary>
    private NativeTribeState? ChooseBarterTribe(SettlementState home)
    {
        if (_sim.State.NativeTribes.Count == 0 || !_sim.State.Buildings.TryGetValue(home.TradingPostBuildingId, out var post)) return null;
        var low = LowNeedGoods(home);
        if (low.Count == 0) return null;
        var accepted = NativeTradeRules.Def(_sim).AcceptedGoods;
        NativeTribeState? best = null;
        var bestD2 = long.MaxValue;
        foreach (var tribe in _sim.State.NativeTribes)
        {
            if (!tribe.Coastal || !low.Contains(tribe.OfferResource)) continue;
            if (tribe.FindRelation(_pid) is not { Discovered: true, AtWar: false } relation) continue;
            if (_ai.Memory.TryGetValue(NativeSkipKeyPrefix + tribe.Id, out var skip) && Tick < skip) continue;
            if (!NativeTradeRules.CheckTribe(_sim, _pid, tribe.Id, out _, out _, out var hut).Success) continue;
            var pickup = Math.Min(NativeTradeRules.WholeCredit(relation), NativeTradeRules.Offer(_sim, tribe));
            var deliver = 0;
            foreach (var g in accepted) deliver += NativeSurplus(home, tribe, g);
            if (pickup < NativeMinBarter && deliver < NativeMinBarter) continue;
            long dx = hut.Origin.X - post.Origin.X, dy = hut.Origin.Y - post.Origin.Y;
            var d2 = dx * dx + dy * dy;
            if (d2 < bestD2) { bestD2 = d2; best = tribe; }
        }
        return best;
    }

    /// <summary>Starts a barter voyage of the idle main ship if a village has what the residents lack. Returns true if
    /// the errand started.</summary>
    private bool TryStartNativeBarter(SettlementState home, ShipState ship)
    {
        if (_ai.Memory.TryGetValue(NativeRetryKey, out var retry) && Tick < retry) return false;
        _ai.Memory[NativeRetryKey] = Tick + SimTime.SecondsToTicks(NativeBarterRetrySeconds);
        if (ChooseBarterTribe(home) is not { } tribe) return false;
        StartTask(TaskNatives, ship, $"Residents lack {tribe.OfferResource}: sailing to trade with the {tribe.Name}.");
        _ai.Memory[NativeTaskTribeKey] = tribe.Id;
        if (ship.DockedAtId != home.Id) Issue(new MoveShipCommand([ship.Id], 0, 0, home.Id));
        return true;
    }

    /// <summary>Stage 0: load surplus at home and sail; 1: barter at the village; 2: unload at home.</summary>
    private void ContinueNativeBarter(SettlementState home, ShipState ship)
    {
        var tribeId = (int)_ai.Memory.GetValueOrDefault(NativeTaskTribeKey);
        var tribe = _sim.State.FindNativeTribe(tribeId);
        if (_ai.ShipTaskStage < 2 && (tribe is null || !NativeTradeRules.CheckTribe(_sim, _pid, tribeId, out _, out _, out _).Success))
        {
            _ai.ShipTaskStage = 2;
            Log("Native village gone or hostile: returning home.");
        }
        switch (_ai.ShipTaskStage)
        {
            case 0:
            {
                if (ship.DockedAtId != home.Id)
                {
                    if (ShipIdle(ship)) Issue(new MoveShipCommand([ship.Id], 0, 0, home.Id));
                    return;
                }
                var shipDef = _sim.Content.GetShip(ship.DefId);
                var loaded = new List<string>();
                foreach (var g in NativeTradeRules.Def(_sim).AcceptedGoods)
                {
                    var amount = Math.Min(NativeSurplus(home, tribe!, g) - ship.CargoAmount(g), MaritimeRules.FreeCargoSpace(ship, shipDef, g));
                    if (amount < NativeMinBarter) continue;
                    if (Issue(new LoadCargoCommand(ship.Id, g, amount))) loaded.Add($"{amount} {g}");
                }
                if (loaded.Count > 0) Log($"Loaded {string.Join(", ", loaded)} for the {tribe!.Name}.");
                _ai.ShipTaskStage = 1;
                SailToVillage(ship, tribe!);
                return;
            }
            case 1:
            {
                var def = _sim.Content.GetShip(ship.DefId);
                var hut = _sim.State.Buildings[tribe!.ChiefHutBuildingId];
                if (!NativeTradeRules.CheckShipRange(_sim, ship, def, tribe, hut).Success)
                {
                    if (ShipIdle(ship) && !SailToVillage(ship, tribe)) _ai.ShipTaskStage = 2;
                    return;
                }
                if (!ShipIdle(ship)) return;
                BarterAtVillage(ship, def, tribe);
                _ai.ShipTaskStage = 2;
                Issue(new MoveShipCommand([ship.Id], 0, 0, home.Id));
                return;
            }
            default:
            {
                if (ship.DockedAtId != home.Id)
                {
                    if (ShipIdle(ship)) Issue(new MoveShipCommand([ship.Id], 0, 0, home.Id));
                    return;
                }
                UnloadAll(home, ship);
                EndTask("Native barter voyage done.");
                return;
            }
        }
    }

    /// <summary>Delivers every accepted good the village takes, then picks up the whole credit.</summary>
    private void BarterAtVillage(ShipState ship, ShipDefinition def, NativeTribeState tribe)
    {
        var done = new List<string>();
        foreach (var g in NativeTradeRules.Def(_sim).AcceptedGoods)
        {
            var amount = NativeTradeRules.MaxDelivery(_sim, tribe, g, ship.CargoAmount(g));
            if (amount > 0 && Issue(new DeliverToNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, g, amount))) done.Add($"delivered {amount} {g}");
        }
        var pickup = NativeTradeRules.MaxPickup(_sim, tribe, _pid, MaritimeRules.FreeCargoSpace(ship, def, tribe.OfferResource));
        if (pickup > 0 && Issue(new PickUpFromNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, pickup))) done.Add($"picked up {pickup} {tribe.OfferResource}");
        if (done.Count == 0) _ai.Memory[NativeSkipKeyPrefix + tribe.Id] = Tick + SimTime.SecondsToTicks(NativeSkipSeconds);
        Log(done.Count > 0 ? $"Bartered with the {tribe.Name}: {string.Join(", ", done)}." : $"The {tribe.Name} had nothing to trade.");
    }

    /// <summary>Docks at the village if it has a reachable dock, else sails to the nearest water within barter range of
    /// the chief hut (like a route village stop). Returns false (and skips the village for a while) if unreachable.</summary>
    private bool SailToVillage(ShipState ship, NativeTribeState tribe)
    {
        var dock = new MoveShipCommand([ship.Id], 0, 0, tribe.SettlementId);
        if (_sim.Validate(_pid, dock).Success) return Issue(dock);
        if (VillageWaterTarget(ship, tribe) is { } t)
        {
            var move = new MoveShipCommand([ship.Id], t.X + 0.5, t.Y + 0.5);
            if (_sim.Validate(_pid, move).Success) return Issue(move);
        }
        _ai.Memory[NativeSkipKeyPrefix + tribe.Id] = Tick + SimTime.SecondsToTicks(NativeSkipSeconds);
        Log($"Cannot reach the {tribe.Name} by ship.");
        return false;
    }

    private TilePos? VillageWaterTarget(ShipState ship, NativeTribeState tribe)
    {
        if (!_sim.State.Buildings.TryGetValue(tribe.ChiefHutBuildingId, out var hut)) return null;
        var nav = WaterNavigation.For(_sim);
        if (nav.NearestNavigable(WaterNavigation.TileAt(ship.X, ship.Y), 3) is not { } from) return null;
        var reach = _sim.Content.GetShip(ship.DefId).DockingRange + NativeTradeRules.Def(_sim).ShipRangeMargin;
        var hutDef = _sim.Content.GetBuilding(hut.DefId);
        var (w, h) = Footprint.RotatedSize(hutDef.Footprint.Width, hutDef.Footprint.Height, hut.Rotation);
        var centre = new TilePos(hut.Origin.X + w / 2, hut.Origin.Y + h / 2);
        if (nav.NearestNavigable(centre, (int)Math.Ceiling(reach) + Math.Max(w, h), nav.ComponentOf(from)) is not { } t) return null;
        return NativeTradeRules.DistanceToFootprint(_sim, t.X + 0.5, t.Y + 0.5, hut) <= reach ? t : null;
    }
}
