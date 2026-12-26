using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI.Guide;

/// <summary>Goods the ship takes along to a new island.</summary>
public readonly record struct GuideCargo(string Good, int Have, int Need);

/// <summary>DD-130: part 2 of the guide, from the needs of the Settlers to the first Citizen house. Three rules hold in every
/// step: a building is only asked for when it is unlocked (else the town grows first), when there is land for it (else another Marketplace
/// comes first) and when the taxes pay for it (else something that earns coins comes first).</summary>
public sealed partial class GuideProgress
{
    /// <summary>Free tiles in the settlement below which another Marketplace is due.</summary>
    public const int MinFreeLand = 90;

    /// <summary>Foresters a town of this size needs.</summary>
    private const int ForesterGoal = 2;

    /// <summary>Foresters at most when wood keeps running out.</summary>
    private const int MaxForesters = 4;

    /// <summary>The ship is only loaded when at least this much of a good is there.</summary>
    private const int LoadAtOnce = 10;

    /// <summary>Fields at least, also when nobody uses up the good yet.</summary>
    private const int MinFields = 6;

    private const string SheepFarm = "sheep_farm", Weaver = "weaver", Quarry = "quarry", Stonemason = "stonemason", Cloth = "cloth", Bricks = "bricks";

    private GuideEconomy _economy = null!;
    private GuideCrops _crops = null!;
    private IReadOnlyList<GuidePlot> _plan = [];

    /// <summary>First step of part 2.</summary>
    public const GuideStep PartTwo = GuideStep.Cloth;

    /// <summary>Where <see cref="PartTwo"/> starts in <see cref="Steps"/>.</summary>
    public int PartTwoIndex => _steps.TakeWhile(s => s != PartTwo).Count();

    /// <summary>What the ship still has to load for the next island, empty when nothing is missing.</summary>
    public IReadOnlyList<GuideCargo> Cargo { get; private set; } = [];

    /// <summary>What the trade route still has to load and where. One ship sails to all of them.</summary>
    public IReadOnlyList<(int Settlement, string Good)> RouteLoads { get; private set; } = [];

    /// <summary>Route of the player that already carries the first good of <see cref="RouteLoads"/> but has no ship, 0 for none.</summary>
    public int RouteWithoutShip { get; private set; }

    /// <summary>What grows where, as far as the player knows.</summary>
    public IReadOnlyList<GuidePlot> Plan => _plan;

    /// <summary>Water in front of the closest unknown island.</summary>
    public TilePos? NextWater => _crops.NextUnknown()?.Water;

    private static bool NeedsColonySteps(GuideStep s) => s is GuideStep.Explore or GuideStep.Colony or GuideStep.Route;

    /// <summary>Steps that drop out when the home island grows everything.</summary>
    private void FitSteps()
    {
        var island = Settlement() is { } home ? Sim.Map.GetIsland(home.IslandId) : null;
        if (island is null || island.Id == _fitted) return;
        _fitted = island.Id;
        if (_crops.NeedsColony(island)) return;
        var current = Finished ? (GuideStep?)null : Current;
        _steps.RemoveAll(NeedsColonySteps);
        _index = current is { } c ? Math.Max(0, _steps.FindIndex(s => s >= c)) : _steps.Count;
    }

    private string _fitted = "";

    private void PlanCrops()
    {
        _plan = _crops.Plan();
        Sites.ColonyIsland = Settlement() is null ? null : _plan.FirstOrDefault(p => p.Settlement is null)?.Island.Id;
    }

    private bool IsDoneInPartTwo(GuideStep step) => Settlement() is not null && step switch
    {
        GuideStep.Cloth => Buildings(SheepFarm).Count(IsReady) >= FarmGoal && Buildings(Weaver).Any(b => IsReady(b) && b.IsRoadConnected && Sites.IsFed(b)),
        GuideStep.Chapel => Served(ServiceOf("chapel")),
        GuideStep.Settlers => Settlers() >= Unlock("fire_station"),
        GuideStep.FireStation => Working("fire_station"),
        GuideStep.Bricks => Working(Stonemason) && MakesBricks() || BuyBricks && Own().Any(s => OfferWorks(s, Bricks)),
        GuideStep.Land => Buildings(MarketId).Count(b => IsReady(b) && b.IsRoadConnected && AtHome(b)) >= 2 || !HasSite(MarketId),
        GuideStep.Grow => Settlers() >= Unlock("tavern") && _economy.Supply(Food) >= _economy.Demand(Food) && Buildings(Forester).Count(IsReady) >= ForesterGoal,
        GuideStep.Tavern => Served(ServiceOf("chapel"), ServiceOf("tavern")),
        GuideStep.Explore => _crops.Missing.Count == 0 || _crops.NextUnknown() is null,
        GuideStep.Colony => _plan.All(p => p.Settlement is not null),
        GuideStep.Crops => _plan.Count > 0 && _plan.All(p => p.Settlement is not null && Runs(p)),
        GuideStep.Route => Imports().All(p => Shipped(p, out _)),
        GuideStep.School => Served(ServiceOf("chapel"), ServiceOf("tavern"), ServiceOf("school")),
        GuideStep.Citizens => Houses().Any(b => TierOrder(b) > _second.Order),
        _ => false,
    };

