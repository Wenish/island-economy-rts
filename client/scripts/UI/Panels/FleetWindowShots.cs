using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Game;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Dev option <c>-- --scenario chains --fleet-shots=&lt;dir&gt;</c> (windowed run): opens the Fleet window
/// (both tabs), the trade route editor on a route, the cargo window (at sea and docked), the Free Trader and the
/// trade menu, saves a PNG of each at 1920 x 1080 and a few at 1280 x 720, then quits. Compares the client with
/// frames F01 to F03. Never touches the saved settings. <c>--fleet-shots-only=trade</c> takes only the three trade windows
/// after real trades: own offers for the Free Trader's ship, a trade agreement with the first AI (after a tribute) and some
/// cargo on the route ships, all as commands (DD-100, use <c>--scenario economy2</c>).</summary>
public sealed partial class FleetWindowShots : Node
{
    /// <summary>Target directory from the command line, null when the option is absent.</summary>
    public static string? Dir
    {
        get
        {
            foreach (var a in OS.GetCmdlineUserArgs().Concat(OS.GetCmdlineArgs()))
                if (a.StartsWith("--fleet-shots=", StringComparison.Ordinal)) return a["--fleet-shots=".Length..];
            return null;
        }
    }

    public override void _Ready() => _ = Run();

    private async Task Run()
    {
        var tree = GetTree();
        var dir = Dir!;
        if (DisplayServer.GetName() == "headless")
        {
            GD.PrintErr("FLEET SHOTS: needs a window, run without --headless.");
            tree.Quit(1);
            return;
        }
        System.IO.Directory.CreateDirectory(dir);
        var root = GetParent<GameRoot>();
        var hud = root.Hud;
        var sim = root.Driver.Sim;
        var player = root.Driver.LocalPlayerId;
        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);

        async Task Frames(int n)
        {
            for (var i = 0; i < n; i++) await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        }
        async Task Size(int w, int h)
        {
            DisplayServer.WindowSetSize(new Vector2I(w, h));
            tree.Root.Size = new Vector2I(w, h);
            AppSettings.ApplyUiScale(tree.Root);
            await Frames(8);
        }
        async Task Shot(string name)
        {
            await Frames(20);
            var image = tree.Root.GetTexture().GetImage();
            var path = System.IO.Path.Combine(dir, name + ".png");
            GD.Print($"FLEET SHOTS: {path} {image.GetWidth()}x{image.GetHeight()} ({image.SavePng(path)})");
        }
        void Focus(int harbourId)
        {
            if (Simulation.Systems.Maritime.MaritimeRules.TryGetHarbour(sim, harbourId, out var h))
                root.CameraRig.JumpTo(new Vector3((float)h.DockX + 6, 0, (float)h.DockY), 30f);
        }

        async Task<bool> Wait(int frames, Func<bool> done)
        {
            for (var i = 0; i < frames && !done(); i++) await Frames(1);
            return done();
        }
        async Task TradeShots()
        {
            var home = sim.State.Settlements.Values.First(s => s.OwnerId == player);
            var ai = sim.State.Players.Values.FirstOrDefault(p => p.IsAi);
            if (ai is not null)
            {
                root.Driver.Submit(new SendTributeCommand(ai.Id, 5000));
                root.Driver.Submit(new ProposeDiplomacyCommand(ai.Id, DiplomaticStatus.TradeAgreement));
            }
            foreach (var s in sim.State.Ships.Values.Where(s => s.OwnerId == player && s.TradeRouteId != 0))
            {
                root.Driver.Submit(new DevAddGoodsCommand(s.Id, "wood", 20));
                root.Driver.Submit(new DevAddGoodsCommand(s.Id, "alcohol", 30));
            }
            root.Driver.Submit(new SetTradeOfferCommand(home.Id, "wood", TradeOfferMode.Sell, Math.Max(0, home.GetAmount("wood") - 20), 7));
            root.Driver.Submit(new SetTradeOfferCommand(home.Id, "tools", TradeOfferMode.Buy, Math.Min(home.Capacity, home.GetAmount("tools") + 10), 15));
            root.Driver.Submit(new SetTradeOfferCommand(home.Id, "tobacco_products", TradeOfferMode.Sell, 20, 60));
            root.Driver.SetSpeed(4);
            ShipState? visitor = null;
            await Wait(3000, () => (visitor = sim.State.Ships.Values.FirstOrDefault(s => s.OwnerId == player && TradeOfferRules.DockedForeignSettlement(sim, s) is not null)) is not null);
            if (visitor is not null)
            {
                root.Driver.SetSpeed(1);
                hud.ForeignTrade.OpenFor(visitor.Id);
                await Shot("trade-foreign");
                hud.ForeignTrade.Close();
                hud.Cargo.OpenFor(visitor.Id);
                await Shot("trade-cargo");
                hud.Cargo.Close();
                root.Driver.SetSpeed(4);
            }
            var traded = await Wait(3000, () => sim.State.Market.ContainsKey("wood"));
            root.Driver.SetSpeed(1);
            GD.Print($"FLEET SHOTS: traded={traded} agreement={ai is not null && DiplomacyRules.CanTrade(sim, player, ai.Id)} visitor={visitor?.Id}");
            hud.Trader.OpenFor(sim.State.Traders.Values.First().Id, 0);
            await Shot("trade-trader");
            hud.Trader.Close();
            hud.TradeMenu.OpenFor(home.Id);
            await Shot("trade-menu");
            await Size(1280, 720);
            await Shot("trade-menu-1280");
            await Size(1920, 1080);
            hud.TradeMenu.ShowGoodsList();
            await Shot("trade-menu-goods");
            hud.TradeMenu.Close();
            root.Selection.SelectBuilding(home.TradingPostBuildingId);
            await Frames(10);
            hud.BuildingPanel.ShowOffers();
            await Shot("trade-post-offers");
        }

