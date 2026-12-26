using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Guide;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Dev screenshots of the beginner guide (<c>--guide-shots=&lt;dir&gt;</c>, windowed, Quick Play): the question, every step
/// with its pointers, the narrow card next to a window, a tall list of players and the step to part 2 (that one: <see cref="GuidePartTwoShots"/>). Builds the town with the
/// scenario helpers, prints what the pointer marks in each picture and quits.</summary>
public sealed partial class GuideShots : Node
{
    private GameRoot _root = null!;
    private MatchControls _controls = null!;
    private ScenarioBuilder _build = null!;
    private SettlementState _home = null!;
    private BuildingState _market = null!;
    private List<(string Name, Action Setup)> _steps = null!;
    private int _index = -1;
    private double _wait = 1.5;

    private int Player => _root.Driver.LocalPlayerId;
    private GuideController Guide => _root.Hud.Guide;

    public override void _Ready()
    {
        _root = GetParent<GameRoot>();
        _controls = _root.GetNode<MatchControls>("UI/MatchControls");
        _build = new ScenarioBuilder(_root.Driver.Sim);
        _root.Driver.Sim.State.Match.DevMode = true;
        ModalDialog? question = null;
        var ship = _build.FirstShip(Player).Id;
        _steps =
        [
            ("01_question", () => question = _controls.AskForGuide()),
            ("02_ship", () => { question!.Close(); Guide.Start(); }),
            ("03_found_button", () => _root.Selection.SelectShip(ship)),
            ("04_coast", () => _root.Tool.SelectFoundSettlement(ship)),
            ("05_screen_edge", () => { _root.Tool.Cancel(); _root.Selection.Clear(); _root.CameraRig.JumpTo(_root.CameraRig.Focus + new Vector3(45, 0, 20)); }),
            ("06_build_button", Found),
            ("07_tab", () => { _root.Hud.SetBuildMenu(true); _root.Hud.ShowConstructionTab(BuildingCategory.Military); }),
            ("08_card", () => _root.Hud.ShowConstructionTab(BuildingCategory.Production)),
            ("08b_site", () => { _root.Hud.SetBuildMenu(false); Pay("forester"); _root.Tool.SelectBuilding("forester"); }),
            ("08c_no_road_possible", Enclosed),
            ("08d_road_next", UnconnectedForester),
            ("08e_road", () => _root.Tool.SelectRoad()),
            ("08f_half_road", HalfRoad),
            ("09_market", () => { _root.Tool.ForcedHover = null; _root.Tool.Cancel(); Basics(); }),
            ("09b_market_site", () => { Pay("marketplace"); _root.Tool.SelectBuilding("marketplace"); Hover(_root.Tool, new(-9, 0)); }),
            ("09c_houses", () => { _root.Tool.ForcedHover = null; Market(); Pay("pioneer_residence"); _root.Tool.SelectBuilding("pioneer_residence"); }),
            ("09d_two_of_four_houses", TwoHouses),
            ("10_homes", () => { _root.Tool.Cancel(); _root.Hud.SetBuildMenu(true); _root.Hud.ShowConstructionTab(BuildingCategory.Residence); }),
            ("11_taxes", Houses),
            ("12_finance_narrow", () => _root.Hud.Finance.Open()),
            ("13_tools_post", () => { _root.Hud.Finance.Close(); _build.FillResidences(_home); }),
            ("14_tools_button", () => _root.Selection.SelectBuilding(_home.TradingPostBuildingId)),
            ("15_trade_menu", () => _root.Hud.TradeMenu.OpenFor(_home.Id)),
            ("15b_goods_list", () => _root.Hud.TradeMenu.ShowGoodsList()),
            ("15c_far_away", () => { _root.Hud.TradeMenu.Close(); _root.Selection.Clear(); Far(1); }),
            ("15d_far_other_side", () => Far(-1)),
            ("16_unload", () => { Look(); Guide.Next(); }),
            ("17_upgrade", () => { Fill(); Guide.Refresh(); _root.Selection.SelectBuilding(Guide.Target.Entity); }),
            ("18_needs", () => { _build.UpgradeResidences(Player, _home, 1); _root.Selection.Clear(); }),
            ("19_many_players", ManyPlayers),
            ("20_collapsed", () => Guide.Card.Collapsed = true),
            ("21_part_two", () => { Guide.Card.Collapsed = false; Guide.Next(); }),
            ("22_match_menu", _controls.PreviewMenu),
        ];
        if (LaunchOptions.ShotSize is not { } size || DisplayServer.GetName() == "headless") return;
        GetWindow().Mode = Window.ModeEnum.Windowed;
        GetWindow().Size = size;
    }

    private void Found()
    {
        _home = _build.FoundNearShip(Player, _build.FirstShip(Player));
        Look();
    }

    private void Look() => _root.Hud.FocusSettlement(_home);

    private void Pay(string building) => _build.EnsureCost(Player, _home, _root.Driver.Sim.Content.GetBuilding(building).BuildCost, times: 4);

    /// <summary>The mouse stands next to the first suggested site.</summary>
    private void Hover(BuildTool tool, TilePos offset)
    {
        tool._Process(0);
        if (tool.SuggestedSites is [var site, ..]) tool.ForcedHover = site.Origin.Offset(offset.X, offset.Y);
    }