    private string TitleInPartTwo(GuideStep step) => step switch
    {
        GuideStep.Cloth => "Make cloth",
        GuideStep.Chapel => $"Build a {Name("chapel")}",
        GuideStep.Settlers => $"Grow to {Unlock("fire_station")} {_second.Name}",
        GuideStep.FireStation => "Guard against fire",
        GuideStep.Bricks => "Get bricks",
        GuideStep.Land => "Gain more land",
        GuideStep.Grow => $"Grow to {Unlock("tavern")} {_second.Name}",
        GuideStep.Tavern => $"Build a {Name("tavern")}",
        GuideStep.Explore => "Explore other islands",
        GuideStep.Colony => "Settle another island",
        GuideStep.Crops => "Grow new goods",
        GuideStep.Route => "Set up a trade route",
        GuideStep.School => $"Build a {Name("school")}",
        _ => $"Welcome the first {_third.Name}",
    };

    private GuideView DescribePartTwo(GuideStep step) => step switch
    {
        GuideStep.Cloth => ClothView(),
        GuideStep.Chapel => ServiceView(step, "chapel", $"{_second.Name} want a {Name("chapel")} close to their houses. It makes them happier, and without it no house can move up later."),
        GuideStep.Settlers => GrowView(step, Unlock("fire_station"),
            $"Every upgraded house holds up to {_second.MaxResidentsPerResidence} {_second.Name}, and they pay more taxes than {_first.Name}. More of them unlock new buildings."),
        GuideStep.FireStation => Building(step, "fire_station",
            $"Now and then a house catches fire. A {Name("fire_station")} sends its cart to every building in its reach and puts the fire out."),
        GuideStep.Bricks => BricksView(),
        GuideStep.Land => Building(step, MarketId,
            $"You may only build inside your border. A second {Name(MarketId)} at its edge moves the border outwards and supplies the houses around it.", second: true),
        GuideStep.Grow => GrowView(step, Unlock("tavern"),
            $"A bigger town needs more of everything. Keep an eye on food and wood while you build more houses and upgrade them."),
        GuideStep.Tavern => ServiceView(step, "tavern", $"{_second.Name} like to meet in a {Name("tavern")}. It should reach the same houses as the {Name("chapel")}."),
        GuideStep.Explore => ExploreView(),
        GuideStep.Colony => ColonyView(),
        GuideStep.Crops => CropsView(),
        GuideStep.Route => RouteView(),
        GuideStep.School => ServiceView(step, "school", $"The last building your {_second.Name} ask for is a {Name("school")}. Its reach is small, so place it among the houses."),
        _ => CitizensView(),
    };

    // ---------------------------------------------------------------- the steps

    private GuideView ClothView()
    {
        var farms = Buildings(SheepFarm).ToList();
        var weaver = Buildings(Weaver).OrderByDescending(Sites.IsFed).FirstOrDefault();
        var tasks = new[]
        {
            new GuideTask($"Build {FarmGoal} {Name(SheepFarm)}s", Count(farms.Count, FarmGoal), farms.Count >= FarmGoal),
            new GuideTask($"Build a {Name(Weaver)}", "", weaver is not null),
            new GuideTask($"Connect the {Name(Weaver)} by road", "", weaver is { IsRoadConnected: true }),
        };
        var (hint, target) = farms.Count < FarmGoal ? Ask(SheepFarm) : weaver is null ? Ask(Weaver) : Finish(farms.Append(weaver));
        if (weaver is not null && target.Kind == GuideTargetKind.None && !Sites.IsFed(weaver)) (hint, target) = Closer(Weaver, SheepFarm);
        return new GuideView(Title(GuideStep.Cloth),
            $"{_second.Name} need cloth. {FarmGoal} {Name(SheepFarm)}s on open grass give the wool for one {Name(Weaver)}, whose carriers fetch it.", tasks, hint, target);
    }

    /// <summary>A workshop stands where it gets no goods from its producers.</summary>
    private (string Hint, GuideTarget Target) Closer(string shop, string producer, SettlementState? where = null)
    {
        var (hint, target) = Ask(shop, where);
        return ($"Your {Name(shop)} cannot reach the {Name(producer)}. {(hint.Length > 0 ? hint : "Build another one at the marked place.")}", target);
    }

    private GuideView ServiceView(GuideStep step, string defId, string body)
    {
        var def = Sim.Content.GetBuilding(defId);
        var tasks = new List<GuideTask>();
        if (def.Unlock is { } u) tasks.Add(new GuideTask($"{u.MinResidents} {Sim.Content.GetTier(u.TierId).Name}", Count(Settlers(), u.MinResidents), Settlers() >= u.MinResidents));
        var built = Buildings(defId).ToList();
        tasks.Add(new GuideTask($"Place a {def.Name} near your houses", "", built.Count > 0));
        var waiting = built.Where(b => !IsReady(b) || !b.IsRoadConnected).ToList();
        tasks.Add(new GuideTask("Connect it by road", "", built.Count > 0 && waiting.Count == 0));
        // Built where it does not reach the houses that have the other services: one more in the right place.
        var (hint, target) = waiting.Count > 0 ? Finish(waiting) : Ask(defId);
        if (built.Count > 0 && waiting.Count == 0 && target.Kind == GuideTargetKind.Build)
            hint = $"No house gets all services yet. Build another {def.Name} at the marked place, where it reaches the same houses.";
        return new GuideView(Title(step), body, tasks, hint, target);
    }

    private GuideView GrowView(GuideStep step, int goal, string body)
    {
        var settlers = Settlers();
        var tasks = new List<GuideTask> { new($"{_second.Name}", Count(settlers, goal), settlers >= goal) };
        if (step == GuideStep.Grow)
        {
            double food = _economy.Supply(Food), need = _economy.Demand(Food);
            tasks.Add(new GuideTask("Food per minute", $"{Num(food)} / {Num(need)}", food >= need));
            var foresters = Buildings(Forester).Count();
            tasks.Add(new GuideTask($"{Name(Forester)}s", Count(foresters, ForesterGoal), foresters >= ForesterGoal));
        }
        var (hint, target) = step == GuideStep.Grow && Buildings(Forester).Count() < ForesterGoal ? Ask(Forester)
            : settlers >= goal && Buildings(Forester).FirstOrDefault(b => !IsReady(b)) is { } last ? Finish([last]) : Growth(goal);
        return new GuideView(Title(step), body, tasks, hint, target);
    }

