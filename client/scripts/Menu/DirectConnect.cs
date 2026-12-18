using System.Net.Sockets;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Direct connect over TCP (no NAT traversal, no encryption: LAN / localhost testing only).</summary>
public static class DirectConnect
{
    /// <summary>Hosts <paramref name="sim"/> on <paramref name="port"/>. Returns an error message or null.</summary>
    public static string? Host(SceneTree tree, GameSimulation sim, int port)
    {
        if (port is < 1 or > 65535) return "Invalid TCP port.";
        if (!sim.State.Match.IsMultiplayer || sim.State.Match.HostPlayerId <= 0)
            return "This match is not set up for multiplayer.";
        TcpTransport transport;
        try
        {
            transport = TcpTransport.Listen(port);
        }
        catch (SocketException e)
        {
            return $"Cannot listen on TCP port {port}: {e.Message}";
        }
        AppSettings.DirectPort = port;
        AppSettings.Save();
        GD.Print($"Direct connect: hosting on TCP port {transport.LocalPort}");
        MatchLauncher.StartHost(tree, sim, transport, $"Direct TCP :{transport.LocalPort}", steamLobby: false);
        return null;
    }

    /// <summary>Quick Play as a 2-human multiplayer match (host + one remote player), used by <c>--direct-host</c>.</summary>
    public static string? HostQuickPlay(SceneTree tree, int port)
    {
        var config = MatchConfigs.QuickPlay(AppSettings.EffectivePlayerName(SteamManager.PersonaName));
        config.Slots[1].Kind = SlotKind.Human;
        config.Slots[1].Name = "Player 2";
        config.IsMultiplayer = true;
        config.HostPlayerId = 1;
        config.DevMode = MatchLauncher.DevBuild;
        MatchLauncher.ApplyMapOverride(config);
        return Host(tree, MatchFactory.Create(MatchLauncher.Content, config), port);
    }

    /// <summary>Hosts a saved multiplayer match: humans reclaim their slots (lowest free slot over TCP).</summary>
    public static string? HostSave(SceneTree tree, string path, int port)
    {
        try
        {
            var sim = SaveManager.Load(path, MatchLauncher.Content);
            if (port is < 1 or > 65535) return "Invalid TCP port.";
        if (!sim.State.Match.IsMultiplayer) return "This is not a multiplayer save.";
            if (sim.State.Players.Values.Any(p => p.SteamId is > 0)) return "Restore Steam saves through a Steam lobby.";
            return Host(tree, sim, port);
        }
        catch (Exception e) when (e is Simulation.Save.SaveGameException or ArgumentException or InvalidOperationException)
        {
            return e.Message;
        }
    }

    /// <summary>Parses "host:port" (default port from settings).</summary>
    public static bool TryParse(string address, out string host, out int port)
    {
        host = address.Trim();
        port = AppSettings.DirectPort;
        var colon = host.LastIndexOf(':');
        if (colon > 0)
        {
            if (!int.TryParse(host[(colon + 1)..], out port) || port is < 1 or > 65535) return false;
            host = host[..colon];
        }
        return host.Length > 0;
    }
}
