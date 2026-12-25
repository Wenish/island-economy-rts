using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Guide;

/// <summary>DD-130: money and supply as the beginner guide plans with them. It asks for a building only when the taxes
/// still cover all running costs afterwards and a reserve is left. Reads the simulation only, free of Godot.</summary>
public sealed class GuideEconomy
{
    /// <summary>Coins that stay in the treasury after everything the guide asks for.</summary>
    public const int Reserve = 500;

    private readonly Func<GameSimulation> _sim;
    private readonly int _player;

    public GuideEconomy(Func<GameSimulation> sim, int player)
    {
        _sim = sim;
        _player = player;
    }

    private GameSimulation Sim => _sim();

    public int Treasury => Sim.State.Players[_player].Treasury;

    /// <summary>Coins are running out although the guide never asks for more than the taxes pay.</summary>
    public bool RunsLow => Treasury < Reserve && Balance() < 0 || Treasury < Reserve / 4;

    /// <summary>Taxes minus all running costs per minute, buildings under construction included.</summary>
    public double Balance()
    {
        var rates = FinanceRules.GetRates(Sim, _player);
        var planned = Own().Where(b => b.Construction != ConstructionState.Completed).Sum(b => Def(b).UpkeepPerMinute);
        return rates.Taxes - rates.BuildingUpkeep - rates.ShipUpkeep - rates.MilitaryUpkeep - planned;
    }

    /// <summary>The taxes pay for these buildings as well, and the reserve stays.</summary>
    public bool CanRun(params BuildingDefinition[] more) =>
        Balance() >= more.Sum(d => d.UpkeepPerMinute) && Treasury - more.Sum(d => d.BuildCost.Coins) >= Reserve;

    /// <summary>What the own producers of a good make per minute, planned ones included.</summary>
    public double Supply(string good) => Own().Sum(b => AiEconomyModel.RatePerMinute(Def(b), good) * b.Efficiency);

    /// <summary>What the own people use per minute once every house is full.</summary>
    public double Demand(string good)
    {
        var sum = 0.0;
        foreach (var b in Own())
        {
            if (b.Residence is not { } r || Sim.Content.FindTier(r.TierId) is not { } tier) continue;
            foreach (var need in tier.Needs)
                if (need.Kind == NeedKind.Good && !need.IsEitherOr && need.Target == good) sum += r.MaxResidents * need.ConsumptionPerResidentPerMinute;
        }
        return sum;
    }

    private IEnumerable<BuildingState> Own() => Sim.State.Buildings.Values.Where(b => b.OwnerId == _player && !b.IsRuin);

    private BuildingDefinition Def(BuildingState b) => Sim.Content.GetBuilding(b.DefId);
}