    private GuideView BricksView()
    {
        if (BuyBricks)
            return OfferView(GuideStep.Bricks, Bricks, $"Better buildings are made of bricks. Your island has no mountain edge for a {Name(Quarry)}, so buy them like the tools.");
        var quarry = Buildings(Quarry).OrderByDescending(IsReady).FirstOrDefault();
        var mason = Buildings(Stonemason).OrderByDescending(b => QuarryRules.Way(Sim, b) is not null).FirstOrDefault();
        var tasks = new[]
        {
            new GuideTask($"Build a {Name(Quarry)} at a mountain", "", quarry is not null),
            new GuideTask($"Build a {Name(Stonemason)} next to it", "", mason is not null),
            new GuideTask($"Connect the {Name(Stonemason)} by road", "", mason is { IsRoadConnected: true }),
        };
        var (hint, target) = quarry is null ? Ask(Quarry) : !IsReady(quarry) ? Finish([quarry]) : mason is null ? Ask(HasSite(Stonemason) || !HasSite(Quarry) ? Stonemason : Quarry) : Finish([mason]);
        if (mason is not null && target.Kind == GuideTargetKind.None && IsReady(mason) && !MakesBricks()) (hint, target) = MoreBricks("");
        return new GuideView(Title(GuideStep.Bricks),
            $"Better buildings are made of bricks. A {Name(Quarry)} opens the mountain, a {Name(Stonemason)} nearby cuts the stone.", tasks, hint, target);
    }

    private GuideView ExploreView()
    {
        var tasks = _crops.Missing.Select(g => new GuideTask($"An island for {string.Join(" or ", g.Select(x => GoodName(x).ToLowerInvariant()))}", "", false)).ToList();
        foreach (var p in _plan) tasks.Add(new GuideTask($"{GoodName(p.Crop.Good)}: {p.Island.Name}", "", true));
        var (hint, target) = ("", default(GuideTarget));
        var ship = OwnShips().FirstOrDefault();
        if (ship is null) hint = "You have no ship left to explore with.";
        else if (_crops.NextUnknown() is { } next)
        {
            var sailing = ship.Orders.Count > 0;
            hint = sailing ? "Your ship is on its way. An island shows what grows there as soon as you are close to it."
                : "Select your ship and right click the water next to the marked island.";
            if (!sailing) target = new GuideTarget(GuideTargetKind.Explore, next.Island.Id, ship.Id);
        }
        return new GuideView(Title(GuideStep.Explore),
            $"Your {_second.Name} ask for goods that do not grow on your island. Sail to unknown islands to find out what their soil is good for.", tasks, hint, target);
    }

    private GuideView ColonyView()
    {
        var core = Sim.Content.SettlementCoreBuilding;
        var plots = _plan.Where(p => p.Settlement is null).ToList();
        if (plots.Count == 0) return new GuideView(Title(GuideStep.Colony), "No known island is good for the goods you still need.", [], "", default);
        var island = plots[0].Island;
        plots = plots.Where(p => p.Island.Id == island.Id).ToList();
        var buildings = plots.SelectMany(p => p.Crop.Buildings).Prepend(core).ToList();
        var ship = OwnShips().FirstOrDefault();
        var cargo = CargoFor(buildings, ship, null);
        var tasks = cargo.Select(c => new GuideTask($"Load {GoodName(c.Good).ToLowerInvariant()}", $"{Math.Min(c.Have, c.Need)} / {c.Need} t", c.Have >= c.Need)).ToList();
        tasks.Add(new GuideTask($"Found a {core.Name} on {island.Name}", "", false));
        var goods = string.Join(" and ", plots.Select(p => GoodName(p.Crop.Good).ToLowerInvariant()));
        string hint;
        var target = default(GuideTarget);
        if (ship is null) hint = "You have no ship left to settle another island with.";
        else if (ship.Orders.Any(o => o.Kind == ShipOrderKind.FoundSettlement)) hint = "Your ship is on its way and founds the settlement when it arrives.";
        else if (!_economy.CanRun([.. buildings])) (hint, target) = Earn($"The new settlement costs {Num(buildings.Sum(b => b.UpkeepPerMinute))} coins per minute.");
        else if (cargo.Any(c => c.Have < c.Need)) (hint, target) = Load(ship, cargo);
        else (hint, target) = ($"Everything is on board. Select your ship, press Found settlement and click the marked coast of {island.Name}.", new GuideTarget(GuideTargetKind.Found, Entity: ship.Id));
        return new GuideView(Title(GuideStep.Colony),
            $"{island.Name} is good for {goods}. Take the material for the {core.Name} and the first buildings along, there is nothing on the island yet.", tasks, hint, target);
    }

