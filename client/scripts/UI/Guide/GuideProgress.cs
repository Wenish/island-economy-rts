using System.Globalization;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI.Guide;

/// <summary>Steps of the beginner guide in order (DD-118). The names are stored in the settings file.</summary>
public enum GuideStep
{
    Settle,
    Wood,
    Food,
    Market,
    Homes,
    Taxes,
    Tools,
    Upgrade,
    Needs,
    // Part 2 (DD-130), rules in GuideProgress.Citizens.cs.
    Cloth,
    Chapel,
    Settlers,
    FireStation,
    Bricks,
    Land,
    Grow,
    Tavern,
    Explore,
    Colony,
    Crops,
    Route,
    School,
    Citizens,
}

/// <summary>What the pointer should lead to. The HUD turns it into the next control to click or a place in the world.</summary>
public enum GuideTargetKind
{
    None,
    /// <summary>Found a settlement with ship <see cref="GuideTarget.Entity"/>.</summary>
    Found,
    /// <summary>Place building <see cref="GuideTarget.DefId"/>.</summary>
    Build,
    /// <summary>Connect building <see cref="GuideTarget.Entity"/> with a road.</summary>
    Road,
    /// <summary>Dock ship <see cref="GuideTarget.Entity"/> at the own Trading Post and unload it.</summary>
    Unload,
    /// <summary>Open the Finance tab.</summary>
    Finance,
    /// <summary>Set a buy offer for good <see cref="GuideTarget.DefId"/> at settlement <see cref="GuideTarget.Entity"/>.</summary>
    BuyOffer,
    /// <summary>Upgrade house <see cref="GuideTarget.Entity"/>.</summary>
    Upgrade,
    /// <summary>Look at house <see cref="GuideTarget.Entity"/>.</summary>
    House,
    /// <summary>Demolish building <see cref="GuideTarget.Entity"/>, no road can reach it.</summary>
    Demolish,
    /// <summary>Send ship <see cref="GuideTarget.Entity"/> to the unknown island <see cref="GuideTarget.DefId"/>.</summary>
    Explore,
    /// <summary>Load good <see cref="GuideTarget.DefId"/> into ship <see cref="GuideTarget.Entity"/> at home.</summary>
    LoadShip,
    /// <summary>Plant crop <see cref="GuideTarget.DefId"/> around farm <see cref="GuideTarget.Entity"/>.</summary>
    Plant,
    /// <summary>Set up a trade route for good <see cref="GuideTarget.DefId"/> with ship <see cref="GuideTarget.Entity"/>, from
    /// <see cref="GuideTarget.Settlement"/> to the first settlement.</summary>
    Route,
}

/// <param name="Settlement">Where to do it, 0 for the first settlement.</param>
/// <param name="Count">Houses still needed for the goal, 0 when there is no number.</param>
public readonly record struct GuideTarget(GuideTargetKind Kind, string DefId = "", int Entity = 0, int Settlement = 0, int Count = 0);

/// <summary>One line of the checklist, <paramref name="Value"/> is the counter ("4 / 10") or empty.</summary>
public sealed record GuideTask(string Text, string Value, bool Done);

/// <summary>Everything the guide card shows for the current step.</summary>
public sealed record GuideView(string Title, string Body, IReadOnlyList<GuideTask> Tasks, string Hint, GuideTarget Target);

/// <summary>DD-118: rules of the beginner guide. Reads the simulation only, sends no commands and stays free of Godot, so the
/// tests can use it. A finished step never opens again, steps the player already did are skipped over. Numbers and
/// names come from the content data.</summary>
public sealed partial class GuideProgress
{
    /// <summary>Houses of <see cref="GuideStep.Homes"/>: their taxes cover the running costs of the buildings before.</summary>
    public const int HouseGoal = 10;

    /// <summary>Residents of <see cref="GuideStep.Taxes"/>, a little less than <see cref="HouseGoal"/> full houses.</summary>
    public const int ResidentGoal = 16;

    private const string Forester = "forester", Fisherman = "fishermans_hut", ToolSmith = "tool_smith";
    private const string Wood = "wood", Tools = "tools", Food = "food";

