using Godot;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.Core;

public enum SessionKind
{
    Local,
    Host,
    Client,
}

/// <summary>A running match handed from the menu to the game scene: the local simulation (singleplayer / host)
/// or a connected client session, plus what is needed to restart, save and tear down.</summary>
/// <summary>Where a guest reconnects to (DD-078): a direct "host:port" address or the Steam host, plus the
/// token that reclaims the player's slot.</summary>
public sealed record RejoinTarget(string? Address, ulong HostSteamId, byte[]? Token, string Label, bool SteamLobby)
{
    public string Describe => Address ?? "the Steam host";
}

public sealed class MatchSession : IDisposable
{
    public required SessionKind Kind { get; init; }
    public GameSimulation? Sim { get; init; }
    public HostSession? Host { get; init; }
    /// <summary>Replaced by a fresh session after an automatic reconnect.</summary>
    public ClientSession? Client { get; set; }
    public ITransport? Transport { get; set; }
    /// <summary>Guest only: where to reconnect after a dropped connection.</summary>
    public RejoinTarget? Rejoin { get; set; }
    public int LocalPlayerId { get; init; }
    /// <summary>"Direct TCP :27960", "Steam lobby", "Offline".</summary>
    public string TransportLabel { get; init; } = "Offline";
    public bool UsesSteamLobby { get; init; }
    /// <summary>For "Restart scenario" in the debug panel.</summary>
    public string? ScenarioId { get; init; }
    public ScenarioOptions? ScenarioOptions { get; init; }
    /// <summary>Host only: player ids of human slots that must be connected before the match runs.</summary>
    public IReadOnlyList<int> RequiredRemotePlayers { get; init; } = [];
    public bool Disposed { get; private set; }

    public void Dispose()
    {
        if (Disposed) return;
        Disposed = true;
        try
        {
            Host?.Shutdown("host left the match");
            Client?.Disconnect();
            Transport?.Dispose();
        }
        catch (Exception e)
        {
            GD.PushWarning("Closing the network session failed: " + e.Message);
        }
        if (UsesSteamLobby) SteamManager.Lobby?.LeaveLobby();
    }
}

/// <summary>Creates matches (Quick Play, match setup, scenarios, saves, multiplayer) and switches scenes. Holds the
/// current <see cref="MatchSession"/> across the scene change; the game scene takes it with <see cref="Take"/>.</summary>
public static class MatchLauncher
{
    public const string GameScenePath = "res://scenes/Game.tscn";
    public const string MenuScenePath = "res://scenes/MainMenu.tscn";

    private static MatchSession? _pending;

    /// <summary>The running match (disposed on return to menu).</summary>
    public static MatchSession? Current { get; private set; }

    /// <summary>Message to show in the main menu after returning (connection lost, load error, ...).</summary>
    public static string? MenuMessage { get; set; }

    public static ContentDatabase Content => ContentLoader.Default;

    /// <summary>Dev sessions: debug builds (editor / debug export) or <c>--dev</c>.</summary>
    public static bool DevBuild => OS.IsDebugBuild() || LaunchOptions.DevFlag;

    public static void StartQuickPlay(SceneTree tree)
    {
        LoadingScreen.Open(tree);
        var config = MatchConfigs.QuickPlay(AppSettings.EffectivePlayerName(SteamManager.PersonaName));
        config.DevMode = DevBuild;
        ApplyMapOverride(config);
        StartLocal(tree, GameSimulation.CreateNew(Content, config));
    }

    /// <summary>Dev art sandbox (<c>--art-lab</c>).</summary>
    public static void StartArtLab(SceneTree tree, string mode)
    {
        var (sim, _) = Game.ArtLab.Create(mode);
        StartLocal(tree, sim);
    }

    /// <summary>Dev override <c>--map &lt;id&gt;</c> for Quick Play and <c>--direct-host</c> (unknown ids are ignored).</summary>
    public static void ApplyMapOverride(MatchConfig config)
    {
        if (LaunchOptions.MapId is not { Length: > 0 } id) return;
        if (Content.FindMap(id) is null)
        {
            GD.PushError($"--map: unknown or invalid map '{id}', using '{config.MapId}'.");
            return;
        }
        config.MapId = id;
        GD.Print($"Map override: {id}");
    }

    public static void StartLocal(SceneTree tree, GameSimulation sim, string? scenarioId = null, ScenarioOptions? options = null)
    {
        Begin(tree, new MatchSession
        {
            Kind = SessionKind.Local,
            Sim = sim,
            LocalPlayerId = sim.State.Match is { IsMultiplayer: true, HostPlayerId: > 0 } m ? m.HostPlayerId : FirstHuman(sim),
            ScenarioId = scenarioId,
            ScenarioOptions = options,
        });
    }

