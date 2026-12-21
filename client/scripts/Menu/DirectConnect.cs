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
    public static (MatchSetupScreen? Screen, string? Error) SaveLobby(string path, MatchSetupMode mode, int port = 0)
    {
        try
        {
            var sim = SaveManager.Load(path, MatchLauncher.Content);
            if (!sim.State.Match.IsMultiplayer) return (null, "This is not a multiplayer save.");
            if (mode == MatchSetupMode.DirectHost && port is < 1 or > 65535) return (null, "Invalid TCP port.");
            return (new MatchSetupScreen(sim, mode, port), null);
        }
        catch (Exception e) when (e is Simulation.Save.SaveGameException or ArgumentException or InvalidOperationException)
        {
            GD.PushWarning("Saved match: " + e.Message);
            return (null, e.Message);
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
