using System.Globalization;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Pirates;

namespace IslandEconomyRTS.Simulation.Ai;

/// <summary>DD-069 (docs/design/PirateSystem.md, "KI"): the Medium AI reacts to pirates with the same commands as a human
/// and only with what it knows: its own <see cref="PlayerState.PirateIntel"/> (a rumor circle, or the exact revier and
/// nest once Known) and the pirate events addressed to it (raids and plundered ships, recorded per crew and minute in
/// <see cref="AiState.Memory"/> by <see cref="RecordPirateEvents"/>).
/// <list type="bullet">
/// <item>Watchtower: after a raid on one of its settlements it places a watchtower near that Trading Post once
/// unlocked and affordable, at most one per settlement per <see cref="TowerCooldownSeconds"/>; missing tower goods are
/// bought at the trader and shipped there by the main ship.</item>
/// <item>Routes: ships of routes that touch a known (or rumoured) revier load and mount cannons where an own
/// settlement has some; ships with fewer cannons than a wave pirate ship keep "Bei Piraten ergeben" on, armed ones fight.</item>
/// <item>Tribute: when the losses to a Known crew over the last <see cref="LossWindowSeconds"/> exceed its tribute
/// price, the unarmed main ship sails to the nest and pays.</item>
/// <item>Colonies: islands inside a known revier (or a rumor circle) rank lower.</item>
/// </list></summary>
public sealed partial class MediumAi
{
    public const string WatchtowerId = "watchtower";
    /// <summary>How long a raid makes a settlement want a watchtower, and the window of remembered losses.</summary>
    public const double LossWindowSeconds = 1200;
    /// <summary>Earliest next watchtower of the same settlement after one was placed.</summary>
    public const double TowerCooldownSeconds = 900;
    /// <summary>Earliest retry of a tribute trip to the same crew.</summary>
    public const double TributeRetrySeconds = 600;
    /// <summary>Colony ranking penalty for an island inside a Known revier (beats any crop bonus but one).</summary>
    public const double KnownRevierPenalty = 8000;
    /// <summary>Colony ranking penalty for an island inside a rumor circle only.</summary>
    public const double RumorRevierPenalty = 2000;
    private const string TaskTribute = "PirateTribute";
    private const string TaskTowerSupply = "PirateTowerSupply";
    private const string LossKeyPrefix = "pirLoss:";
    private const string RaidKeyPrefix = "pirRaid:";
    private const string TowerKeyPrefix = "pirTower:";
    private const string TributeTryKeyPrefix = "pirTribTry:";
    private const string TaskCrewKey = "pirTaskCrew";
    private const string TaskTargetKey = "pirTaskTarget";

    private static bool IsPirateTask(string task) => task is TaskTribute or TaskTowerSupply;

    /// <summary>Called by <see cref="AiSystem"/> every tick before the decisions: remembers this tick's raids
    /// (<c>pirRaid:settlement</c> = tick) and the value of goods lost to raids and surrenders (<c>pirLoss:crew:minute</c>,
    /// trader buy prices) for every AI player the events are addressed to.</summary>
    internal static void RecordPirateEvents(GameSimulation sim)
    {
        var state = sim.State;
        if (!state.Match.PiratesEnabled || state.AiStates.Count == 0) return;
        var events = sim.PendingEvents;
        for (var i = events.Count - 1; i >= 0 && events[i].Tick == state.Tick; i--)
        {
            var e = events[i];
            if (e.Type is not (SimEventType.PirateRaid or SimEventType.PirateShipPlundered or SimEventType.PirateShipSunk)) continue;
            if (!state.AiStates.TryGetValue(e.PlayerId, out var ai)) continue;
            if (e.Type == SimEventType.PirateRaid) ai.Memory[RaidKeyPrefix + e.EntityId.ToString(CultureInfo.InvariantCulture)] = e.Tick;
            var value = e.Type == SimEventType.PirateShipSunk ? SunkShipValue(sim.Content, e.Message) : GoodsValue(sim.Content, e.Message);
            if (value <= 0) continue;
            var key = LossKey((int)e.Value, e.Tick / SimConstants.TicksPerMinute);
            ai.Memory[key] = ai.Memory.GetValueOrDefault(key) + value;
        }
    }