    private readonly Func<GameSimulation> _sim;
    private readonly int _player;
    private readonly List<GuideStep> _steps;
    private readonly PopulationTierDefinition _first, _second, _third;
    private int _index;

    /// <param name="sim">Current simulation (a guest gets a new one after a resync).</param>
    /// <param name="player">Local player.</param>
    /// <param name="start">Step to go on with.</param>
    public GuideProgress(Func<GameSimulation> sim, int player, GuideStep start = GuideStep.Settle)
    {
        _sim = sim;
        _player = player;
        Sites = new GuideSites(sim, player);
        var content = Sim.Content;
        _first = content.Tiers.Where(t => t.FactionOnly is null).OrderBy(t => t.Order).First();
        _second = content.GetTier(_first.UpgradeToTierId!);
        _third = content.GetTier(_second.UpgradeToTierId!);
        _economy = new GuideEconomy(sim, player);
        _crops = new GuideCrops(sim, player, _second, Sites);
        _steps = Enum.GetValues<GuideStep>().Where(s => s != GuideStep.Tools || Sim.State.Traders.Count > 0).ToList();
        _index = Math.Max(0, _steps.FindIndex(s => s >= start));
        FitSteps();
        PlanCrops();
    }

    private GameSimulation Sim => _sim();

    /// <summary>DD-130: where to build what the guide asks for.</summary>
    public GuideSites Sites { get; }

    /// <summary>All steps of this match in order.</summary>
    public IReadOnlyList<GuideStep> Steps => _steps;

    /// <summary>Index of the current step, equal to the number of steps once the guide is finished.</summary>
    public int Index => _index;

    public bool Finished => _index >= _steps.Count;

    public GuideStep Current => _steps[Math.Min(_index, _steps.Count - 1)];

    /// <summary>The Finance tab was open while the guide ran.</summary>
    public bool FinanceSeen { get; set; }

    /// <summary>The player bought tools with an own ship.</summary>
    public bool ToolsBought { get; set; }

    /// <summary>Moves on past every step that is done. True when the current step changed.</summary>
    public bool Update()
    {
        var before = _index;
        FitSteps();
        PlanCrops();
        while (!Finished && IsDone(Current)) _index++;
        return _index != before;
    }

    /// <summary>Leaves the current step without doing it.</summary>
    public void Skip()
    {
        if (Finished) return;
        _index++;
        Update();
    }

    /// <summary>Notes tools bought with an own ship at the trader's harbour.</summary>
    public void OnEvent(SimEvent e)
    {
        if (e.Type == SimEventType.TradeExecuted && e.PlayerId == _player && e.Message == Tools && e.Value < 0) ToolsBought = true;
    }

    private bool IsDone(GuideStep step) => step switch
    {
        GuideStep.Settle => Settlement() is not null,
        GuideStep.Wood => Working(Forester),
        GuideStep.Food => Working(Fisherman),
        GuideStep.Market => Working(MarketId),
        GuideStep.Homes => Houses().Count(Supplied) >= HouseGoal,
        GuideStep.Taxes => FinanceSeen && Residents() >= ResidentGoal,
        GuideStep.Tools => ToolsBought || Own().Any(s => OfferWorks(s, Tools)),
        GuideStep.Upgrade => UpgradedHouse() is not null,
        _ => IsDoneInPartTwo(step),
    };

    // ---------------------------------------------------------------- texts

    /// <summary>Short name of a step for the list of finished steps.</summary>
    public string Title(GuideStep step) => step switch
    {
        GuideStep.Settle => "Found a settlement",
        GuideStep.Wood => "Fell wood",
        GuideStep.Food => "Catch food",
        GuideStep.Market => $"Build a {Name(MarketId)}",
        GuideStep.Homes => $"House your {_first.Name}",
        GuideStep.Taxes => "Earn taxes",
        GuideStep.Tools => "Buy tools",
        GuideStep.Upgrade => "Upgrade a house",
        GuideStep.Needs => "New needs",
        _ => TitleInPartTwo(step),
    };

