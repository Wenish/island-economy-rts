using Godot;

namespace IslandEconomyRTS.Client.Core;

/// <summary>User settings persisted in <c>user://settings.cfg</c> (Godot ConfigFile). Presentation only: nothing
/// here touches the simulation. <see cref="Apply"/> pushes window/UI values to the engine; the camera reads its
/// values when a match starts and whenever <see cref="Changed"/> fires.</summary>
public static class AppSettings
{
    public const string Path = "user://settings.cfg";

    public static float CameraPanSpeed { get; set; } = 1.1f;
    public static float CameraRotateSpeed { get; set; } = 1f;
    public static float CameraZoomSpeed { get; set; } = 1f;
    public static float ZoomMin { get; set; } = 7f;
    public static float ZoomMax { get; set; } = 85f;
    public static bool EdgeScroll { get; set; } = true;
    public static bool Fullscreen { get; set; }
    public static float UiScale { get; set; } = 1f;
    /// <summary>Autosave interval in game-independent real minutes (0 = off).</summary>
    public static int AutosaveMinutes { get; set; } = 5;
    /// <summary>Steam App ID override (0 = development default 480). Takes effect after a restart.</summary>
    public static uint SteamAppId { get; set; }
    public static string PlayerName { get; set; } = "";
    public static string LastDirectHost { get; set; } = "127.0.0.1";
    public static int DirectPort { get; set; } = 27960;
    /// <summary>DD-078: last direct-connect match as "host:port" plus its reconnect token (hex), so a guest can take
    /// back the slot even after the game was restarted.</summary>
    public static string RejoinAddress { get; set; } = "";
    public static string RejoinToken { get; set; } = "";
    public static bool SfxEnabled { get; set; } = true;
    /// <summary>DD-069: pirate zones, nest markers and legend on the maps and in the world ("Pirate waters").</summary>
    public static bool ShowPirateZones { get; set; } = true;

    public static event Action? Changed;

    private static bool _loaded;

    public static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        var cfg = new ConfigFile();
        if (cfg.Load(Path) != Error.Ok) return;
        CameraPanSpeed = (float)cfg.GetValue("camera", "pan_speed", CameraPanSpeed).AsDouble();
        CameraRotateSpeed = (float)cfg.GetValue("camera", "rotate_speed", CameraRotateSpeed).AsDouble();
        CameraZoomSpeed = (float)cfg.GetValue("camera", "zoom_speed", CameraZoomSpeed).AsDouble();
        ZoomMin = (float)cfg.GetValue("camera", "zoom_min", ZoomMin).AsDouble();
        ZoomMax = (float)cfg.GetValue("camera", "zoom_max", ZoomMax).AsDouble();
        EdgeScroll = cfg.GetValue("camera", "edge_scroll", EdgeScroll).AsBool();
        Fullscreen = cfg.GetValue("display", "fullscreen", Fullscreen).AsBool();
        UiScale = (float)cfg.GetValue("display", "ui_scale", UiScale).AsDouble();
        AutosaveMinutes = cfg.GetValue("game", "autosave_minutes", AutosaveMinutes).AsInt32();
        PlayerName = cfg.GetValue("game", "player_name", PlayerName).AsString();
        SfxEnabled = cfg.GetValue("audio", "sfx", SfxEnabled).AsBool();
        ShowPirateZones = cfg.GetValue("map", "show_pirate_zones", ShowPirateZones).AsBool();
        SteamAppId = (uint)Math.Max(0, cfg.GetValue("steam", "app_id", (long)SteamAppId).AsInt64());
        LastDirectHost = cfg.GetValue("network", "direct_host", LastDirectHost).AsString();
        DirectPort = cfg.GetValue("network", "direct_port", DirectPort).AsInt32();
        RejoinAddress = cfg.GetValue("network", "rejoin_address", RejoinAddress).AsString();
        RejoinToken = cfg.GetValue("network", "rejoin_token", RejoinToken).AsString();
        Sanitize();
    }

    public static void Save()
    {
        if (OS.GetCmdlineUserArgs().Contains("--network-smoke")) return;
        Sanitize();
        var cfg = new ConfigFile();
        cfg.SetValue("camera", "pan_speed", CameraPanSpeed);
        cfg.SetValue("camera", "rotate_speed", CameraRotateSpeed);
        cfg.SetValue("camera", "zoom_speed", CameraZoomSpeed);
        cfg.SetValue("camera", "zoom_min", ZoomMin);
        cfg.SetValue("camera", "zoom_max", ZoomMax);
        cfg.SetValue("camera", "edge_scroll", EdgeScroll);
        cfg.SetValue("display", "fullscreen", Fullscreen);
        cfg.SetValue("display", "ui_scale", UiScale);
        cfg.SetValue("game", "autosave_minutes", AutosaveMinutes);
        cfg.SetValue("game", "player_name", PlayerName);
        cfg.SetValue("audio", "sfx", SfxEnabled);
        cfg.SetValue("map", "show_pirate_zones", ShowPirateZones);
        cfg.SetValue("steam", "app_id", (long)SteamAppId);
        cfg.SetValue("network", "direct_host", LastDirectHost);
        cfg.SetValue("network", "direct_port", DirectPort);
        cfg.SetValue("network", "rejoin_address", RejoinAddress);
        cfg.SetValue("network", "rejoin_token", RejoinToken);
        var err = cfg.Save(Path);
        if (err != Error.Ok) GD.PushWarning($"Settings could not be saved: {err}");
        Changed?.Invoke();
    }

    private static void Sanitize()
    {
        CameraPanSpeed = Math.Clamp(CameraPanSpeed, 0.2f, 4f);
        CameraRotateSpeed = Math.Clamp(CameraRotateSpeed, 0.25f, 4f);
        CameraZoomSpeed = Math.Clamp(CameraZoomSpeed, 0.25f, 4f);
        ZoomMin = Math.Clamp(ZoomMin, 5f, 40f);
        ZoomMax = Math.Clamp(ZoomMax, ZoomMin + 5f, 140f);
        UiScale = Math.Clamp(UiScale, 0.75f, 2f);
        AutosaveMinutes = Math.Clamp(AutosaveMinutes, 0, 60);
        DirectPort = Math.Clamp(DirectPort, 1024, 65535);
        if (PlayerName.Length > 24) PlayerName = PlayerName[..24];
    }

    /// <summary>Window mode and UI scale. Skipped in headless runs.</summary>
    public static void Apply(SceneTree tree)
    {
        tree.Root.ContentScaleFactor = UiScale;
        if (DisplayServer.GetName() == "headless") return;
        var mode = DisplayServer.WindowGetMode();
        var full = mode is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;
        if (Fullscreen && !full) DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
        else if (!Fullscreen && full) DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
    }

    /// <summary>Name shown to other players: settings → Steam persona → "Player".</summary>
    public static string EffectivePlayerName(string? steamName)
    {
        if (!string.IsNullOrWhiteSpace(PlayerName)) return PlayerName.Trim();
        if (!string.IsNullOrWhiteSpace(steamName)) return steamName!;
        return "Player";
    }
}