    /// <summary>Builds and starts a development scenario. Returns an error message or null.</summary>
    public static string? StartScenario(SceneTree tree, string idOrNumber, ScenarioOptions? options = null)
    {
        var info = ScenarioCatalog.Find(idOrNumber);
        if (info is null) return $"Unknown scenario '{idOrNumber}'. Known: " + string.Join(", ", ScenarioCatalog.All.Select(s => $"{s.Number} {s.Id}"));
        options ??= new ScenarioOptions();
        options.PlayerName = AppSettings.EffectivePlayerName(SteamManager.PersonaName);
        LoadingScreen.Open(tree);
        try
        {
            var sim = ScenarioCatalog.Build(Content, info.Id, options);
            StartLocal(tree, sim, info.Id, options);
            return null;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            LoadingScreen.Close();
            return $"Scenario '{info.Name}' failed: {e.Message}";
        }
    }

    /// <summary>Loads a save as a singleplayer match. Returns an error message or null.</summary>
    public static string? LoadAndStart(SceneTree tree, string path)
    {
        LoadingScreen.Open(tree);
        try
        {
            var sim = SaveManager.Load(path, Content);
            if (sim.State.Match.IsMultiplayer)
            {
                LoadingScreen.Close();
                return "This is a multiplayer save. Open Multiplayer, create a lobby and pick it under Continue saved match.";
            }
            StartLocal(tree, sim);
            return null;
        }
        catch (Exception e) when (e is Simulation.Save.SaveGameException or ArgumentException or InvalidOperationException)
        {
            LoadingScreen.Close();
            return e.Message;
        }
    }

    /// <summary>Enters the game scene with a host session whose match was started from the lobby (DD-079): every
    /// seated player is already connected, so nobody has to be waited for.</summary>
    public static void StartHost(SceneTree tree, HostSession host, ITransport transport, string label, bool steamLobby)
    {
        Begin(tree, new MatchSession
        {
            Kind = SessionKind.Host,
            Sim = host.Simulation,
            Host = host,
            Transport = transport,
            LocalPlayerId = host.LocalPlayerId,
            TransportLabel = label,
            UsesSteamLobby = steamLobby,
        });
    }

    /// <summary>Enters the game scene with a connected client session that already received a snapshot.</summary>
    public static void StartClient(SceneTree tree, ClientSession client, ITransport transport, string label, bool steamLobby,
        string? address = null, ulong hostSteamId = 0)
    {
        LastRejoin = null;
        if (address is not null && client.ReconnectToken is { } token)
        {
            AppSettings.RejoinAddress = address;
            AppSettings.RejoinToken = Convert.ToHexString(token);
            AppSettings.Save();
        }
        Begin(tree, new MatchSession
        {
            Kind = SessionKind.Client,
            Client = client,
            Transport = transport,
            LocalPlayerId = client.PlayerId,
            TransportLabel = label,
            UsesSteamLobby = steamLobby,
            Rejoin = new RejoinTarget(address, hostSteamId, client.ReconnectToken, label, steamLobby),
        });
    }

    private static RejoinTarget? _lastRejoin;

    /// <summary>DD-078: the match this guest dropped out of ("Rejoin last match"). Steam matches are remembered for
    /// this app session; direct-connect matches also survive a restart through the settings file.</summary>
    public static RejoinTarget? LastRejoin
    {
        get => _lastRejoin ?? StoredRejoin(null);
        set
        {
            _lastRejoin = value;
            if (value is null && AppSettings.RejoinAddress.Length > 0)
            {
                AppSettings.RejoinAddress = "";
                AppSettings.RejoinToken = "";
                AppSettings.Save();
            }
        }
    }

    /// <summary>The stored direct-connect rejoin target, optionally only if it matches <paramref name="address"/>.</summary>
    public static RejoinTarget? StoredRejoin(string? address)
    {
        if (AppSettings.RejoinAddress.Length == 0 || (address is not null && AppSettings.RejoinAddress != address)) return null;
        try
        {
            var token = Convert.FromHexString(AppSettings.RejoinToken);
            return token.Length == ProtocolConstants.ReconnectTokenBytes
                ? new RejoinTarget(AppSettings.RejoinAddress, 0, token, $"Direct TCP {AppSettings.RejoinAddress}", false)
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static void Begin(SceneTree tree, MatchSession session)
    {
        if (Current is not null && !ReferenceEquals(Current, session)) Current.Dispose();
        Current = session;
        _pending = session;
        LoadingScreen.Open(tree); // already open when the match was created on the way here
        tree.ChangeSceneToFile(GameScenePath);
    }

    /// <summary>Returns and clears the pending match (null if the game scene was opened directly).</summary>
    public static MatchSession? Take()
    {
        var s = _pending;
        _pending = null;
        return s;
    }

    /// <summary>Ends the current match (closes network sessions) and shows the main menu.</summary>
    public static void ReturnToMenu(SceneTree tree, string? message = null)
    {
        Current?.Dispose();
        Current = null;
        MenuMessage = message;
        tree.ChangeSceneToFile(MenuScenePath);
    }

    public static int FirstHuman(GameSimulation sim)
    {
        foreach (var p in sim.State.Players.Values)
            if (p.Kind == PlayerKind.Human) return p.Id;
        return sim.State.Players.Keys.FirstOrDefault();
    }
}