    private GuideView CropsView()
    {
        var tasks = new List<GuideTask>();
        (string Hint, GuideTarget Target)? next = null;
        foreach (var p in _plan)
        {
            var crop = Sim.Content.FindCrop(p.Crop.Farm.Harvest!.Crop!)!;
            var farm = p.Settlement is null ? null : In(p.Settlement, p.Crop.Farm.Id);
            var shop = p.Settlement is null || p.Crop.Workshop is null ? null : In(p.Settlement, p.Crop.Workshop.Id);
            tasks.Add(new GuideTask($"{p.Crop.Farm.Name} on {p.Island.Name}", "", farm is not null));
            var fields = farm is null ? 0 : Fields(farm);
            var goal = farm is null ? MinFields : FieldGoal(p, farm);
            tasks.Add(new GuideTask($"Plant {GoodName(crop.Resource).ToLowerInvariant()} around it", farm is null ? "" : Count(fields, goal), farm is not null && fields >= goal));
            if (p.Crop.Workshop is { } w) tasks.Add(new GuideTask($"{w.Name} next to it, with a road", "", shop is { IsRoadConnected: true }));
            if (next is not null || p.Settlement is not { } s) continue;
            if (farm is null) next = Ask(p.Crop.Farm.Id, s);
            else if (fields < goal) next = Plant(farm, crop, s);
            else if (p.Crop.Workshop is { } work && shop is null) next = Ask(work.Id, s);
            else if (!Runs(p)) next = Finish(shop is null ? [farm] : [farm, shop]) is { Target.Kind: GuideTargetKind.None, Hint: "" } && p.Crop.Workshop is { } far
                ? Closer(far.Id, p.Crop.Farm.Id, s) : Finish(shop is null ? [farm] : [farm, shop]);
        }
        foreach (var gone in _crops.Missing) tasks.Add(new GuideTask($"No known island grows {string.Join(" or ", gone.Select(x => GoodName(x).ToLowerInvariant()))}", "", false));
        var goods = string.Join(" and ", _plan.Select(p => GoodName(p.Crop.Good).ToLowerInvariant()));
        return new GuideView(Title(GuideStep.Crops),
            $"Now make {goods}. A plantation harvests only fields that you plant around it. The first harvest takes some minutes.", tasks, next?.Hint ?? "", next?.Target ?? default);
    }

    private GuideView RouteView()
    {
        if (Settlement() is not { } home) return new GuideView(Title(GuideStep.Route), "A ship on a trade route sails on its own.", [], "You have no settlement.", default);
        var tasks = new List<GuideTask>();
        var loads = new List<(int Settlement, string Good)>();
        GuidePlot? open = null;
        var idle = 0;
        var assigned = true;
        foreach (var p in Imports())
        {
            var done = Shipped(p, out var route);
            if (!done) loads.Add((p.Settlement!.Id, p.Crop.Good));
            tasks.Add(new GuideTask($"Load {GoodName(p.Crop.Good).ToLowerInvariant()} on {p.Island.Name}, unload it at {home.Name}", "", route is not null));
            if (!done && open is null) (open, idle) = (p, route?.Id ?? 0);
            assigned &= route is { ShipIds.Count: > 0 };
        }
        tasks.Add(new GuideTask("Assign your ship to the route", "", assigned && open is null));
        (RouteLoads, RouteWithoutShip) = (loads, idle);
        return new GuideView(Title(GuideStep.Route),
            $"A ship on a trade route sails on its own. Give it {(tasks.Count > 2 ? "a stop on every island" : "one stop")} where it loads and one at {home.Name} where it unloads.", tasks,
            open is null ? "" : idle == 0 ? "Select your ship, press the route button and follow the arrow." : "The route is ready. Select your ship and assign it.",
            open is { Settlement: { } s } ? new GuideTarget(GuideTargetKind.Route, open.Crop.Good, OwnShips().FirstOrDefault()?.Id ?? 0, s.Id) : default);
    }

    private GuideView CitizensView()
    {
        var up = _second.Upgrade!;
        var house = Houses().Where(b => b.Residence!.TierId == _second.Id && IsReady(b))
            .OrderBy(b => _second.Needs.Count(n => n.RequiredForUpgrade && !PopulationRules.IsNeedMet(Sim, b.Residence!, n.Target)))
            .ThenByDescending(b => b.Residence!.Residents).ThenBy(b => b.Id).FirstOrDefault();
        var tasks = new List<GuideTask>();
        var (hint, target) = Growth(Unlock("school"));
        if (house is not null)
        {
            var r = house.Residence!;
            tasks.Add(new GuideTask("Residents in the house", Count(r.Residents, up.MinResidents), r.Residents >= up.MinResidents));
            foreach (var need in _second.Needs.Where(n => n.RequiredForUpgrade)) tasks.Add(new GuideTask(NeedName(need), "", PopulationRules.IsNeedMet(Sim, r, need.Target)));
            var blockers = PopulationRules.GetUpgradeBlockers(Sim, house);
            target = new GuideTarget(GuideTargetKind.Upgrade, Entity: house.Id);
            hint = "";
            if (blockers == UpgradeBlockers.None) hint = "This house is ready. Select it and press Upgrade.";
            else if (blockers.HasFlag(UpgradeBlockers.NeedsUnmet))
            {
                var late = Imports().FirstOrDefault(p => Settlement()!.GetAmount(p.Crop.Good) == 0);
                (hint, target) = Fix(_second.Needs.Where(n => n.RequiredForUpgrade && !PopulationRules.IsNeedMet(Sim, r, n.Target)).Select(n => n.Target).ToHashSet())
                    ?? (late is null ? "A need is not met yet. It is checked once a minute." : $"Wait until your ship brings {GoodName(late.Crop.Good).ToLowerInvariant()}. Fields need some minutes to ripen.", target);
            }
            else if (Afford(up.Cost) is { } missing) (hint, target) = missing;
            else if (blockers.HasFlag(UpgradeBlockers.MaterialLocked)) hint = $"Your {Name(Sim.Content.SettlementCoreBuilding.Id)} keeps building material back. Switch that off there.";
            else if (blockers.HasFlag(UpgradeBlockers.LowHappiness)) hint = "The people are not happy enough yet. That takes a few minutes, lower taxes in Finance help.";
            else if (blockers.HasFlag(UpgradeBlockers.NotEnoughResidents)) hint = "Wait until the house is full. Somebody moves in every minute.";
        }
        tasks.Add(new GuideTask($"Upgrade to a {Name(_third.ResidenceBuildingId)}", "", false));
        return new GuideView(Title(GuideStep.Citizens),
            $"All needs met, a full house and good spirits: then {_second.Name} become {_third.Name}. One upgrade costs {Cost(up.Cost)}.", tasks, hint, target);
    }

