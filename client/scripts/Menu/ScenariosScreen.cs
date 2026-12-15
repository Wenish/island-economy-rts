using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.Scenarios;

namespace IslandEconomyRTS.Client.Menu;

public sealed partial class ScenariosScreen : MenuScreen
{
    public override string Title => "Development Scenarios";

    protected override void Build()
    {
        var buildings = Spin(1, 10000, 500);
        var homes = Spin(-1, 10000, -1);
        var ships = Spin(0, 500, 10);
        var routes = Spin(0, 500, 5);
        foreach (var scene in ScenarioCatalog.All)
        {
            Body.AddChild(MenuButton($"{scene.Number}. {scene.Name}", () =>
            {
                var error = MatchLauncher.StartScenario(GetTree(), scene.Id, new ScenarioOptions
                {
                    PerfBuildings = (int)buildings.Value,
                    PerfResidences = (int)homes.Value,
                    PerfShips = (int)ships.Value,
                    PerfRoutes = (int)routes.Value,
                });
                if (error is not null) ShowStatus(error);
            }));
            Body.AddChild(Note(scene.Description));
            if (scene.Id != "performance") continue;
            Body.AddChild(Row("Buildings", buildings));
            Body.AddChild(Row("Residences (-1 auto)", homes));
            Body.AddChild(Row("Ships", ships));
            Body.AddChild(Row("Routes", routes));
        }
    }
}
