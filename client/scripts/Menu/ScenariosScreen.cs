using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Development scenarios (debug builds only): prepared test matches. Pick one in the list, read what it
/// covers on the right and start it. The performance and late game scenarios have size options,
/// the mid game a map seed.</summary>
public sealed partial class ScenariosScreen : MenuScreen
{
    private DataTable _table = null!;
    private VBoxContainer _details = null!;
    private string? _selected;
    private readonly Stepper _buildings = new(1, 10000, 500, 100, 160);
    private readonly Stepper _homes = new(-1, 10000, -1, 50, 160);
    private readonly Stepper _ships = new(0, 500, 10, 5, 160);
    private readonly Stepper _routes = new(0, 500, 5, 5, 160);
    private readonly Stepper _lateGame = new(500, ScenarioCatalog.LateGameMaximumBuildings, ScenarioCatalog.LateGameStandardBuildings, 500, 160);
    private readonly Stepper _mapSeed = new(ProceduralMaps.IslesMinSeed, ProceduralMaps.IslesMaxSeed, 1, 1, 160);

    /// <summary>All option fields. They keep their value while another scenario is shown, so they outlive their row.</summary>
    private Stepper[] OptionFields => [_buildings, _homes, _ships, _routes, _lateGame, _mapSeed];

    public override string Title => "Development scenarios";

    protected override void Build()
    {
        var page = Ui.HBox(UiTokens.S24);
        page.SizeFlagsVertical = SizeFlags.ExpandFill;
        _table = new DataTable(new[] { new DataColumn("#", 48, HorizontalAlignment.Right), new DataColumn("Scenario") }, 48);
        _table.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _table.SetRows(ScenarioCatalog.All.Select(s => new DataRow(s.Id, new object[] { s.Number.ToString(), s.Name })));
        _table.RowSelected += key => { _selected = (string)key; ShowDetails(); };
        _table.RowActivated += key => { _selected = (string)key; Start(); };
        page.AddChild(_table);
        _details = Ui.VBox(UiTokens.S16);
        var panel = DetailsPanel(_details);
        panel.CustomMinimumSize = new Vector2(636, 0);
        page.AddChild(panel);
        Body.AddChild(page);
        _selected = ScenarioCatalog.All.FirstOrDefault()?.Id;
        _table.Selected = _selected;
        SetPrimary("Start scenario", Start);
        ShowDetails();
    }

    private void ShowDetails()
    {
        // Take the fields out first, otherwise they are freed together with the old rows.
        foreach (var s in OptionFields) s.GetParent()?.RemoveChild(s);
        foreach (var c in _details.GetChildren()) { _details.RemoveChild(c); c.QueueFree(); }
        var scene = ScenarioCatalog.All.FirstOrDefault(s => s.Id == _selected);
        UpdatePrimary("Start scenario", Start, scene is null ? "Pick a scenario first." : null);
        if (scene is null) return;
        _details.AddChild(MenuParts.DetailTitle(scene.Name));
        _details.AddChild(Ui.Paragraph(scene.Description, TextStyle.BodyMenu, UiTokens.Text2));
        (string Label, Stepper Stepper)[] options = scene.Id switch
        {
            "performance" => [("Buildings", _buildings), ("Residences, -1 for auto", _homes), ("Ships", _ships), ("Trade routes", _routes)],
            "lategame" => [("Buildings in the match", _lateGame)],
            "midgame" => [("Map seed", _mapSeed)],
            _ => [],
        };
        if (options.Length == 0) return;
        _details.AddChild(Ui.Overline(scene.Id == "midgame" ? "Map" : "Size"));
        foreach (var (label, stepper) in options)
        {
            var row = Ui.HBox(UiTokens.S16);
            var l = Ui.Text(label, TextStyle.Body);
            l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(l);
            row.AddChild(stepper);
            _details.AddChild(row);
        }
    }

    private void Start()
    {
        if (_selected is null) return;
        var error = MatchLauncher.StartScenario(GetTree(), _selected, new ScenarioOptions
        {
            PerfBuildings = _buildings.Value,
            PerfResidences = _homes.Value,
            PerfShips = _ships.Value,
            PerfRoutes = _routes.Value,
            LateGameBuildings = _lateGame.Value,
            Seed = _selected == "midgame" ? (ulong)_mapSeed.Value : 1,
        });
        if (error is not null) ShowStatus(error, true);
    }

    /// <summary>Smoke check: shows every scenario and tells whether no option field stayed in a removed row, where it
    /// would be freed with the row.</summary>
    internal bool OptionsSurviveSwitching()
    {
        foreach (var scenario in ScenarioCatalog.All)
        {
            _selected = scenario.Id;
            ShowDetails();
            if (OptionFields.Any(s => s.GetParent() is { } row && !row.IsInsideTree())) return false;
        }
        return true;
    }

    public override void _ExitTree()
    {
        // Fields in a visible row are freed with the page.
        foreach (var s in OptionFields)
            if (s.GetParent() is null) s.QueueFree();
    }
}