    /// <summary>What the card shows for the current step.</summary>
    public GuideView Describe()
    {
        if (Finished)
            return new GuideView($"Your first {_third.Name}", $"{_third.Name} ask for more, pay more taxes and unlock new buildings. You know the basics now: "
                + "select a house to see what its people miss, and let new trade routes bring it. Good luck!", [], "", default);
        var step = Current;
        Cargo = [];
        var view = Describe(step);
        // The guide never asks for more than the taxes pay, but buy offers and own plans can still empty the treasury.
        return step > GuideStep.Taxes && _economy.RunsLow
            ? view with { Hint = $"Your coins run low. Lower the limit of your buy offers or raise the taxes a little in Finance. {view.Hint}".TrimEnd() } : view;
    }

    private GuideView Describe(GuideStep step)
    {
        return step switch
        {
            GuideStep.Settle => Settle(),
            GuideStep.Wood => Building(step, Forester,
                $"Every building needs wood. A {Name(Forester)} fells the trees around it, so place it at the edge of a forest."),
            GuideStep.Food => Building(step, Fisherman,
                $"{_first.Name} need food. A {Name(Fisherman)} stands on the coast and brings in fish."),
            GuideStep.Market => Building(step, MarketId,
                $"Goods only reach houses near a {Name(MarketId)}. It also gives you more land to build on."),
            GuideStep.Homes => Homes(),
            GuideStep.Taxes => Taxes(),
            GuideStep.Tools => BuyTools(),
            GuideStep.Upgrade => Upgrade(),
            GuideStep.Needs => Needs(),
            _ => DescribePartTwo(step),
        };
    }

    private GuideView Settle()
    {
        var core = Name(Sim.Content.SettlementCoreBuilding.Id);
        var ship = OwnShips().FirstOrDefault();
        var founding = OwnShips().Any(s => s.Orders.Any(o => o.Kind == ShipOrderKind.FoundSettlement));
        var hint = ship is null ? "You have no ship left to found a settlement with."
            : founding ? "Your ship is on its way and founds the settlement when it arrives."
            : "Select your ship, press Found settlement and click a free coast. The ship sails there on its own.";
        return new GuideView(Title(GuideStep.Settle),
            $"Your ship carries the material for a {core}. It is the heart of every settlement and stores your goods.",
            [new GuideTask($"Found a {core} on a coast", "", false)], hint,
            ship is null || founding ? default : new GuideTarget(GuideTargetKind.Found, Entity: ship.Id));
    }

    /// <param name="second">The first one of this kind stands already, the step is about another one.</param>
    private GuideView Building(GuideStep step, string defId, string body, bool second = false)
    {
        var built = Buildings(defId).Where(AtHome).OrderBy(b => b.Id).Skip(second ? 1 : 0).OrderByDescending(b => b.IsRoadConnected).ThenBy(b => b.Construction == ConstructionState.Completed ? 0 : 1).FirstOrDefault();
        var tasks = new List<GuideTask>
        {
            new($"Place {(second ? "another" : "a")} {Name(defId)}", "", built is not null),
            new($"Connect it to your {Name(Sim.Content.SettlementCoreBuilding.Id)} by road", "", built is { IsRoadConnected: true }),
        };
        if (built is null)
        {
            var (hint, target) = Ask(defId);
            return new GuideView(Title(step), body, tasks, hint, target);
        }
        if (!built.IsRoadConnected)
        {
            var (hint, target) = RoadFor(built);
            return new GuideView(Title(step), body, tasks, hint, target);
        }
        var wait = built.Construction != ConstructionState.Completed
            ? $"Ready in {Math.Ceiling(SimTime.TicksToSeconds(built.ConstructionTicksRemaining)):0} s." : "";
        return new GuideView(Title(step), body, tasks, wait, default);
    }