    // ---------------------------------------------------------------- the three rules

    /// <summary>How to get a building: unlock it, make room, earn the coins for it, get the material, then build it.</summary>
    private (string Hint, GuideTarget Target) Ask(string defId, SettlementState? where = null)
    {
        var home = Settlement();
        var s = where ?? home;
        if (s is null || home is null) return ("You have no settlement.", default);
        var def = Sim.Content.GetBuilding(defId);
        if (!ConstructionRules.IsUnlocked(Sim, _player, def) && def.Unlock is { } u)
        {
            var (grow, how) = Growth(u.MinResidents);
            return ($"The {def.Name} needs {u.MinResidents} {Sim.Content.GetTier(u.TierId).Name}. {grow}".TrimEnd(), how);
        }
        var market = def.Id == MarketId;
        if (s.Id == home.Id && Current > GuideStep.Market && LandShort(def))
        {
            if (Buildings(MarketId).FirstOrDefault(b => AtHome(b) && (!IsReady(b) || !b.IsRoadConnected)) is { } coming) return Finish([coming]);
            var why = "Your land gets short. Another Marketplace at your border gives you more.".Replace("Marketplace", Name(MarketId));
            // More land is worth it even while the taxes lag behind a little, houses need it to earn more.
            if (_economy.Balance() >= 0 && _economy.Treasury - Sim.Content.GetBuilding(MarketId).BuildCost.Coins >= GuideEconomy.Reserve)
                return Afford(Sim.Content.GetBuilding(MarketId).BuildCost) ?? (why, new GuideTarget(GuideTargetKind.Build, MarketId));
        }
        else if (Current > GuideStep.Taxes && def.Id is not Fisherman && !def.IsResidence && !_economy.CanRun(def))
            return Earn($"The {def.Name} costs {Num(def.UpkeepPerMinute)} coins per minute.");
        if (Afford(def.BuildCost, s) is { } missing) return missing;
        if (!Sites.HasSite(defId, s, tight: true))
        {
            if (!market && Sites.HasSite(MarketId, s, tight: true)) return Ask(MarketId, s);
            return ($"There is no place left for a {def.Name}. Demolish something you need less.", default);
        }
        return ("", new GuideTarget(GuideTargetKind.Build, defId, Settlement: s.Id == home.Id ? 0 : s.Id));
    }

    private (string Hint, GuideTarget Target) Earn(string why)
    {
        var (hint, target) = Current > GuideStep.Cloth ? Growth(Settlers() + _second.MaxResidentsPerResidence) : MorePioneers();
        return ($"{why} You need more taxes first. {hint}".TrimEnd(), target);
    }

    /// <summary>Without cloth nobody moves in with the <see cref="_second"/>, so only more houses bring more taxes.</summary>
    private (string Hint, GuideTarget Target) MorePioneers()
    {
        if (Fix([Food]) is { } food) return food;
        var houses = Houses();
        if (houses.FirstOrDefault(b => !b.IsRoadConnected) is { } lost) return Finish([lost]);
        if (houses.Exists(b => b.Residence!.TierId == _first.Id && b.Residence.Residents < b.Residence.MaxResidents)) return ("Wait until your houses are full.", default);
        var (hint, target) = Ask(_first.ResidenceBuildingId);
        return (hint.Length > 0 ? hint : "Build more houses. The marked places are close to everything your people need.", target);
    }

    /// <summary>What brings more wood: another forester, then a buy offer.</summary>
    private (string Hint, GuideTarget Target) MoreWood(string need)
    {
        var foresters = Buildings(Forester).ToList();
        if (foresters.Find(b => !IsReady(b) || !b.IsRoadConnected) is { } coming && Finish([coming]) is var (what, how)) return ($"{need} {what}", how);
        var def = Sim.Content.GetBuilding(Forester);
        if (Current > GuideStep.Taxes && foresters.Count < MaxForesters && _economy.CanRun(def) && HasSite(Forester)
            && def.BuildCost.Goods.All(g => ConstructionRules.Available(Settlement()!, g.Resource) >= g.Amount))
            return ($"{need} Another {def.Name} at the marked forest brings more.", new GuideTarget(GuideTargetKind.Build, Forester));
        if (Current > GuideStep.Tools && Sells(Wood) && !OfferWorks(Settlement()!, Wood))
            return ($"{need} Set a buy offer for some.", new GuideTarget(GuideTargetKind.BuyOffer, Wood, Settlement()!.Id));
        return ($"{need} Wait for the {def.Name}.", default);
    }

