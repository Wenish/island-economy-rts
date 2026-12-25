using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.UI.Panels;
using IslandEconomyRTS.Networking;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Dev screenshots of the match overlays (<c>--overlay-shots=&lt;dir&gt;</c>, frames O01 to O05): Events log
/// with sample entries, match menu, victory, reconnecting, player lost banner with the chat open, then the island
/// cards (DD-115). Presentation only:
/// sample entries go into the client side Events log, nothing is submitted to the simulation. Quits when done.</summary>
public sealed partial class OverlayShots : Node
{
    private GameRoot _root = null!;
    private MatchControls _controls = null!;
    private int _step = -1;
    private double _wait = 2.5;
    private string? _pending;
    private bool _fertility;

    public override void _Ready()
    {
        _root = GetParent<GameRoot>();
        _controls = _root.GetNode<MatchControls>("UI/MatchControls");
        if (LaunchOptions.ShotSize is not { } size || DisplayServer.GetName() == "headless") return;
        GetWindow().Mode = Window.ModeEnum.Windowed;
        GetWindow().Size = size;
    }

    public override void _Process(double delta)
    {
        _wait -= delta;
        if (_wait > 0) return;
        if (_pending is not null) Shoot(_pending);
        _pending = null;
        _step++;
        _wait = 1.2;
        var hud = _root.Hud;
        switch (_step)
        {
            case 0:
                AddSamples();
                hud.Events.Open();
                hud.Events.Select(_goodsTitle);
                _pending = "o01_events";
                break;
            case 1:
                hud.Events.Close();
                _controls.PreviewMenu();
                _pending = "o02_menu";
                break;
            case 2:
                _controls.PreviewClear();
                _controls.PreviewResult();
                _pending = "o03_victory";
                break;
            case 3:
                _controls.PreviewClear();
                _controls.Reconnect.Preview(_root.Driver, 3, 4);
                _pending = "o04_reconnect";
                break;
            case 4:
                _controls.Reconnect.HidePreview();
                _controls.PreviewBanner(OtherName(3), 90);
                hud.Chat.Preview(SampleChat(), "Sure, ship them to my Trading Post");
                _pending = "o05_lost_chat";
                break;
            case 5:
                hud.Chat.HidePreview();
                _controls.PreviewClear();
                hud.Performance.Toggle();
                _pending = "f7_performance";
                break;
            case 6:
                hud.Performance.Toggle();
                hud.ShowIslandInfo(ShotIsland(true), null);
                _pending = "island_click";
                break;
            case 7:
                hud.LargeMap.Toggle();
                hud.IslandCard.Forced = (ShotIsland(true), OnLargeMap(ShotIsland(true)));
                _pending = "island_large";
                break;
            case 8:
                _fertility = AppSettings.ShowFertility;
                AppSettings.ShowFertility = true;
                hud.IslandCard.Forced = (ShotIsland(false), OnLargeMap(ShotIsland(false)));
                _pending = "island_uncharted";
                break;
            case 9:
                AppSettings.ShowFertility = _fertility;
                hud.LargeMap.Toggle();
                hud.IslandCard.Forced = null;
                _root.HiddenUi?.Set(true);
                _pending = "ui_hidden_hint";
                break;
            case 10:
                _wait = 2.5; // the hint is gone by then
                _pending = "ui_hidden";
                break;
            case 11:
                _root.HiddenUi?.Set(false);
                _controls.PreviewDebug(true);
                _root.Atmosphere.Show(World.Atmosphere.Presets[^1]);
                _root.Atmosphere.Effects.Hold = true;
                _pending = "f8_night_storm";
                break;
            default:
                GetTree().Quit();
                break;
        }
    }

    /// <summary>The first surveyed or uncharted island.</summary>
    private Simulation.World.IslandDefinition ShotIsland(bool explored)
    {
        var islands = _root.Driver.Sim.Map.Islands;
        return islands.FirstOrDefault(i => _root.Driver.IsExplored(i.Id) == explored) ?? islands[0];
    }

    private Vector2 OnLargeMap(Simulation.World.IslandDefinition island) =>
        _root.Hud.LargeMap.PointOf(new Vector3(island.Anchor.X + 0.5f, 0, island.Anchor.Y + 0.5f));

    private void Shoot(string name)
    {
        if (LaunchOptions.OverlayShots is not { } dir || DisplayServer.GetName() == "headless") return;
        System.IO.Directory.CreateDirectory(dir);
        var path = System.IO.Path.Combine(dir, name + ".png");
        using var image = GetViewport().GetTexture().GetImage();
        GD.Print($"OVERLAY: screenshot {path} ({image.SavePng(path)})");
    }

    private string _goodsTitle = "";

    private string OtherName(int index)
    {
        var players = _root.Driver.Sim.State.Players.Values.Where(p => p.Id != _root.Driver.LocalPlayerId).OrderBy(p => p.Id).ToList();
        return players.Count == 0 ? "Teun" : players[Math.Min(index - 1, players.Count - 1)].Name;
    }