    private GuideView Homes()
    {
        var def = _first.ResidenceBuildingId;
        var houses = Houses();
        var supplied = houses.Count(Supplied);
        var tasks = new[]
        {
            new GuideTask("Build houses", Count(houses.Count, HouseGoal), houses.Count >= HouseGoal),
            new GuideTask($"Houses near the {Name(MarketId)}, with a road", Count(supplied, HouseGoal), supplied >= HouseGoal),
        };
        string hint;
        var target = default(GuideTarget);
        var more = houses.Count < HouseGoal;
        if (Lost(houses, more) is { } lost) (hint, target) = RoadFor(lost);
        else if (more)
        {
            (hint, target) = Ask(def);
            target = Houses(target, HouseGoal - houses.Count);
            if (hint.Length == 0) hint = "Build on the marked places, they are close to everything your people need. Then connect the houses by road.";
        }
        else if (houses.FirstOrDefault(b => !Supplied(b)) is { } far)
            (hint, target) = ($"This house is too far from the {Name(MarketId)}. Build another one closer to it.", new GuideTarget(GuideTargetKind.House, Entity: far.Id));
        else hint = "";
        return new GuideView(Title(GuideStep.Homes),
            $"Each house holds {_first.MaxResidentsPerResidence} {_first.Name}. {HouseGoal} full houses pay enough taxes for everything you built so far.",
            tasks, hint, target);
    }

    private GuideView Taxes()
    {
        var residents = Residents();
        var rates = FinanceRules.GetRates(Sim, _player);
        var costs = rates.BuildingUpkeep + rates.ShipUpkeep + rates.MilitaryUpkeep;
        var tasks = new[]
        {
            new GuideTask("Residents", Count(residents, ResidentGoal), residents >= ResidentGoal),
            new GuideTask("Open Finance with a click on your coins", "", FinanceSeen),
        };
        var stock = Own().Sum(s => s.GetAmount(Food));
        var hint = stock == 0 && residents < ResidentGoal ? $"Your food has run out, so nobody moves in. Build another {Name(Fisherman)}."
            : rates.Taxes < costs ? "Your costs are still higher than your taxes. More residents change that."
            : "Your taxes cover your costs.";
        return new GuideView(Title(GuideStep.Taxes),
            $"Every resident pays taxes. Right now you earn {Num(rates.Taxes)} and spend {Num(costs)} coins per minute. " +
            "Higher tax rates bring more coins but make people unhappy.",
            tasks, hint, FinanceSeen ? default : new GuideTarget(GuideTargetKind.Finance));
    }

    private GuideView BuyTools()
    {
        var unlock = Sim.Content.FindBuilding(ToolSmith)?.Unlock;
        var own = unlock is null ? "" : $" You can only make your own from {unlock.MinResidents} {Sim.Content.FindTier(unlock.TierId)?.Name} on.";
        return OfferView(GuideStep.Tools, Tools, $"Almost every building needs tools.{own}");
    }

    /// <summary>A buy offer for a good the Free Trader sells.</summary>
    private GuideView OfferView(GuideStep step, string good, string body)
    {
        var home = Settlement();
        var trader = Sim.State.Traders.Values.First();
        var traderName = Sim.Content.FindTrader(trader.DefId)?.Name ?? "Free Trader";
        var name = GoodName(good).ToLowerInvariant();
        var core = Name(Sim.Content.SettlementCoreBuilding.Id);
        var offer = home is null ? null : TradeOfferRules.Find(home, good);
        var hint = offer is { Mode: TradeOfferMode.Buy } && home is not null
            ? $"Raise the limit. You already have {home.GetAmount(good)} t, so nothing is bought at a limit of {offer.LimitStock} t."
            : $"Faster by hand: dock your ship at the {traderName}'s harbour and buy there.";
        return new GuideView(Title(step),
            $"{body} The {traderName} sells them: set a buy offer in your {core} and his ship brings them to you.",
            [new GuideTask($"Set a buy offer for {name} above your stock of {home?.GetAmount(good) ?? 0} t, or buy some with your ship", "", false)],
            hint, home is null ? default : new GuideTarget(GuideTargetKind.BuyOffer, good, home.Id));
    }