    /// <summary>The next thing that brings more <see cref="_second"/> residents: enough food and cloth, upgrades, more houses.</summary>
    private (string Hint, GuideTarget Target) Growth(int goal)
    {
        if (Fix([Food, Cloth]) is { } supply) return supply;
        var houses = Houses();
        var up = _first.Upgrade!;
        var moved = houses.Where(b => TierOrder(b) >= _second.Order).ToList();
        var ready = houses.Find(b => b.Residence!.TierId == _first.Id
            && (PopulationRules.GetUpgradeBlockers(Sim, b) & ~(UpgradeBlockers.MissingGoods | UpgradeBlockers.InsufficientFunds)) == UpgradeBlockers.None);
        var enough = (int)Math.Ceiling(goal / (double)_second.MaxResidentsPerResidence);
        if (moved.Count >= enough) return ($"More {_second.Name} move in every minute while they have food and cloth.", default);
        if (ready is not null)
        {
            if (Afford(up.Cost) is { } missing) return missing;
            if (_economy.Treasury - up.Cost.Coins >= GuideEconomy.Reserve / 2)
                return ($"Upgrade another house to {_second.Name}.", new GuideTarget(GuideTargetKind.Upgrade, Entity: ready.Id));
        }
        var more = houses.Count < enough || ready is null && houses.TrueForAll(b => TierOrder(b) >= _second.Order);
        if (Lost(houses, more) is { } lost) return Finish([lost]);
        if (more)
        {
            var (hint, target) = Ask(_first.ResidenceBuildingId);
            target = Houses(target, enough - houses.Count);
            return (hint.Length > 0 ? hint : "Build more houses. The marked places are in reach of your services.", target);
        }
        return ($"Wait until your {_first.Name} are settled in, then upgrade their houses.", default);
    }

    /// <summary>One more producer when the town uses up more of a good than it makes.</summary>
    private (string Hint, GuideTarget Target)? Fix(HashSet<string> goods)
    {
        if (goods.Contains(Food) && _economy.Supply(Food) < _economy.Demand(Food))
        {
            if (Buildings(Fisherman).FirstOrDefault(b => !IsReady(b) || !b.IsRoadConnected) is { } coming) return Finish([coming]);
            var (hint, target) = Ask(Fisherman);
            return (hint.Length > 0 ? hint : $"Your town needs more food. Build another {Name(Fisherman)}.", target);
        }
        if (Current > GuideStep.Cloth && goods.Contains(Cloth) && _economy.Supply(Cloth) < _economy.Demand(Cloth))
        {
            var farms = Buildings(SheepFarm).Count();
            var (hint, target) = Ask(farms < (Buildings(Weaver).Count() + 1) * FarmGoal ? SheepFarm : Weaver);
            return (hint.Length > 0 ? hint : "Your town needs more cloth.", target);
        }
        return null;
    }

    /// <summary>What is left to do for buildings that already stand: a road, then waiting.</summary>
    private (string Hint, GuideTarget Target) Finish(IEnumerable<BuildingState> buildings)
    {
        foreach (var b in buildings)
        {
            if (Sites.NeedsRoad(b) && !b.IsRoadConnected) return RoadFor(b);
        }
        var slow = buildings.Where(b => !IsReady(b)).OrderByDescending(b => b.ConstructionTicksRemaining).FirstOrDefault();
        return (slow is null ? "" : $"Ready in {Math.Ceiling(SimTime.TicksToSeconds(slow.ConstructionTicksRemaining)):0} s.", default);
    }

    private (string Hint, GuideTarget Target) RoadFor(BuildingState b)
    {
        var place = b.SettlementId == Settlement()?.Id ? 0 : b.SettlementId;
        if (!Sim.State.Settlements.TryGetValue(b.SettlementId, out var s)) return default;
        if (Sites.RoadTo(s, b) is not { } road)
            return ($"No road can reach your {Name(b.DefId)}. Demolish it, then build it again at the place the guide shows.", new GuideTarget(GuideTargetKind.Demolish, Entity: b.Id, Settlement: place));
        if (Afford(Sites.Cost(road), s) is { } missing) return ($"The road to your {Name(b.DefId)} crosses the beach or a river. {missing.Hint}", missing.Target);
        return ("Pick the road tool and drag along the yellow tiles.", new GuideTarget(GuideTargetKind.Road, Entity: b.Id, Settlement: place));
    }

    private (string Hint, GuideTarget Target) Plant(BuildingState farm, CropDefinition crop, SettlementState s)
    {
        if (_economy.Treasury < crop.PlantCost.Coins * MinFields) return ("You need coins for the fields. Wait for your taxes.", default);
        return ($"Pick the {crop.Name} in the build menu and drag over the marked tiles around the {Name(farm.DefId)}.",
            new GuideTarget(GuideTargetKind.Plant, crop.Id, farm.Id, s.Id == Settlement()!.Id ? 0 : s.Id));
    }

    /// <summary>Load what is missing at home.</summary>
    private (string Hint, GuideTarget Target) Load(ShipState ship, IReadOnlyList<GuideCargo> cargo)
    {
        var home = Settlement()!;
        Cargo = cargo.Where(c => c.Have < c.Need).ToList();
        var next = Cargo.FirstOrDefault(c => ConstructionRules.Available(home, c.Good) >= Math.Min(c.Need - c.Have, LoadAtOnce));
        if (next.Good is null)
        {
            var wait = $"{home.Name} needs {string.Join(" and ", Cargo.Select(c => $"{c.Need - c.Have} t of {GoodName(c.Good).ToLowerInvariant()}"))} for the ship.";
            return Cargo.Any(c => c.Good == Wood) ? MoreWood(wait) : ($"{wait} Wait until it is there.", default);
        }
        if (!HasHold(ship, next.Good))
            return ($"Your ship has no free hold left. Dock at {home.Name} with a right click, then press Unload all.", new GuideTarget(GuideTargetKind.Unload, Entity: ship.Id));
        return ($"Dock your ship at {home.Name} with a right click, press Transfer cargo and load {next.Need - next.Have} t of {GoodName(next.Good).ToLowerInvariant()}.",
            new GuideTarget(GuideTargetKind.LoadShip, next.Good, ship.Id));
    }

