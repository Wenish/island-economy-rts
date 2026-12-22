using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Direct connect over TCP (no NAT traversal, no encryption: LAN / localhost testing only). Hosting opens
/// the shared lobby (DD-079) on <see cref="MatchSetupScreen"/>.</summary>
public static class DirectConnect
{
    /// <summary>Quick Play as a 2-player lobby (host + one remote player) that starts as soon as the second player
    /// took the free slot, used by <c>--direct-host</c>.</summary>
    public static MatchSetupScreen QuickPlayLobby(int port)
    {
        var config = MatchConfigs.QuickPlay(AppSettings.EffectivePlayerName(SteamManager.PersonaName));
        config.Slots[1].Kind = SlotKind.Human;
        config.Slots[1].Name = "Player 2";
        config.IsMultiplayer = true;
        config.HostPlayerId = 1;
        config.DevMode = MatchLauncher.DevBuild;
        MatchLauncher.ApplyMapOverride(config);
        return new MatchSetupScreen(MatchSetupMode.DirectHost, port) { Preset = config, AutoStart = true };
    }

    /// <summary>Lobby for a saved multiplayer match: players take their saved slots (by Steam id or name) or any
    /// free one. Returns the screen or an error message.</summary>
    public static (MatchSetupScreen? Screen, string? Error) SaveLobby(string path, MatchSetupMode mode, int port = 0, Action<MatchSetupScreen>? setup = null)
    {
        try
        {
            var sim = SaveManager.Load(path, MatchLauncher.Content);
            if (!sim.State.Match.IsMultiplayer) return (null, "This is not a multiplayer save.");
            if (mode == MatchSetupMode.DirectHost && port is < 1 or > 65535) return (null, "Invalid TCP port.");
            var screen = new MatchSetupScreen(sim, mode, port);
            setup?.Invoke(screen);
            return (screen, null);
        }
        catch (Exception e) when (e is Simulation.Save.SaveGameException or ArgumentException or InvalidOperationException)
        {
            GD.PushWarning("Saved match: " + e.Message);
            return (null, e.Message);
        }
    }

    /// <summary>True for this PC (127.x, localhost, ::1): recent entries show "This PC".</summary>
    public static bool IsLocalHost(string host) =>
        host.StartsWith("127.", StringComparison.Ordinal) || host is "::1" || string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when <paramref name="host"/> is an IPv4 address or a DNS name.</summary>
    public static bool IsValidHost(string host) => Uri.CheckHostName(host.Trim()) is UriHostNameType.IPv4 or UriHostNameType.Dns;

    /// <summary>IPv4 addresses other players can use to reach this PC, with the adapter name (frame 04 "Hosting
    /// yourself?"). Loopback and link-local addresses are left out.</summary>
    public static List<(string Address, string Adapter)> LocalAddresses()
    {
        var list = new List<(string, string)>();
        if (DisplayServer.GetName() == "headless") return list;
        foreach (var iface in IP.GetLocalInterfaces())
        {
            var adapter = iface.TryGetValue("friendly", out var f) && f.AsString().Length > 0 ? f.AsString()
                : iface.TryGetValue("name", out var n) ? n.AsString() : "Network adapter";
            if (!iface.TryGetValue("addresses", out var addresses)) continue;
            foreach (var a in addresses.AsStringArray())
            {
                if (Uri.CheckHostName(a) != UriHostNameType.IPv4 || a.StartsWith("127.", StringComparison.Ordinal) || a.StartsWith("169.254.", StringComparison.Ordinal)) continue;
                if (list.Any(e => e.Item1 == a)) continue;
                list.Add((a, adapter));
            }
        }
        return list.OrderBy(e => e.Item1.StartsWith("192.168.", StringComparison.Ordinal) ? 0 : 1).ThenBy(e => e.Item1, StringComparer.Ordinal).ToList();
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
