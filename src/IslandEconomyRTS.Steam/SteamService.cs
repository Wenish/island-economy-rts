using System.Globalization;
using Steamworks;

namespace IslandEconomyRTS.Steam;

public enum SteamStatus
{
    NotInitialized,
    Running,
    /// <summary>Steam unavailable (client not running, not logged in, native library missing, ...).
    /// The game keeps running offline; <see cref="SteamService.StatusMessage"/> says why.</summary>
    Unavailable,
    ShutDown,
}

/// <summary>Owns the Steam API lifetime. Call <see cref="Initialize"/> once at startup, <see cref="RunCallbacks"/>
/// every frame from the main thread, and <see cref="Shutdown"/> on exit. Never throws when Steam is
/// unavailable: offline play must keep working (scope: "Game must run offline without Steam").</summary>
public sealed class SteamService : IDisposable
{
    /// <summary>Valve's public test app (Spacewar). Development default until the game has its own App ID.</summary>
    public const uint DevAppId = 480;

    public SteamService(uint appId = DevAppId)
    {
        AppId = appId;
    }

    public uint AppId { get; }
    public SteamStatus Status { get; private set; } = SteamStatus.NotInitialized;
    public string StatusMessage { get; private set; } = "Steam not initialized";
    public bool IsRunning => Status == SteamStatus.Running;

    /// <summary>Local user's Steam id (0 if not running).</summary>
    public ulong LocalSteamId { get; private set; }

    /// <summary>Local user's display (persona) name ("" if not running).</summary>
    public string PersonaName { get; private set; } = "";

    /// <summary>Initializes Steamworks with <see cref="AppId"/> (passed via the SteamAppId environment
    /// variable, so no steam_appid.txt is required in development). Returns true on success.</summary>
    public bool Initialize()
    {
        if (Status == SteamStatus.Running) return true;
        try
        {
            if (!Packsize.Test())
                return Fail("Steamworks.NET was built for another platform (packsize mismatch).");
            if (!DllCheck.Test())
                return Fail("Steam API native library version mismatch.");

            var appId = AppId.ToString(CultureInfo.InvariantCulture);
            Environment.SetEnvironmentVariable("SteamAppId", appId);
            Environment.SetEnvironmentVariable("SteamGameId", appId);

            var result = SteamAPI.InitEx(out var error);
            if (result != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
            {
                var hint = result switch
                {
                    ESteamAPIInitResult.k_ESteamAPIInitResult_NoSteamClient => "Steam is not running or not logged in.",
                    ESteamAPIInitResult.k_ESteamAPIInitResult_VersionMismatch => "The Steam client is older than the game's Steam API.",
                    _ => "Steam initialization failed.",
                };
                return Fail(string.IsNullOrWhiteSpace(error) ? hint : $"{hint} ({error})");
            }

            LocalSteamId = SteamUser.GetSteamID().m_SteamID;
            PersonaName = SteamFriends.GetPersonaName() ?? "";
            SteamNetworkingUtils.InitRelayNetworkAccess();
            Status = SteamStatus.Running;
            StatusMessage = $"Steam connected as {PersonaName} (App ID {AppId})";
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or TypeInitializationException)
        {
            return Fail("Steam API library could not be loaded: " + ex.Message);
        }
    }

    public static System.Reflection.Assembly BindingAssembly => typeof(SteamAPI).Assembly;
    public void OpenFriendsOverlay()
    {
        if (IsRunning) SteamFriends.ActivateGameOverlay("Friends");
    }

    /// <summary>Dispatches Steam callbacks (lobby/network events). Call once per frame on the main thread.</summary>
    public void RunCallbacks()
    {
        if (Status == SteamStatus.Running) SteamAPI.RunCallbacks();
    }

    /// <summary>Display name of any Steam user (falls back to the id).</summary>
    public string GetPersonaName(ulong steamId)
    {
        if (!IsRunning) return steamId.ToString(CultureInfo.InvariantCulture);
        if (steamId == LocalSteamId) return PersonaName;
        var name = SteamFriends.GetFriendPersonaName(new CSteamID(steamId));
        return string.IsNullOrEmpty(name) || name == "[unknown]" ? steamId.ToString(CultureInfo.InvariantCulture) : name;
    }

    public void Shutdown()
    {
        if (Status != SteamStatus.Running) return;
        SteamAPI.Shutdown();
        Status = SteamStatus.ShutDown;
        StatusMessage = "Steam shut down";
        LocalSteamId = 0;
    }

    public void Dispose() => Shutdown();

    private bool Fail(string message)
    {
        Status = SteamStatus.Unavailable;
        StatusMessage = message;
        return false;
    }
}
