using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Save list with metadata (name, date, map, game time, players, multiplayer). Incompatible or unreadable
/// saves are listed disabled with the reason.</summary>
public partial class LoadGameScreen : MenuScreen
{
    private VBoxContainer _list = null!;

    /// <summary>In-game use: called instead of starting the match directly (e.g. to confirm leaving).</summary>
    public Func<string, string?>? LoadOverride { get; set; }

    public override string Title => "Load Game";
    public override float PreferredWidth => 720;

    protected virtual bool Include(SaveEntry e) => e.Header?.IsMultiplayer != true;

    protected override void Build()
    {
        Body.AddChild(Note($"Folder: {SaveManager.Directory}"));
        _list = new VBoxContainer();
        _list.AddThemeConstantOverride("separation", 4);
        Body.AddChild(_list);
        Footer.AddChild(MenuButton("Open Folder", () =>
        {
            System.IO.Directory.CreateDirectory(SaveManager.Directory);
            OS.ShellOpen(SaveManager.Directory);
        }, "Show the save folder"));
        Refresh();
    }

    protected void Refresh()
    {
        foreach (var c in _list.GetChildren()) c.QueueFree();
        var entries = SaveManager.List(MatchLauncher.Content).Where(Include).ToList();
        if (entries.Count == 0) _list.AddChild(Note("No saves found."));
        foreach (var e in entries) _list.AddChild(BuildRow(e));
    }

    private Control BuildRow(SaveEntry e)
    {
        var panel = new PanelContainer();
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        panel.AddChild(row);
        var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var title = UiTheme.Label(e.DisplayName + (e.IsAutosave ? "  (autosave)" : "") + (e.Header?.IsMultiplayer == true ? "  [multiplayer]" : ""), 16,
            e.Compatible ? new Color(1f, 0.9f, 0.7f) : Palette.UiTextDim);
        info.AddChild(title);
        if (e.Header is { } h)
        {
            var time = SimTime.TicksToSeconds(h.Tick);
            var players = string.Join(", ", h.Players.Select(p => p.IsAi ? $"{p.Name} (AI)" : p.Name));
            info.AddChild(Note($"{h.CreatedUtc.ToLocalTime():g}   Map {GameText.MapName(MatchLauncher.Content, h.MapId)}   Game time {(int)time / 3600}:{(int)time / 60 % 60:00}:{(int)time % 60:00}   Version {h.GameVersion}"));
            info.AddChild(Note("Players: " + players));
        }
        if (e.Error is not null) info.AddChild(Note("Cannot load: " + e.Error, new Color(1f, 0.6f, 0.5f)));
        row.AddChild(info);
        AddActions(row, e);
        return panel;
    }

    protected virtual void AddActions(HBoxContainer row, SaveEntry e)
    {
        var load = MenuButton("Load", e.Compatible ? () => Load(e.Path) : null, e.Error ?? "Load this save");
        load.CustomMinimumSize = new Vector2(90, 34);
        row.AddChild(load);
        var delete = MenuButton("Delete", () =>
        {
            SaveManager.Delete(e.Path);
            Refresh();
        }, "Delete this save file");
        delete.CustomMinimumSize = new Vector2(80, 34);
        row.AddChild(delete);
    }

    private void Load(string path)
    {
        var error = LoadOverride is not null ? LoadOverride(path) : MatchLauncher.LoadAndStart(GetTree(), path);
        if (error is not null) ShowStatus(error);
    }
}

/// <summary>"Join Saved Match": opens the lobby for a multiplayer save (DD-079, Steam or direct connect). Players
/// get their saved slot back automatically (Steam id, then name) and can switch to another free one before the
/// host starts. AI players resume automatically.</summary>
public sealed partial class SavedMatchScreen : LoadGameScreen
{
    private SpinBox _port = null!;

    public override string Title => "Join Saved Match";

    protected override bool Include(SaveEntry e) => e.Header?.IsMultiplayer == true;

    protected override void Build()
    {
        Body.AddChild(Note("Hosts a saved multiplayer match. To rejoin someone else's saved match, join their lobby (Browse / Join Friends) or direct-connect to them."));
        _port = Spin(1024, 65535, AppSettings.DirectPort);
        Body.AddChild(Row("Direct connect port", _port));
        base.Build();
    }

    protected override void AddActions(HBoxContainer row, SaveEntry e)
    {
        var steam = MenuButton("Steam Lobby", e.Compatible && SteamManager.IsRunning ? () => OpenLobby(e.Path, MatchSetupMode.SteamHost) : null,
            !e.Compatible ? e.Error ?? "" : SteamManager.IsRunning ? "Create a lobby for this save" : "Steam is not running");
        row.AddChild(steam);
        var direct = MenuButton("Direct Host", e.Compatible ? () => OpenLobby(e.Path, MatchSetupMode.DirectHost) : null, e.Error ?? "Host over TCP");
        row.AddChild(direct);
    }

    private void OpenLobby(string path, MatchSetupMode mode)
    {
        var (screen, error) = DirectConnect.SaveLobby(path, mode, (int)_port.Value);
        if (screen is not null) Push?.Invoke(screen);
        else ShowStatus(error ?? "The save could not be opened.");
    }
}