    /// <summary>Four houses around a free place: no road can reach it.</summary>
    private void Enclosed()
    {
        var sim = _root.Driver.Sim;
        var sides = new[] { (-2, 0), (2, 0), (0, -2), (0, 2) };
        var scratch = new PlacementPreview();
        Pay("pioneer_residence");
        var inner = SettlementPlanner.For(sim).BlockSlots(_home, 2, 2).First(o => sides.All(d => PlacementCheck.CheckBuilding(sim, Player, "pioneer_residence", o.Offset(d.Item1, d.Item2), 0, scratch)));
        _enclosing = sides.Select(d =>
        {
            Pay("pioneer_residence");
            _build.Run(Player, new PlaceBuildingCommand("pioneer_residence", inner.Offset(d.Item1, d.Item2)));
            return sim.State.Buildings.Values.Last().Id;
        }).ToList();
        _root.Tool.ForcedHover = inner;
    }

    private List<int> _enclosing = [];

    private void UnconnectedForester()
    {
        foreach (var id in _enclosing) _build.Run(Player, new DemolishBuildingCommand(id));
        var tool = _root.Tool;
        tool.ForcedHover = null;
        Pay("forester");
        tool.SelectBuilding("forester");
        tool._Process(2);
        if (tool.SuggestedSites is [var site, ..]) _build.Run(Player, new PlaceBuildingCommand(site.BuildingId, site.Origin, site.Rotation));
        _root.Driver.Sim.Grid.UpdateConnectivityFlags();
    }

    /// <summary>The half at the building stands, the rest stays marked.</summary>
    private void HalfRoad()
    {
        if (_root.Tool.SuggestedRoad is not { Roads: { Count: > 1 } roads }) return;
        _build.Run(Player, new PlaceRoadCommand(roads.Skip(roads.Count / 2).ToList()));
        _root.Driver.Sim.Grid.UpdateConnectivityFlags();
    }

    private void TwoHouses()
    {
        foreach (var site in _root.Tool.SuggestedSites.Take(2).ToList())
        {
            Pay(site.BuildingId);
            _build.Run(Player, new PlaceBuildingCommand(site.BuildingId, site.Origin, site.Rotation));
        }
        Pay("pioneer_residence");
        _root.Driver.Sim.Grid.UpdateConnectivityFlags();
    }

    private void Basics()
    {
        _root.Hud.SetBuildMenu(false);
        if (_root.Tool.Suggester?.Road(_home) is { } road) _build.Run(Player, new PlaceRoadCommand(road.Roads));
        _build.Place(Player, _home, new SiteRequest(AiContentIds.Fisherman));
        _build.CompleteConstruction();
    }

    private void Market()
    {
        _market = _build.Place(Player, _home, new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 7))!;
        _build.CompleteConstruction();
    }

    private void Houses()
    {
        _root.Hud.SetBuildMenu(false);
        _build.PlaceMany(Player, _home, new SiteRequest(AiContentIds.PioneerResidence, SiteFocus.Tile, _market.Origin.Offset(1, 1)), GuideProgress.HouseGoal);
        _build.CompleteConstruction();
    }

    /// <summary>70 tiles away from home, towards the camera or away from it.</summary>
    private void Far(int side)
    {
        Look();
        _root.CameraRig.JumpTo(_root.Hud.BuildingCenter(_home.TradingPostBuildingId)!.Value + new Vector3(50, 0, 50) * side);
    }

    private void Fill()
    {
        foreach (var good in new[] { "food", "wood", "tools" }) _build.EnsureGood(Player, _home, good, 25);
        _build.EnsureCoins(Player, 3000);
    }

    /// <summary>The height of a list with ten players.</summary>
    private void ManyPlayers()
    {
        var cluster = _root.Hud.GetNode<Control>("MapCluster");
        var rows = Ui.Gap(0, 8 * 19);
        cluster.AddChild(rows);
        cluster.MoveChild(rows, 1);
        _root.Hud.Toast("A notification\nIt stands below or beside the guide.", Palette.UiText);
    }

    public override void _Process(double delta)
    {
        _wait -= delta;
        if (_wait > 0) return;
        if (_index >= 0) Save(_steps[_index].Name);
        if (++_index >= _steps.Count)
        {
            GetTree().Quit();
            return;
        }
        _steps[_index].Setup();
        _wait = 0.9;
    }

    private void Save(string name)
    {
        var spot = _root.Hud.NextGuideSpot();
        var mark = spot.Control is { } c ? $"{c.GetType().Name} '{(c as KitButton)?.FullText ?? c.Name}'" : spot.World is { } w ? $"world {w}" : "nothing";
        GD.Print($"GUIDE: {name} step={Guide.Progress?.Current} target={Guide.Target} marks {mark}");
        if (LaunchOptions.GuideShots is not { } dir || DisplayServer.GetName() == "headless") return;
        System.IO.Directory.CreateDirectory(dir);
        using var image = GetViewport().GetTexture().GetImage();
        image.SavePng(System.IO.Path.Combine(dir, name + ".png"));
    }
}