        await Size(1920, 1080);
        if (OS.GetCmdlineUserArgs().Contains("--fleet-shots-only=trade"))
        {
            await TradeShots();
            tree.Quit(0);
            return;
        }
        await Frames(90);
        hud.ShipList.OpenTab(0);
        await Shot("f01-fleet-ships");
        hud.ShipList.OpenTab(1);
        await Shot("f01-fleet-routes");
        hud.ShipList.Close();

        var route = sim.State.TradeRoutes.Values.FirstOrDefault(r => r.OwnerId == player && r.Vehicle == TradeVehicle.Ship && r.Stops.Count > 1);
        if (route is not null)
        {
            hud.Routes.OpenRoute(route.Id);
            Focus(route.Stops[0].TargetId);
            await Frames(30);
            await Shot("f02-route-editor");
            hud.Routes.Close();
        }

        var atSea = sim.State.Ships.Values.FirstOrDefault(s => s.OwnerId == player && s.DockedAtId == 0);
        if (atSea is not null)
        {
            hud.Cargo.OpenFor(atSea.Id);
            await Shot("f03-cargo-at-sea");
            hud.Cargo.Close();
        }
        root.Driver.SetSpeed(4);
        ShipState? docked = null;
        for (var i = 0; i < 2400 && docked is null; i++)
        {
            docked = sim.State.Ships.Values.FirstOrDefault(s => s.OwnerId == player && Simulation.Systems.Maritime.MaritimeRules.DockedOwnSettlement(sim, s, player) is not null && s.Cargo.Any(c => c.Amount > 0));
            if (docked is null) await Frames(1);
        }
        root.Driver.SetSpeed(1);
        if (docked is not null)
        {
            Focus(docked.DockedAtId);
            hud.Cargo.OpenFor(docked.Id);
            await Shot("f03-cargo");
            await Size(1280, 720);
            await Shot("f03-cargo-1280x720");
            hud.Cargo.Close();
            await Size(1920, 1080);
        }

        if (sim.State.Traders.Values.FirstOrDefault() is { } trader)
        {
            hud.Trader.OpenFor(trader.Id, 0);
            await Shot("f03-trader");
            hud.Trader.Close();
        }
        if (sim.State.Settlements.Values.FirstOrDefault(s => s.OwnerId == player) is { } own)
        {
            // DD-112: an island without offers must not show the rows of the island before.
            root.Driver.Submit(new SetTradeOfferCommand(own.Id, "wood", TradeOfferMode.Sell, 20, 7));
            await Wait(300, () => own.TradeOffers.Count > 0);
            hud.TradeMenu.OpenFor(own.Id);
            await Shot("trade-menu");
            if (sim.State.Settlements.Values.FirstOrDefault(s => s.OwnerId == player && s.TradeOffers.Count == 0) is { } other)
            {
                hud.TradeMenu.ShowIslandList();
                await Shot("trade-menu-islands");
                hud.TradeMenu.PickIsland(other.Id);
                await Shot("trade-menu-other-island");
                await Size(1280, 720);
                await Shot("trade-menu-other-island-1280x720");
                await Size(1920, 1080);
                hud.TradeMenu.PickIsland(own.Id);
                await Shot("trade-menu-back");
            }
            hud.TradeMenu.Close();
        }

        await Size(1280, 720);
        hud.ShipList.OpenTab(0);
        await Shot("f01-fleet-ships-1280x720");
        hud.ShipList.Close();
        if (route is not null)
        {
            hud.Routes.OpenRoute(route.Id);
            await Shot("f02-route-editor-1280x720");
            hud.Routes.Close();
        }
        await Size(2560, 1080);
        hud.ShipList.OpenTab(0);
        await Shot("f01-fleet-ships-2560x1080");
        hud.ShipList.Close();
        tree.Quit(0);
    }
}