    private void AddSamples()
    {
        var sim = _root.Driver.Sim;
        var log = _root.Hud.EventLog;
        var home = sim.State.Settlements.Values.FirstOrDefault(s => s.OwnerId == _root.Driver.LocalPlayerId);
        var island = home?.Name ?? "Isla Verde";
        var t = (long)Simulation.Core.SimTime.TicksToSeconds(sim.CurrentTick) + 5032; // sample clock like the frame (1:23:52)
        Vector3? at = home is not null && sim.State.Buildings.TryGetValue(home.TradingPostBuildingId, out var tp) ? new Vector3(tp.Origin.X + 1.5f, 0, tp.Origin.Y + 1.5f)
            // No settlement yet in the shot match: the map centre stands in so the rows show their jumps (O01).
            : new Vector3(sim.Map.Width / 2f, 0, sim.Map.Height / 2f);
        log.Add(new EventLog.Entry { GameSeconds = t - 1500, Text = $"Ship {OtherName(1)} finished a route stop", Detail = $"Unloaded 12 t Wood at {island}", Color = Colors.White, Icon = "fleet", Topic = EventTopic.Economy });
        log.Add(new EventLog.Entry { GameSeconds = t - 840, Text = $"{OtherName(2)} declared war on you", Detail = "Diplomacy", Color = Colors.White, Icon = "attack", Topic = EventTopic.Diplomacy, Priority = NotificationPriority.Warning });
        log.Add(new EventLog.Entry { GameSeconds = t - 220, Text = "15 Settlers reached", Detail = "Unlocked Quarry, Stonemason, Fire Station and paved roads", Color = Colors.White, Icon = "population", Topic = EventTopic.Economy, Link = "Open build menu", LinkAction = () => { } });
        log.Add(new EventLog.Entry { GameSeconds = t - 135, Text = "Pirates sighted near the south reef", Detail = $"Route {island} to Gaviota passes close by", Color = Colors.White, Icon = "pirates", Topic = EventTopic.Military, Priority = NotificationPriority.Warning, Location = at, Link = "Show on map" });
        log.Add(new EventLog.Entry { GameSeconds = t - 40, Text = "Weaver waits for Wool", Detail = $"{island}, only 1 of 2 Sheep Farms delivers", Color = Colors.White, Icon = "warning", Topic = EventTopic.Economy, Priority = NotificationPriority.Warning, Location = at, Link = "Go to Weaver", ResolvedRule = () => false, Kind = "MissingInput", KindLabel = "Weaver warnings" });
        log.Add(new EventLog.Entry { GameSeconds = t - 22, Text = $"{OtherName(1)} offers an alliance", Detail = "Diplomacy, expires in 1:40", Color = Colors.White, Icon = "diplomacy", Topic = EventTopic.Diplomacy, Priority = NotificationPriority.Warning, Link = "Review", LinkAction = () => { }, ResolvedRule = () => false, Kind = "offer", KindLabel = "offers" });
        _goodsTitle = $"{island} runs out of Cloth";
        log.Add(new EventLog.Entry
        {
            GameSeconds = t, Text = _goodsTitle, Detail = $"{island}, 4 t left, about 20 min", Color = Colors.White, Icon = "warning", GoodsIcon = "cloth",
            Topic = EventTopic.Economy, Priority = NotificationPriority.Urgent, Location = at, Link = "Go to", ResolvedRule = () => false,
            Kind = "goods:cloth", KindLabel = "Cloth warnings", PlaceName = island, PlaceLocation = at,
            Explanation = "Settlers need Cloth to grow and to stay happy. When the store is empty, happiness drops and nobody new moves in.",
            FactsTitle = $"Supply on {island}",
            Facts = () => [new EventFact("In store", "4 t"), new EventFact("Used", "0.2 t / min"), new EventFact("Produced", "0 t / min"), new EventFact("Empty in", "about 20 min", UiTokens.DangerText)],
            Fixes = [
                new EventFix("Connect the second Sheep Farm", "Your Weaver waits for Wool. One of two Sheep Farms has no road.", "Go to Sheep Farm", () => { }),
                new EventFix("Buy Cloth", "at the Free Trader, 38 coins per t"),
                new EventFix("Bring Cloth by ship", "none in your other stores"),
            ],
        });
    }

    private IEnumerable<(int, ChatChannel, int, string)> SampleChat()
    {
        var me = _root.Driver.LocalPlayerId;
        var others = _root.Driver.Sim.State.Players.Values.Where(p => p.Id != me).OrderBy(p => p.Id).Select(p => p.Id).ToList();
        var a = others.ElementAtOrDefault(0);
        var b = others.ElementAtOrDefault(1) is var x and > 0 ? x : a;
        return
        [
            (0, ChatChannel.All, 0, $"{OtherName(1)} paused the game"),
            (a, ChatChannel.All, 0, "Anyone selling Bricks?"),
            (b, ChatChannel.All, 0, "Spices for Wood, 60 each."),
            (me, ChatChannel.All, 0, "I can spare 10 Bricks after my Weaver is up."),
            (0, ChatChannel.All, 0, $"{OtherName(1)} resumed the game"),
            (a, ChatChannel.Private, me, $"Want to team up against {OtherName(3)} later?"),
            (0, ChatChannel.All, 0, $"{OtherName(3)} lost the connection"),
            (0, ChatChannel.All, 0, $"Game paused, waiting 90 s for {OtherName(3)}"),
        ];
    }
}
