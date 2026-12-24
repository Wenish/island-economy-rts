using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Dev option <c>-- --menu-shots=&lt;dir&gt;</c> (windowed run): opens every menu frame with
/// <see cref="MenuDemo"/> data, saves a PNG of each at 1920 x 1080 and the main menu and the host lobby also at
/// 1280 x 720 and 2560 x 1080, then quits. Used to compare the client with the frames in docs/ui-design.</summary>
public static class MenuShots
{
    public static async Task Run(MainMenu menu, string dir)
    {
        var tree = menu.GetTree();
        if (DisplayServer.GetName() == "headless")
        {
            GD.PrintErr("MENU SHOTS: needs a window, run without --headless.");
            tree.Quit(1);
            return;
        }
        System.IO.Directory.CreateDirectory(dir);
        MenuDemo.Active = true;
        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        var root = tree.Root;

        async Task Size(int w, int h)
        {
            DisplayServer.WindowSetSize(new Vector2I(w, h));
            root.Size = new Vector2I(w, h);
            AppSettings.ApplyUiScale(root);
            await Frames(menu, 6);
        }

        async Task Shot(string name)
        {
            await Frames(menu, 12);
            var image = root.GetTexture().GetImage();
            var path = System.IO.Path.Combine(dir, name + ".png");
            GD.Print($"MENU SHOTS: {path} {image.GetWidth()}x{image.GetHeight()} ({image.SavePng(path)})");
        }

        await Size(1920, 1080);
        menu.Show(new MainScreen());
        await Shot("01-main-menu");

        var hub = new MultiplayerScreen();
        menu.PushScreen(hub);
        await Shot("02-multiplayer-steam");
        var create = hub.OpenCreateLobby();
        await Shot("03-create-lobby");
        create.Close();
        menu.Pop();

        var direct = new MultiplayerScreen(MultiplayerTab.Direct);
        menu.PushScreen(direct);
        await Shot("04-direct-connect");
        var joining = ConnectDialog.Demo(direct, false);
        await Shot("05-connecting");
        joining.Dismiss();
        var failed = ConnectDialog.Demo(direct, true);
        await Shot("06-connect-failed");
        failed.Dismiss();
        menu.Pop();

        var single = new MatchSetupScreen(MatchSetupMode.Singleplayer);
        menu.PushScreen(single);
        await Frames(menu, 90); // generated map preview
        await Shot("07-singleplayer-setup");
        foreach (var (w, h) in new[] { (1920, 1080), (1280, 720) })
        {
            await Size(w, h);
            foreach (var players in new[] { 2, 5, 10 })
            {
                single.DemoPlayers(players);
                await Frames(menu, 90);
                await Shot($"07-singleplayer-setup-{players}-players-{w}x{h}");
            }
        }
        await Size(1920, 1080);
        menu.Pop();

        var host = new MatchSetupScreen(MatchSetupMode.SteamHost) { DemoLobby = true };
        menu.PushScreen(host);
        await Frames(menu, 90);
        await Shot("08-lobby-host");
        host.DemoStartDialog();
        await Shot("09-start-confirmation");
        host.DemoCloseDialogs();
        await Size(2560, 1080);
        await Frames(menu, 30);
        await Shot("08-lobby-host-2560x1080");
        await Size(1280, 720);
        await Frames(menu, 30);
        await Shot("08-lobby-host-1280x720");
        await Size(1920, 1080);
        menu.Pop();

        var guest = new MatchSetupScreen(MatchSetupMode.LobbyGuest) { DemoLobby = true };
        menu.PushScreen(guest);
        await Frames(menu, 90);
        guest.DemoRulesTab();
        await Shot("10-lobby-guest");
        guest.DemoColorList();
        await Shot("10-lobby-guest-colours");
        menu.Pop();

        menu.PushScreen(new LoadGameScreen());
        await Shot("11-load-game");
        menu.Pop();

        var settings = new SettingsScreen();
        menu.PushScreen(settings);
        settings.DemoChanges();
        await Shot("12-settings-display");
        menu.Pop();
        menu.PushScreen(SettingsScreen.OnGraphics());
        await Shot("12-settings-graphics");
        menu.Pop();

        menu.PushScreen(new LeaderboardScreen());
        await Shot("13-records");
        menu.Pop();

        menu.PushScreen(new ScenariosScreen());
        await Shot("14-scenarios");
        menu.Pop();

        await Size(1280, 720);
        await Shot("01-main-menu-1280x720");
        await Size(2560, 1080);
        await Shot("01-main-menu-2560x1080");

        GD.Print("MENU SHOTS: done");
        tree.Quit();
    }

    private static async Task Frames(Node node, int count)
    {
        for (var i = 0; i < count; i++) await node.ToSignal(node.GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