    /// <summary>A hold carries one good only.</summary>
    private bool HasHold(ShipState ship, string good)
    {
        var def = Sim.Content.GetShip(ship.DefId);
        return ship.Cargo.Count < def.CargoSlots || ship.Cargo.Any(c => c.Resource is null || c.Amount == 0 || c.Resource == good && c.Amount < def.SlotCapacity);
    }

    /// <summary>Material for <paramref name="buildings"/>: on board, and in <paramref name="at"/> if that settlement stands already.</summary>
    private IReadOnlyList<GuideCargo> CargoFor(IEnumerable<BuildingDefinition> buildings, ShipState? ship, SettlementState? at) =>
        buildings.SelectMany(b => b.BuildCost.Goods).GroupBy(g => g.Resource)
            .Select(g => new GuideCargo(g.Key, (ship?.CargoAmount(g.Key) ?? 0) + (at is null ? 0 : ConstructionRules.Available(at, g.Key)), g.Sum(x => x.Amount))).ToList();

    /// <summary>What brings more bricks: a mason who reaches a quarry, else a buy offer.</summary>
    private (string Hint, GuideTarget Target) MoreBricks(string need)
    {
        if (MakesBricks()) return ($"{need} Wait for the {Name(Stonemason)}.", default);
        if (Buildings(Quarry).Concat(Buildings(Stonemason)).Where(b => !IsReady(b)).ToList() is { Count: > 0 } coming) return Finish(coming);
        if (Buildings(Quarry).Any() || Buildings(Stonemason).Any())
        {
            foreach (var def in new[] { Stonemason, Quarry })
            {
                if (!HasSite(def)) continue;
                var (hint, target) = Ask(def);
                return ($"{need} Your {Name(Stonemason)} cannot reach a quarry. {(hint.Length > 0 ? hint : $"Build another {Name(def)} at the marked place.")}", target);
            }
        }
        return Sells(Bricks) && !OfferWorks(Settlement()!, Bricks)
            ? ($"{need} Set a buy offer for some.", new GuideTarget(GuideTargetKind.BuyOffer, Bricks, Settlement()!.Id))
            : ($"{need} {TraderBrings}", default);
    }

    private const string TraderBrings = "The Free Trader brings some when his ship comes by. Faster by hand: dock your ship at his harbour and buy there.";

    /// <summary>A mason reaches a quarry.</summary>
    private bool MakesBricks() => Buildings(Stonemason).Any(b => QuarryRules.Way(Sim, b) is not null);

    /// <summary>What a colony lacks for <paramref name="cost"/>: unload the ship there, or fetch the goods from home.</summary>
    private (string Hint, GuideTarget Target)? AffordAbroad(CostDefinition cost, SettlementState s)
    {
        if (Sim.State.Players[_player].Treasury < cost.Coins) return ($"You need {cost.Coins} coins. Wait for your taxes.", default);
        var missing = cost.Goods.FirstOrDefault(g => ConstructionRules.Available(s, g.Resource) < g.Amount);
        if (missing is null) return null;
        var ship = OwnShips().FirstOrDefault();
        if (ship is null) return ($"{s.Name} needs {missing.Amount} t of {GoodName(missing.Resource).ToLowerInvariant()}, but you have no ship.", default);
        var left = _plan.Where(p => p.Settlement?.Id == s.Id).SelectMany(p => p.Crop.Buildings).Where(b => In(s, b.Id) is null).ToList();
        var cargo = CargoFor(left, ship, s).ToList();
        foreach (var g in cost.Goods)
        {
            var i = cargo.FindIndex(c => c.Good == g.Resource);
            if (i < 0) cargo.Add(new GuideCargo(g.Resource, ship.CargoAmount(g.Resource) + ConstructionRules.Available(s, g.Resource), g.Amount));
            else if (cargo[i].Need < g.Amount) cargo[i] = cargo[i] with { Need = g.Amount };
        }
        if (cargo.All(c => c.Have >= c.Need) || ship.CargoAmount(missing.Resource) + ConstructionRules.Available(s, missing.Resource) >= missing.Amount)
            return ($"The material is still on your ship. Dock at {s.Name} with a right click, then press Unload all.", new GuideTarget(GuideTargetKind.Unload, Entity: ship.Id, Settlement: s.Id));
        return Load(ship, cargo);
    }

    // ---------------------------------------------------------------- facts

    private int FarmGoal => _farmGoal ??= FarmsPerWeaver();
    private int? _farmGoal;

    private int FarmsPerWeaver()
    {
        var weaver = Sim.Content.GetBuilding(Weaver);
        var wool = weaver.Recipe!.Inputs[0].Resource;
        return AiEconomyModel.UnitsFor(AiEconomyModel.RatePerMinute(weaver, wool, input: true) / AiEconomyModel.RatePerMinute(Sim.Content.GetBuilding(SheepFarm), wool));
    }

    private string ServiceOf(string defId) => Sim.Content.GetBuilding(defId).ServiceId!;

    private int Unlock(string defId) => Sim.Content.GetBuilding(defId).Unlock?.MinResidents ?? 0;

    private int TierOrder(BuildingState house) => Sim.Content.GetTier(house.Residence!.TierId).Order;

    private int Settlers() => Houses().Where(b => TierOrder(b) >= _second.Order).Sum(b => b.Residence!.Residents);

    private static bool IsReady(BuildingState b) => b.Construction == ConstructionState.Completed;

