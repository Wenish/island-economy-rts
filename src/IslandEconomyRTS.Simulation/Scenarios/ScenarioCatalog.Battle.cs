using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Scenarios;

public static partial class ScenarioCatalog
{
    public const string BattleId = "battle";
    /// <summary>Open grass between the armies. The enemy settlement lies north of it, the landing beach south.</summary>
    private const string BattleIsland = "sugar_isle";
    private const double BattleX = 117.0, BattleEnemyX = 119.0;
    /// <summary>Front rows of player 1 (looks north) and of the enemy (looks south): out of sight of each other.</summary>
    private const double BattleFront = 45.0, BattleEnemyFront = 34.0;
    /// <summary>The castle goes near here, west of the enemy's cannons.</summary>
    private static readonly TilePos BattleCastle = new(110, 28);
    /// <summary>Degrees of a unit that looks south (+Y) and north.</summary>
    private const double South = 90, North = -90;

    /// <summary>An army in battle order: rows of infantry, cavalry on both wings, musketeers and then cannons behind.</summary>
    public sealed record BattleArmy(int InfantryRows, int InfantryPerRow, int CavalryPerWing, int Musketeers, int Cannoneers);

    public static readonly BattleArmy BattleAttackers = new(2, 10, 4, 10, 3);
    public static readonly BattleArmy BattleDefenders = new(2, 9, 3, 9, 3);

    /// <summary>Two armies drawn up on an open field, at war, a moment before the attack (DD-071..077, DD-152). Player 1: the town of
    /// Land Military with castle and weapons on the home island, <see cref="BattleAttackers"/> on the field and an empty troop transport
    /// at the beach behind them. Player 2 (Medium AI, paused, so it does not storm the field): its town on its start island and an outpost
    /// north of the field with Kontor, castle and watchtower, guarded by <see cref="BattleDefenders"/>. They fight whoever they see.</summary>
    private static GameSimulation Battle(ContentDatabase content, ScenarioOptions o)
    {
        var sim = MatchFactory.Create(content, DevConfig(o, BattleId, "rich", aiCount: 1));
        var b = new ScenarioBuilder(sim);
        MilitaryHome(b);
        MilitaryAiSettlement(b, content.Balance.TradingPostTiers.Count, MilitaryHomeHouses, "citizens");
        b.Run(1, new DevSetAiPausedCommand(2, true));

        var field = sim.Map.GetIsland(BattleIsland)!;
        var shore = NearestWater(sim, new TilePos((int)BattleEnemyX, field.Anchor.Y - 14));
        var (outpost, _) = b.FoundWithSpawnedShip(2, BattleIsland, shore.X + 0.5, shore.Y + 0.5);
        var kontor = sim.State.Buildings[outpost.TradingPostBuildingId];
        b.PlaceNear(2, outpost, MilitaryCastle, BattleCastle);
        b.PlaceNear(2, outpost, MilitaryTower, kontor.Origin);
        b.CompleteConstruction();

        b.Run(1, new DeclareWarCommand(2));
        DrawUp(sim, 1, BattleAttackers, BattleX, BattleFront, North);
        DrawUp(sim, 2, BattleDefenders, BattleEnemyX, BattleEnemyFront, South);
        var beach = WaterNavigation.For(sim).NearestNavigable(new TilePos((int)BattleX, (int)BattleFront + 8), 40)
            ?? throw new InvalidOperationException("Scenario setup: no water behind the battlefield.");
        b.Run(1, new DevSpawnShipCommand(MilitaryTransport, beach.X + 0.5, beach.Y + 0.5));
        return sim;
    }

    /// <summary>Middle of the battlefield, where the match opens, and the zoom that shows both sides (null when the scenario is another
    /// one or already under way).</summary>
    public static (double X, double Y, double Zoom)? OpeningView(GameSimulation sim) => sim.State.Tick > 0 ? null : sim.State.Match.ScenarioId switch
    {
        BattleId => ((BattleX + BattleEnemyX) / 2, (BattleFront + BattleEnemyFront) / 2, 20),
        SeaBattleId => ((SeaBattleFront + SeaBattleEnemyFront) / 2, SeaBattleY, 30),
        _ => null,
    };

    /// <summary>Setup shortcut: places the units exactly in their ranks and turned to the enemy instead of in a block.</summary>
    private static void DrawUp(GameSimulation sim, int owner, BattleArmy army, double middle, double front, double facing)
    {
        var spacing = UnitRules.Military(sim).FormationSpacing;
        var back = facing == North ? 1 : -1;
        var nav = LandNavigation.For(sim);
        void Rank(string unit, int count, double behind, double gap, double centre = 0)
        {
            for (var i = 0; i < count; i++)
            {
                double x = middle + centre + (i - (count - 1) / 2.0) * gap, y = front + back * behind;
                if (!nav.IsPassable(LandNavigation.TileAt(x, y), owner))
                    throw new InvalidOperationException($"Scenario setup: no room for {unit} of player {owner} at {x:0.0},{y:0.0}.");
                GameSimulation.CreateUnit(sim.State, sim.Content.GetUnit(unit), owner, x, y, facing).Formation = UnitFormation.Line;
            }
        }

        for (var row = 0; row < army.InfantryRows; row++) Rank("infantry", army.InfantryPerRow, row * spacing, spacing);
        var wing = army.InfantryPerRow * spacing / 2 + 1.0;
        for (var i = 0; i < army.CavalryPerWing; i++)
            foreach (var side in new[] { -1, 1 })
                Rank("cavalry", 1, i / 2 * 0.9, 0, side * (wing + i % 2 * 0.8));
        var line = army.InfantryRows * spacing;
        Rank("musketeer", army.Musketeers, line + 0.3, spacing);
        Rank("cannoneer", army.Cannoneers, line + 1.6, 1.6);
    }
}
