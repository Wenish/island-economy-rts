using System.Reflection;
using System.Runtime.InteropServices;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Steam;

namespace IslandEconomyRTS.Client.Steam;

/// <summary>Client-side owner of the Steam integration (isolated here; offline play never touches it).
/// Initializes <see cref="SteamService"/> at startup (non-fatal: the game runs offline with a status message),
/// pumps callbacks every frame (from <see cref="AppServices"/>) and lazily creates the lobby service.
/// NOT verified at runtime in development: needs a logged-in Steam client.</summary>
public static class SteamManager
{
    private static bool _resolverSet;

    public static SteamService? Service { get; private set; }
    public static SteamLobbyService? Lobby { get; private set; }

    public static bool IsRunning => Service?.IsRunning == true;
    public static string PersonaName => IsRunning ? Service!.PersonaName : "";
    public static ulong LocalSteamId => IsRunning ? Service!.LocalSteamId : 0;

    public static string StatusText
    {
        get
        {
            if (Service is null) return LaunchOptions.NoSteam ? "Steam: disabled (--no-steam)" : "Steam: set a project App ID in Settings and restart";
            return Service.IsRunning ? $"Steam: {Service.PersonaName} (App ID {Service.AppId})" : $"Steam: offline - {Service.StatusMessage}";
        }
    }

    public static void Initialize()
    {
        if (Service is not null || LaunchOptions.NoSteam) return;
        SetNativeResolver();
        var appId = AppSettings.SteamAppId;
        if (appId == 0) uint.TryParse(System.Environment.GetEnvironmentVariable("SteamAppId"), out appId);
        if (appId == 0 && OS.IsDebugBuild()) appId = SteamService.DevAppId;
        if (appId == 0 || (!OS.IsDebugBuild() && appId == SteamService.DevAppId)) return;
        Service = new SteamService(appId);
        try
        {
            Service.Initialize();
        }
        catch (Exception e)
        {
            // SteamService handles the expected failures; anything else must still not stop offline play.
            GD.PushWarning("Steam initialization failed: " + e.Message);
        }
        GD.Print(StatusText);
    }

    /// <summary>Lobby service (created on first use while Steam runs).</summary>
    public static SteamLobbyService? GetLobby()
    {
        if (!IsRunning) return null;
        Lobby ??= new SteamLobbyService(Service!, ContentLoader.Default.ContentHash, SaveGameSerializer.GameVersion);
        return Lobby;
    }

    public static void RunCallbacks()
    {
        if (!IsRunning) return;
        try
        {
            Service!.RunCallbacks();
        }
        catch (Exception e)
        {
            GD.PushError("Steam callbacks failed: " + e.Message);
        }
    }

    /// <summary>Opens the Steam overlay friends list (join a friend's game from there).</summary>
    public static void OpenFriendsOverlay()
    {
        if (IsRunning) Service!.OpenFriendsOverlay();
    }

    public static void Shutdown()
    {
        Lobby?.Dispose();
        Lobby = null;
        Service?.Shutdown();
    }

    /// <summary>Godot loads the game assemblies from its own directory layout (editor: .godot/mono/temp/bin,
    /// export: data_*/); point Steamworks.NET's P/Invokes at the native library next to the managed DLL.</summary>
    private static void SetNativeResolver()
    {
        if (_resolverSet) return;
        _resolverSet = true;
        try
        {
            var steamworks = SteamService.BindingAssembly;
            NativeLibrary.SetDllImportResolver(steamworks, Resolve);
        }
        catch (InvalidOperationException)
        {
            // A resolver is already registered for the assembly.
        }
    }

    private static IntPtr Resolve(string name, Assembly assembly, DllImportSearchPath? path)
    {
        if (!name.Contains("steam_api", StringComparison.Ordinal)) return IntPtr.Zero;
        var dir = System.IO.Path.GetDirectoryName(assembly.Location);
        if (string.IsNullOrEmpty(dir)) return IntPtr.Zero;
        var file = OperatingSystem.IsWindows() ? "steam_api64.dll" : OperatingSystem.IsMacOS() ? "libsteam_api.dylib" : "libsteam_api.so";
        foreach (var candidate in new[] { System.IO.Path.Combine(dir, file), System.IO.Path.Combine(AppContext.BaseDirectory, file) })
        {
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle)) return handle;
        }
        return IntPtr.Zero;
    }
}