    private bool AtHome(BuildingState b) => b.SettlementId == Settlement()?.Id;

    /// <summary>One house gets all these services.</summary>
    private bool Served(params string[] services) => Houses().Any(h => services.All(s => PopulationRules.IsCovered(Sim, h, s)));

    private BuildingState? In(SettlementState s, string defId) => Buildings(defId).Where(b => b.SettlementId == s.Id).OrderByDescending(Sites.IsFed).FirstOrDefault();

    /// <summary>No mason can work on the home island.</summary>
    private bool BuyBricks => Settlement() is not null && Current >= GuideStep.Bricks && Sells(Bricks) && !MakesBricks()
        && Buildings(Quarry).All(IsReady) && !HasSite(Stonemason) && !HasSite(Quarry);

    private bool Sells(string good) => Sim.State.Traders.Values.Any(t => MaritimeSells(t, good));

    private bool MaritimeSells(TraderState t, string good) => Sim.Content.FindTrader(t.DefId)?.Goods.Any(g => g.Resource == good) == true;

    private bool LandShort(BuildingDefinition def)
    {
        if (def.Id == MarketId || Settlement() is not { } home || !HasSite(MarketId)) return false;
        if (_land.Layout != Sim.Grid.LayoutVersion || _land.Settlement != home.Id) _land = (home.Id, Sim.Grid.LayoutVersion, SettlementPlanner.For(Sim).FreeLand(home));
        // Without enough land around a site is missing for other reasons, such as a mountain or a coast.
        return _land.Free < MinFreeLand || !HasSite(def.Id) && (def.IsResidence || _land.Free < 3 * MinFreeLand) && Buildings(MarketId).Count(AtHome) <= 1 + Houses().Count(AtHome) / 8;
    }

    private (int Settlement, int Layout, int Free) _land;

    private bool HasSite(string defId, SettlementState? s = null) => (s ?? Settlement()) is { } at && Sites.HasSite(defId, at);

    private int Fields(BuildingState farm) => HarvestRules.CountTargets(Sim, _player, Sim.Content.GetBuilding(farm.DefId), farm.Origin, farm.Rotation, readyOnly: false);

    /// <summary>Fields that feed the town once it is big enough for the last step, not more than the farm can use or the land holds.</summary>
    private int FieldGoal(GuidePlot plot, BuildingState farm)
    {
        var def = plot.Crop.Farm;
        var crop = Sim.Content.FindCrop(def.Harvest!.Crop!)!;
        var use = _second.Needs.Where(n => n.Targets.Contains(plot.Crop.Good) || n.Target == plot.Crop.Good).Sum(n => n.ConsumptionPerResidentPerMinute) * Unlock("school") * 1.3;
        if (plot.Crop.Workshop is { } w)
        {
            var output = AiEconomyModel.RatePerMinute(w, plot.Crop.Good);
            use *= AiEconomyModel.RatePerMinute(w, crop.Resource, input: true) / output;
        }
        var (fw, fh) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, farm.Rotation);
        var growth = crop.GrowthSeconds * SoilRules.AreaGrowthFactor(Sim, def.Harvest!, farm.Origin, fw, fh) / 60;
        var wanted = Math.Max(MinFields, (int)Math.Ceiling(use * growth / def.Recipe!.Outputs[0].Amount));
        var room = SettlementPlanner.For(Sim).HarvestSupply(_player, Sim.State.Settlements[farm.SettlementId], def, farm.Origin, farm.Rotation);
        return Math.Max(1, Math.Min(Math.Min(wanted, SettlementPlanner.WantedPlants(Sim, def)), room));
    }

    /// <summary>Where to plant what is still missing around a farm.</summary>
    public IReadOnlyList<TilePos> PlantTiles(BuildingState farm)
    {
        if (_plan.FirstOrDefault(p => p.Settlement?.Id == farm.SettlementId && p.Crop.Farm.Id == farm.DefId) is not { } plot) return [];
        return SettlementPlanner.For(Sim).PlantTiles(plot.Settlement!, farm, FieldGoal(plot, farm) - Fields(farm));
    }

    private bool Runs(GuidePlot p)
    {
        if (In(p.Settlement!, p.Crop.Farm.Id) is not { } farm || !IsReady(farm) || Sites.NeedsRoad(farm) && !farm.IsRoadConnected || Fields(farm) < FieldGoal(p, farm)) return false;
        return p.Crop.Workshop is not { } w || In(p.Settlement!, w.Id) is { IsRoadConnected: true } shop && IsReady(shop) && Sites.IsFed(shop);
    }

    /// <summary>Goods made away from home.</summary>
    private IEnumerable<GuidePlot> Imports() => _plan.Where(p => p.Settlement is { } s && s.Id != Settlement()!.Id);

    /// <summary>A route loads the good on its island and unloads it at home. True once a ship sails it.</summary>
    private bool Shipped(GuidePlot p, out TradeRouteState? route)
    {
        var home = Settlement()!.Id;
        bool Does(TradeRouteState r, int settlement, CargoAction action) => r.Stops.Any(s => s.Kind == RouteStopKind.Settlement && s.TargetId == settlement
            && s.Instructions.Any(i => i.Action == action && i.Resource == p.Crop.Good));
        route = Sim.State.TradeRoutes.Values.Where(r => r.OwnerId == _player && Does(r, p.Settlement!.Id, CargoAction.Load) && Does(r, home, CargoAction.Unload))
            .OrderByDescending(r => r.ShipIds.Count).FirstOrDefault();
        return route is { Paused: false, ShipIds.Count: > 0 };
    }
}