    private GuideView Upgrade()
    {
        var up = _first.Upgrade!;
        var house = Houses().Where(b => b.Residence!.TierId == _first.Id && b.Construction == ConstructionState.Completed)
            .OrderBy(b => System.Numerics.BitOperations.PopCount((uint)PopulationRules.GetUpgradeBlockers(Sim, b))).ThenBy(b => b.Id).FirstOrDefault();
        var tasks = new List<GuideTask>();
        var hint = $"You have no house for {_first.Name}.";
        var target = new GuideTarget(GuideTargetKind.Build, _first.ResidenceBuildingId);
        if (house is not null)
        {
            var r = house.Residence!;
            var blockers = PopulationRules.GetUpgradeBlockers(Sim, house);
            tasks.Add(new GuideTask("Residents in the house", Count(r.Residents, up.MinResidents), r.Residents >= up.MinResidents));
            foreach (var need in _first.Needs.Where(n => n.RequiredForUpgrade))
                tasks.Add(new GuideTask(NeedName(need), "", PopulationRules.IsNeedMet(Sim, r, need.Target)));
            target = new GuideTarget(GuideTargetKind.Upgrade, Entity: house.Id);
            hint = "";
            if (blockers == UpgradeBlockers.None) hint = "This house is ready. Select it and press Upgrade.";
            else if (Afford(up.Cost) is { } missing) (hint, target) = missing;
            else if (blockers.HasFlag(UpgradeBlockers.MaterialLocked)) hint = $"Your {Name(Sim.Content.SettlementCoreBuilding.Id)} keeps building material back. Switch that off there.";
            else if (blockers.HasFlag(UpgradeBlockers.NeedsUnmet))
                hint = Own().Sum(s => s.GetAmount(Food)) == 0 ? $"Your food has run out. Build another {Name(Fisherman)}." : "A need is not met yet. It is checked once a minute.";
            else if (blockers.HasFlag(UpgradeBlockers.LowHappiness)) hint = "The people are not happy enough yet. That takes a few minutes with enough food, lower taxes in Finance help.";
            else if (blockers.HasFlag(UpgradeBlockers.NotEnoughResidents)) hint = "Wait until the house is full. With enough food somebody moves in every minute.";
        }
        tasks.Add(new GuideTask($"Upgrade to a {Name(_second.ResidenceBuildingId)}", "", false));
        return new GuideView(Title(GuideStep.Upgrade),
            $"Satisfied {_first.Name} can become {_second.Name}. One upgrade costs {Cost(up.Cost)}.", tasks, hint, target);
    }

    private GuideView Needs()
    {
        var house = UpgradedHouse();
        var known = _first.Needs.Select(n => n.Target).ToHashSet();
        var tasks = _second.Needs.Where(n => !known.Contains(n.Target))
            .Select(n => new GuideTask(NeedName(n), "", house is not null && PopulationRules.IsNeedMet(Sim, house.Residence!, n.Target))).ToList();
        return new GuideView(Title(GuideStep.Needs),
            $"{_second.Name} pay more taxes and up to {_second.MaxResidentsPerResidence} live in one house. In return they want more than {_first.Name}:",
            tasks, $"Go on with part 2: it shows how to meet these needs, one by one, until your first {_third.Name} move in.",
            house is null ? default : new GuideTarget(GuideTargetKind.House, Entity: house.Id));
    }

    // ---------------------------------------------------------------- helpers

    private string MarketId => Sim.Content.Buildings.First(b => b.ServiceId == Sim.Content.Balance.GoodsSupplyServiceId && b.FactionOnly is null).Id;

    private string Name(string defId) => Sim.Content.FindBuilding(defId)?.Name ?? defId;

    private string GoodName(string id) => Sim.Content.FindResource(id)?.Name ?? id;

    private string NeedName(NeedDefinition need) => need.Kind == NeedKind.Service
        ? Sim.Content.Buildings.FirstOrDefault(b => b.ServiceId == need.Target && b.FactionOnly is null)?.Name ?? need.Target
        : need.IsEitherOr ? string.Join(" or ", need.Targets.Select(GoodName)) : GoodName(need.Target);

    private static string Count(int have, int goal) => $"{Math.Min(have, goal)} / {goal}";

