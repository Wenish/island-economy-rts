using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Scenarios;

public static partial class ScenarioCatalog
{
    public const string SeaBattleId = "sea_battle";
    public const string SeaBattleShipyard = "small_shipyard";
    private const string LargeWarship = "large_warship", SmallWarship = "small_warship";
    /// <summary>Open sea between the home island (west) and the empty sugar_isle (east).</summary>
    private const double SeaBattleY = 40.5;
    /// <summary>Front lines of player 1 (looks east) and of the enemy (looks west): out of sight of each other.</summary>
    private const double SeaBattleFront = 74.5, SeaBattleEnemyFront = 91.5;
    /// <summary>Tiles between neighbours in a line and between the two lines of a fleet.</summary>
    private const double SeaBattleGap = 4.5, SeaBattleLine = 4.0;

    /// <summary>A fleet in battle order: large warships in front, small ones in the gaps behind them, every cannon mounted.</summary>
    public sealed record BattleFleet(int LargeWarships, int SmallWarships);

    public static readonly BattleFleet SeaBattleAttackers = new(3, 5);
    public static readonly BattleFleet SeaBattleDefenders = new(2, 5);

    /// <summary>Two fleets drawn up on the open sea, at war, a moment before the attack (DD-065, DD-155..157). Player 1: the town of Land
    /// Military with a shipyard and material for repairs, <see cref="SeaBattleAttackers"/> off its coast. Player 2 (Medium AI, paused, so
    /// it does not sail home or attack): its town on its start island and <see cref="SeaBattleDefenders"/>. They fight whoever they see.</summary>
    private static GameSimulation SeaBattle(ContentDatabase content, ScenarioOptions o)
    {
        var sim = MatchFactory.Create(content, DevConfig(o, SeaBattleId, "rich", aiCount: 1));
        var b = new ScenarioBuilder(sim);
        var (home, _) = MilitaryHome(b);
        b.Place(1, home, new SiteRequest(SeaBattleShipyard));
        b.CompleteConstruction();
        foreach (var (res, amount) in new[] { ("wood", 150), ("cloth", 80), ("tools", 60), ("cannons", 40) }) b.EnsureGood(1, home, res, amount);
        b.EnsureCoins(1, 20000);
        MilitaryAiSettlement(b, content.Balance.TradingPostTiers.Count, MilitaryHomeHouses, "citizens");
        b.Run(1, new DevSetAiPausedCommand(2, true));
        b.EnsureCoins(2, 20000);

        b.Run(1, new DeclareWarCommand(2));
        DrawUp(sim, 1, SeaBattleAttackers, SeaBattleFront, 0);
        DrawUp(sim, 2, SeaBattleDefenders, SeaBattleEnemyFront, Math.PI);
        return sim;
    }

    /// <summary>Setup shortcut: places the ships exactly in line, turned to the enemy and with all cannons mounted.</summary>
    private static void DrawUp(GameSimulation sim, int owner, BattleFleet fleet, double front, double heading)
    {
        var back = heading == 0 ? -1 : 1;
        var nav = WaterNavigation.For(sim);
        void Line(string id, int count, double behind)
        {
            var def = sim.Content.GetShip(id);
            for (var i = 0; i < count; i++)
            {
                double x = front + back * behind, y = SeaBattleY + (i - (count - 1) / 2.0) * SeaBattleGap;
                if (!nav.IsNavigable(WaterNavigation.TileAt(x, y)))
                    throw new InvalidOperationException($"Scenario setup: no water for {id} of player {owner} at {x:0.0},{y:0.0}.");
                GameSimulation.CreateShip(sim.State, def, owner, x, y, heading).MountedCannons = def.MaxCannons;
            }
        }

        Line(LargeWarship, fleet.LargeWarships, 0);
        Line(SmallWarship, fleet.SmallWarships, SeaBattleLine);
    }
}