    private static string LossKey(int crewId, long minute) =>
        LossKeyPrefix + crewId.ToString(CultureInfo.InvariantCulture) + ":" + minute.ToString(CultureInfo.InvariantCulture);

    /// <summary>Value of a "res:amount,res:amount" goods summary at the trader buy prices.</summary>
    private static long GoodsValue(ContentDatabase content, string? summary)
    {
        if (string.IsNullOrEmpty(summary)) return 0;
        long total = 0;
        foreach (var part in summary.Split(','))
        {
            var colon = part.LastIndexOf(':');
            if (colon <= 0 || !int.TryParse(part.AsSpan(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var amount)) continue;
            total += (long)amount * PirateNestRules.GoodValue(content, part[..colon]);
        }
        return total;
    }

    /// <summary>Value of a PirateShipSunk "shipDefId;cargo summary": the ship's build cost (coins + goods at trader buy
    /// prices) plus its cargo.</summary>
    private static long SunkShipValue(ContentDatabase content, string? message)
    {
        if (string.IsNullOrEmpty(message)) return 0;
        var split = message.IndexOf(';');
        var defId = split < 0 ? message : message[..split];
        long total = split < 0 ? 0 : GoodsValue(content, message[(split + 1)..]);
        if (content.FindShip(defId) is { } def)
        {
            total += def.BuildCost.Coins;
            foreach (var g in def.BuildCost.Goods) total += (long)g.Amount * PirateNestRules.GoodValue(content, g.Resource);
        }
        return total;
    }

    /// <summary>Remembered losses to the crew within <see cref="LossWindowSeconds"/>.</summary>
    internal long RecentPirateLosses(int crewId)
    {
        var prefix = LossKeyPrefix + crewId.ToString(CultureInfo.InvariantCulture) + ":";
        var from = (Tick - SimTime.SecondsToTicks(LossWindowSeconds)) / SimConstants.TicksPerMinute;
        long total = 0;
        foreach (var (key, value) in _ai.Memory)
            if (key.StartsWith(prefix, StringComparison.Ordinal)
                && long.TryParse(key.AsSpan(prefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var minute) && minute > from)
                total += value;
        return total;
    }

    /// <summary>One pirate turn (Develop phase, after the ships are armed and before the main ship's errands).</summary>
    internal void ManagePirates(SettlementState home)
    {
        PrunePirateMemory();
        if (!_sim.State.Match.PiratesEnabled) return;
        ManageRouteSafety();
        if (TryStartTribute()) return;
        ManageWatchtowers();
    }

    private void PrunePirateMemory()
    {
        var window = SimTime.SecondsToTicks(LossWindowSeconds);
        var fromMinute = (Tick - window) / SimConstants.TicksPerMinute;
        List<string>? stale = null;
        foreach (var (key, value) in _ai.Memory)
        {
            var old = key.StartsWith(RaidKeyPrefix, StringComparison.Ordinal) ? Tick - value >= window
                : key.StartsWith(LossKeyPrefix, StringComparison.Ordinal)
                    && long.TryParse(key.AsSpan(key.LastIndexOf(':') + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var minute)
                    && minute <= fromMinute;
            if (old) (stale ??= []).Add(key);
        }
        if (stale is null) return;
        foreach (var key in stale) _ai.Memory.Remove(key);
    }

    // ---------------------------------------------------------------- intel

    /// <summary>The danger zones the AI knows (crews in list order): the rumor circle of rumoured crews; for Known crews
    /// the circle around the revier's bounding box, a coarse prefilter before the exact revier test
    /// (<see cref="InZone"/>, <see cref="SegmentInRevier"/>).</summary>
    private List<(int CrewId, double X, double Y, double Radius, bool Known)> PirateZones()
    {
        var zones = new List<(int, double, double, double, bool)>();
        if (_player.PirateIntel is null) return zones;
        foreach (var crew in _sim.State.PirateCrews)
        {
            if (PirateIntelRules.Get(_player, crew.Id) is not { } intel || intel.Level == PirateIntelLevel.None) continue;
            if (crew.Status != PirateCrewStatus.Active || !crew.HasRevier) continue;
            if (intel.Level == PirateIntelLevel.Known)
            {
                var (x, y, r) = PirateIntelRules.RevierCircle(_sim, crew);
                zones.Add((crew.Id, x, y, r, true));
            }
            else
            {
                var (x, y, r) = PirateIntelRules.RumorCircle(_sim, crew, intel);
                zones.Add((crew.Id, x, y, r, false));
            }
        }
        return zones;
    }

    /// <summary>Founding ranking penalty of a point (island anchor) inside a known revier or a rumor circle.</summary>
    internal double PirateIslandPenalty(double x, double y)
    {
        var penalty = 0.0;
        foreach (var z in PirateZones())
        {
            if (!InZone(z, x, y)) continue;
            penalty = Math.Max(penalty, z.Known ? KnownRevierPenalty : RumorRevierPenalty);
        }
        return penalty;
    }

    /// <summary>A Known zone is the crew's real revier (DD-070, <see cref="PirateRevier.IsInRevier(GameSimulation, PirateCrewState, double, double)"/>),
    /// a rumor zone its circle.</summary>
    private bool InZone((int CrewId, double X, double Y, double Radius, bool Known) z, double x, double y)
    {
        if (z.Known && _sim.State.FindPirateCrew(z.CrewId) is { } crew && crew.RevierIslands is not null)
            return PirateRevier.IsInRevier(_sim, crew, x, y);
        var dx = x - z.X;
        var dy = y - z.Y;
        return dx * dx + dy * dy <= z.Radius * z.Radius;
    }

    /// <summary>Tile spacing at which route legs are sampled against a Known revier.</summary>
    private const double RouteSampleStep = 4;

    // ---------------------------------------------------------------- routes

    /// <summary>True if a stop of the route or the straight leg between two stops touches a known pirate zone.</summary>
    internal bool RouteInPirateWaters(TradeRouteState route, List<(int CrewId, double X, double Y, double Radius, bool Known)> zones)
    {
        if (zones.Count == 0 || route.Stops.Count == 0) return false;
        var points = new List<(double X, double Y)>();
        foreach (var stop in route.Stops)
            if (MaritimeRules.TryGetHarbour(_sim, stop.TargetId, out var h)) points.Add((h.DockX, h.DockY));
        if (points.Count == 0) return false;
        foreach (var z in zones)
        {
            var crew = z.Known ? _sim.State.FindPirateCrew(z.CrewId) : null;
            for (var i = 0; i < points.Count; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Count];
                if (SegmentDistance(a.X, a.Y, b.X, b.Y, z.X, z.Y) > z.Radius) continue;
                if (crew?.RevierIslands is null || SegmentInRevier(crew, a, b)) return true;
            }
        }
        return false;
    }

    /// <summary>A stop or a sample every <see cref="RouteSampleStep"/> tiles of the straight leg lies in the revier.</summary>
    private bool SegmentInRevier(PirateCrewState crew, (double X, double Y) a, (double X, double Y) b)
    {
        var length = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
        var steps = Math.Max(1, (int)Math.Ceiling(length / RouteSampleStep));
        for (var s = 0; s <= steps; s++)
        {
            var t = (double)s / steps;
            if (PirateRevier.IsInRevier(_sim, crew, a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t)) return true;
        }
        return false;
    }

    private static double SegmentDistance(double ax, double ay, double bx, double by, double px, double py)
    {
        double dx = bx - ax, dy = by - ay;
        var len2 = dx * dx + dy * dy;
        var t = len2 <= 0 ? 0 : Math.Clamp(((px - ax) * dx + (py - ay) * dy) / len2, 0, 1);
        double cx = ax + t * dx - px, cy = ay + t * dy - py;
        return Math.Sqrt(cx * cx + cy * cy);
    }

    /// <summary>Ships on routes through pirate waters: mount cannons an own settlement they are docked at has; fewer
    /// cannons than a wave pirate ship means "Bei Piraten ergeben" on, else off (fight).</summary>
    private void ManageRouteSafety()
    {
        var zones = PirateZones();
        if (zones.Count == 0) return;
        var fight = Math.Max(1, _sim.Content.Pirates.Wave.MountedCannonsPerShip);
        foreach (var ship in _sim.State.Ships.Values.ToList())
        {
            if (ship.OwnerId != _pid || ship.TradeRouteId == 0 || ship.Health <= 0) continue;
            if (!_sim.State.TradeRoutes.TryGetValue(ship.TradeRouteId, out var route) || !RouteInPirateWaters(route, zones)) continue;
            ArmFromDock(ship);
            var surrender = ship.MountedCannons < fight;
            if (ship.AutoSurrenders == surrender) continue;
            Issue(new SetShipAutoSurrenderCommand([ship.Id], surrender), surrender
                ? $"Route {route.Name} crosses pirate waters: ship {ship.Id} ({ship.MountedCannons} cannons) surrenders to pirates."
                : $"Route {route.Name} crosses pirate waters: ship {ship.Id} fights pirates with {ship.MountedCannons} cannons.");
        }
    }

    private void ArmFromDock(ShipState ship)
    {
        var def = _sim.Content.GetShip(ship.DefId);
        var cannon = NavalCombatSystem.CannonResourceId;
        var room = def.MaxCannons - ship.MountedCannons;
        if (room <= 0 || Settlement(ship.DockedAtId) is not { } dock) return;
        var cargo = ship.CargoAmount(cannon);
        var load = Math.Min(room - cargo, Math.Min(ConstructionRules.Available(dock, cannon), MaritimeRules.FreeCargoSpace(ship, def, cannon)));
        if (load > 0 && Issue(new LoadCargoCommand(ship.Id, cannon, load))) cargo += load;
        var mount = Math.Min(room, cargo);
        if (mount > 0) Issue(new MountCannonsCommand(ship.Id, mount), $"Mounted {mount} cannons on route ship {ship.Id} against pirates.");
    }

    // ---------------------------------------------------------------- tribute

    /// <summary>Sends the main ship to pay tribute to the first Known crew (list order) whose recent losses exceed its
    /// price. Returns true if a trip started.</summary>
    private bool TryStartTribute()
    {
        if (_player.PirateIntel is null) return false;
        foreach (var crew in _sim.State.PirateCrews)
        {
            if (PirateIntelRules.Get(_player, crew.Id)?.Level != PirateIntelLevel.Known) continue;
            if (crew.Status != PirateCrewStatus.Active || PirateNestRules.NestSettlement(_sim.State, crew) is not { } nest) continue;
            if (crew.HasTributeFrom(_pid, Tick)) continue;
            var tryKey = TributeTryKeyPrefix + crew.Id.ToString(CultureInfo.InvariantCulture);
            if (_ai.Memory.TryGetValue(tryKey, out var retry) && Tick < retry) continue;
            var losses = RecentPirateLosses(crew.Id);
            var price = PirateVisitRules.TributePrice(_sim, _pid);
            if (losses <= price) continue;
            var name = _sim.Content.Pirates.FindCrew(crew.DefId)?.Name ?? crew.DefId;
            if (_player.Treasury < price + _diff.ReserveCoins / 4)
            {
                LogThrottled("tribcoins:" + crew.Id, $"Tribute to {name} ({price}) would pay off (losses {losses}) but coins are short.", 120);
                continue;
            }
            var ship = MainShip();
            if (ship is null || _ai.ShipTask.Length > 0 || ship.Health <= 0) continue;
            if (ship.MountedCannons > 0 && !Issue(new MountCannonsCommand(ship.Id, -ship.MountedCannons))) continue;
            if (!MaritimeRules.TryGetHarbour(_sim, nest.Id, out var harbour)) continue;
            var move = new MoveShipCommand([ship.Id], harbour.DockX, harbour.DockY);
            if (!_sim.Validate(_pid, move).Success) continue;
            _ai.Memory[tryKey] = Tick + SimTime.SecondsToTicks(TributeRetrySeconds);
            _ai.Memory[TaskCrewKey] = crew.Id;
            StartTask(TaskTribute, ship, $"Losses to {name} ({losses}) exceed the tribute ({price}): sailing to their nest.");
            Issue(move);
            return true;
        }
        return false;
    }

    private void ContinueTribute(ShipState ship)
    {
        var crewId = (int)_ai.Memory.GetValueOrDefault(TaskCrewKey);
        if (_sim.State.FindPirateCrew(crewId) is not { Status: PirateCrewStatus.Active } crew
            || PirateIntelRules.Get(_player, crewId)?.Level != PirateIntelLevel.Known
            || PirateNestRules.NestSettlement(_sim.State, crew) is not { } nest
            || !MaritimeRules.TryGetHarbour(_sim, nest.Id, out var harbour))
        {
            EndTask("Tribute trip abandoned: the nest is gone.");
            return;
        }
        if (crew.HasTributeFrom(_pid, Tick))
        {
            EndTask();
            return;
        }
        var pay = new PayPirateTributeCommand(ship.Id, crewId);
        var check = _sim.Validate(_pid, pay);
        if (check.Success)
        {
            var name = _sim.Content.Pirates.FindCrew(crew.DefId)?.Name ?? crew.DefId;
            Issue(pay, $"Paid tribute to {name}.");
            EndTask();
            return;
        }
        if (check.Reason is CommandRejectReason.InsufficientFunds or CommandRejectReason.NotFound)
        {
            EndTask($"Tribute trip abandoned ({check}).");
            return;
        }
        if (ship.MountedCannons > 0) Issue(new MountCannonsCommand(ship.Id, -ship.MountedCannons));
        if (ShipIdle(ship)) Issue(new MoveShipCommand([ship.Id], harbour.DockX, harbour.DockY));
    }

    // ---------------------------------------------------------------- watchtower

    /// <summary>A watchtower for the first raided own settlement (id order) that wants one: placed when the goods are
    /// there, else the main ship fetches them from the trader.</summary>
    private void ManageWatchtowers()
    {
        if (_sim.Content.FindBuilding(WatchtowerId) is not { } def) return;
        foreach (var (key, raidTick) in _ai.Memory.Where(kv => kv.Key.StartsWith(RaidKeyPrefix, StringComparison.Ordinal)).ToList())
        {
            if (!int.TryParse(key.AsSpan(RaidKeyPrefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sid)) continue;
            if (Settlement(sid) is not { } s || !TowerWanted(s, def, raidTick)) continue;
            if (!Unlocked(s, def))
            {
                LogThrottled("towerlock:" + s.Id, $"{s.Name} was raided, but the watchtower is not unlocked yet.", 300);
                continue;
            }
            if (_player.Treasury - def.BuildCost.Coins < _diff.ReserveCoins / 4)
            {
                LogThrottled("towercoins:" + s.Id, $"{s.Name} was raided: not enough coins for a watchtower.", 120);
                continue;
            }
            if (MissingTowerGoods(s, def).Count == 0)
            {
                if (TryBuild(s, new SiteRequest(def.Id)))
                {
                    _ai.Memory[TowerKeyPrefix + s.Id.ToString(CultureInfo.InvariantCulture)] = Tick;
                    Log($"Raided by pirates: building a watchtower in {s.Name}.");
                }
                return;
            }
            TryStartTowerSupply(s, def);
            return;
        }
    }

    /// <summary>Raided after the last tower placement, no tower of the settlement under construction, cooldown over.</summary>
    private bool TowerWanted(SettlementState s, BuildingDefinition def, long raidTick)
    {
        if (_ai.Memory.TryGetValue(TowerKeyPrefix + s.Id.ToString(CultureInfo.InvariantCulture), out var placed)
            && (raidTick <= placed || Tick - placed < SimTime.SecondsToTicks(TowerCooldownSeconds))) return false;
        foreach (var b in _sim.State.Buildings.Values)
            if (b.SettlementId == s.Id && b.DefId == def.Id && !b.IsRuin && b.Construction != ConstructionState.Completed) return false;
        return true;
    }

    private static List<(string Resource, int Amount)> MissingTowerGoods(SettlementState s, BuildingDefinition def)
    {
        var missing = new List<(string, int)>();
        foreach (var g in def.BuildCost.Goods)
        {
            var have = ConstructionRules.Available(s, g.Resource);
            if (have < g.Amount) missing.Add((g.Resource, g.Amount - have));
        }
        return missing;
    }

    private void TryStartTowerSupply(SettlementState s, BuildingDefinition def)
    {
        var ship = MainShip();
        var traderId = TraderId();
        if (ship is null || _ai.ShipTask.Length > 0 || traderId == 0)
        {
            LogThrottled("towergoods:" + s.Id, $"{s.Name} was raided: waiting for watchtower goods.", 120);
            return;
        }
        _ai.Memory[TaskTargetKey] = s.Id;
        StartTask(TaskTowerSupply, ship, $"Raided by pirates: fetching watchtower goods for {s.Name} from the trader.");
        Issue(new MoveShipCommand([ship.Id], 0, 0, traderId));
    }

    private void ContinueTowerSupply(ShipState ship)
    {
        if (Settlement((int)_ai.Memory.GetValueOrDefault(TaskTargetKey)) is not { } s || _sim.Content.FindBuilding(WatchtowerId) is not { } def)
        {
            EndTask("Watchtower supply abandoned: the settlement is gone.");
            return;
        }
        if (_ai.ShipTaskStage == 0)
        {
            var traderId = TraderId();
            if (ship.DockedAtId != traderId)
            {
                if (ShipIdle(ship)) Issue(new MoveShipCommand([ship.Id], 0, 0, traderId));
                return;
            }
            var trader = _sim.State.Traders[traderId];
            var shipDef = _sim.Content.GetShip(ship.DefId);
            var spare = _player.Treasury - def.BuildCost.Coins - _diff.ReserveCoins / 4;
            var bought = new List<string>();
            foreach (var (res, need) in MissingTowerGoods(s, def))
            {
                if (MaritimeRules.TraderGood(_sim, trader, res) is not { BuyPrice: > 0 } good) continue;
                var amount = Math.Min(need - ship.CargoAmount(res), trader.Stock.GetOrDefault(res));
                amount = Math.Min(amount, MaritimeRules.FreeCargoSpace(ship, shipDef, res));
                amount = Math.Min(amount, Math.Max(0, spare) / good.BuyPrice);
                if (amount <= 0) continue;
                if (Issue(new BuyGoodsCommand(ship.Id, res, amount)))
                {
                    bought.Add($"{amount} {res}");
                    spare -= amount * good.BuyPrice;
                }
            }
            Log(bought.Count > 0 ? $"Bought {string.Join(", ", bought)} for the watchtower in {s.Name}." : "Trader had no watchtower goods.");
            _ai.ShipTaskStage = 1;
            Issue(new MoveShipCommand([ship.Id], 0, 0, s.Id));
            return;
        }
        if (ship.DockedAtId != s.Id)
        {
            if (ShipIdle(ship)) Issue(new MoveShipCommand([ship.Id], 0, 0, s.Id));
            return;
        }
        foreach (var g in def.BuildCost.Goods)
        {
            var amount = Math.Min(ship.CargoAmount(g.Resource), ConstructionRules.FreeCapacity(s, g.Resource));
            if (amount > 0) Issue(new UnloadCargoCommand(ship.Id, g.Resource, amount));
        }
        EndTask($"Unloaded watchtower goods in {s.Name}.");
    }

    private void ContinuePirateTask(ShipState ship)
    {
        if (_ai.ShipTask == TaskTribute) ContinueTribute(ship);
        else ContinueTowerSupply(ship);
    }
}