    private static string Num(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    private string Cost(CostDefinition cost)
    {
        var parts = new List<string> { $"{cost.Coins} coins" };
        parts.AddRange(cost.Goods.Select(g => $"{g.Amount} {GoodName(g.Resource).ToLowerInvariant()}"));
        return parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];
    }

    /// <summary>What stops the player from paying <paramref name="cost"/> and how to solve it, null when it is affordable.</summary>
    private (string Hint, GuideTarget Target)? Afford(CostDefinition cost, SettlementState? where = null)
    {
        if (Settlement() is not { } home) return ("You have no settlement.", default);
        if (where is not null && where.Id != home.Id) return AffordAbroad(cost, where);
        foreach (var g in cost.Goods)
        {
            if (ConstructionRules.Available(home, g.Resource) >= g.Amount) continue;
            var name = GoodName(g.Resource).ToLowerInvariant();
            var ship = OwnShips().FirstOrDefault(s => s.CargoAmount(g.Resource) > 0);
            if (ship is not null)
                return ($"You need {g.Amount} t of {name}. Your ship still has {ship.CargoAmount(g.Resource)} t: right click your {Name(Sim.Content.SettlementCoreBuilding.Id)} to dock, then press Unload all.",
                    new GuideTarget(GuideTargetKind.Unload, Entity: ship.Id));
            if (g.Resource == Wood) return MoreWood($"You need {g.Amount} t of {name}.");
            if (g.Resource == Bricks) return MoreBricks($"You need {g.Amount} t of {name}.");
            return Current > GuideStep.Tools && Sells(g.Resource) && !OfferWorks(home, g.Resource)
                ? ($"You need {g.Amount} t of {name}. Set a buy offer for more.", new GuideTarget(GuideTargetKind.BuyOffer, g.Resource, home.Id))
                : ($"You need {g.Amount} t of {name}. {TraderBrings}", default);
        }
        return Sim.State.Players[_player].Treasury < cost.Coins ? ($"You need {cost.Coins} coins. Wait for your taxes.", default) : null;
    }

    private static bool OfferWorks(SettlementState s, string good) =>
        TradeOfferRules.Find(s, good) is { Mode: TradeOfferMode.Buy } o && (o.Totals is not null || o.LimitStock > s.GetAmount(good));

    private IEnumerable<ShipState> OwnShips() => Sim.State.Ships.Values.Where(s => s.OwnerId == _player);

    private IEnumerable<SettlementState> Own() => Sim.State.Settlements.Values.Where(s => s.OwnerId == _player);

    private SettlementState? Settlement() => Own().FirstOrDefault();

    private IEnumerable<BuildingState> Buildings(string defId) =>
        Sim.State.Buildings.Values.Where(b => b.OwnerId == _player && b.DefId == defId && !b.IsRuin);

    private bool Working(string defId) => Buildings(defId).Any(b => b.Construction == ConstructionState.Completed && b.IsRoadConnected);

    private List<BuildingState> Houses() =>
        Sim.State.Buildings.Values.Where(b => b.OwnerId == _player && b.Residence is not null && !b.IsRuin).ToList();

    /// <summary>The first house without a road. While more houses are due, only once a whole group waits for one (DD-132).</summary>
    private static BuildingState? Lost(List<BuildingState> houses, bool more) =>
        houses.Count(b => !b.IsRoadConnected) >= (more ? GuideSites.HouseCount : 1) ? houses.First(b => !b.IsRoadConnected) : null;

    /// <summary>Notes how many houses are still needed, when the target is a house at all.</summary>
    private GuideTarget Houses(GuideTarget target, int count) =>
        target.Kind == GuideTargetKind.Build && target.DefId == _first.ResidenceBuildingId ? target with { Count = Math.Max(0, count) } : target;

    private bool Supplied(BuildingState house) => PopulationRules.IsGoodsSupplied(Sim, house);

    private int Residents() => PopulationRules.PlayerResidents(Sim, _player);

    private BuildingState? UpgradedHouse() => Houses().FirstOrDefault(b => b.Residence!.TierId != _first.Id);
}
