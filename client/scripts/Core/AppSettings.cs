using Godot;
using IslandEconomyRTS.Client.Audio;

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
    public static DisplayWindowMode WindowMode { get; set; } = DisplayWindowMode.Windowed;
    /// <summary>Window size in Windowed mode (physical pixels).</summary>
    public static Vector2I WindowSize { get; set; } = new(1600, 900);
    /// <summary>Screen index (-1 = keep the current screen).</summary>
    public static int Monitor { get; set; } = -1;
    public static bool VSync { get; set; } = true;
    /// <summary>Frame rate limit in a match (0 = unlimited), see <see cref="FramePacer"/> for menu and background.</summary>
    public static int MaxFps { get; set; } = GraphicsSettings.DefaultMaxFps;
    /// <summary>DD-094: the "runs slowly" hint was shown, it never comes twice.</summary>
    public static bool LowFpsHintShown { get; set; }
    /// <summary>Auto UI scale (DD-087, design README rule 10): window height / 1080, never below 80 %.</summary>
    public static bool UiScaleAuto { get; set; } = true;
    /// <summary>Manual UI scale (0.8 to 1.5) used when <see cref="UiScaleAuto"/> is off. 1.0 = design pixels 1:1.</summary>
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
    /// <summary>DD-118: a new match asks whether to start the beginner guide.</summary>
    public static bool OfferGuide { get; set; } = true;
    /// <summary>DD-118: match and step of the running guide ("" = none), so it goes on after loading or rejoining.</summary>
    public static string GuideMatch { get; set; } = "";
    public static string GuideStep { get; set; } = "";
    /// <summary>DD-135: volumes of master and the four buses, and whether the game is silent in the background.</summary>
    public static AudioVolumes Audio { get; set; } = AudioVolumes.Default;
    /// <summary>DD-069: pirate zones, nest markers and legend on the maps and in the world ("Pirate waters").</summary>
    public static bool ShowPirateZones { get; set; } = true;
    /// <summary>DD-088: painted tile grid on the ground all the time. Off: only while a build tool is active.</summary>
    public static bool AlwaysShowGrid { get; set; }
    /// <summary>DD-117: off = always afternoon, always clear.</summary>
    public static bool DayNightCycle { get; set; } = true;
    public static bool WeatherEffects { get; set; } = true;
    /// <summary>Map layer toggles: territory colours, own trade routes, crop icons (large map only, DD-115).</summary>
    public static bool ShowTerritory { get; set; } = true;
    public static bool ShowFertility { get; set; }
    public static bool ShowRoutes { get; set; } = true;
    /// <summary>Small minimap zoom (H01): tiles across the frame. Values at or above the whole map show the whole map.</summary>
    public static float MinimapSpan { get; set; } = 160f;
    public const float MinimapSpanMin = 64f, MinimapSpanMax = 5000f;
    /// <summary>Goods pinned to the top bar (H04), in order. Default Wood, Tools, Bricks, Food, Cloth, Alcohol.</summary>
    public static readonly string[] DefaultPinnedGoods = ["wood", "tools", "bricks", "food", "cloth", "alcohol"];
    public static List<string> PinnedGoods { get; set; } = [.. DefaultPinnedGoods];

    /// <summary>Design README rule 10 / Settings, Display: where the extra width of 21:9 goes during play.</summary>
    public static WideScreenLayout WideLayout { get; set; } = WideScreenLayout.Edges;

    /// <summary>Direct connect "Recent" list (frame 04): the last <see cref="RecentHostLimit"/> hosts, newest first.</summary>
    public static List<RecentHost> RecentHosts { get; } = new();

    /// <summary>Entries kept in <see cref="RecentHosts"/>.</summary>
    public const int RecentHostLimit = 5;

    /// <summary>Puts <paramref name="host"/>:<paramref name="port"/> on top of <see cref="RecentHosts"/> (keeps the old
    /// label when <paramref name="label"/> is empty) and trims the list. Call <see cref="Save"/> afterwards.</summary>
    public static void RememberHost(string host, int port, string? label = null)
    {
        host = host.Trim();
        if (host.Length == 0) return;
        var old = RecentHosts.FindIndex(r => string.Equals(r.Host, host, StringComparison.OrdinalIgnoreCase) && r.Port == port);
        var keep = old >= 0 ? RecentHosts[old].Label : "";
        if (old >= 0) RecentHosts.RemoveAt(old);
        RecentHosts.Insert(0, new RecentHost(host, port, string.IsNullOrWhiteSpace(label) ? keep : label.Trim(), DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
        if (RecentHosts.Count > RecentHostLimit) RecentHosts.RemoveRange(RecentHostLimit, RecentHosts.Count - RecentHostLimit);
    }

    public static event Action? Changed;

    private static bool _loaded;

    public static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        var cfg = new ConfigFile();
        var loaded = cfg.Load(Path) == Error.Ok;
        LoadGraphics(cfg);
        ApplyLaunchGraphics();
        if (!loaded) return;
        CameraPanSpeed = (float)cfg.GetValue("camera", "pan_speed", CameraPanSpeed).AsDouble();
        CameraRotateSpeed = (float)cfg.GetValue("camera", "rotate_speed", CameraRotateSpeed).AsDouble();
        CameraZoomSpeed = (float)cfg.GetValue("camera", "zoom_speed", CameraZoomSpeed).AsDouble();
        ZoomMin = (float)cfg.GetValue("camera", "zoom_min", ZoomMin).AsDouble();
        ZoomMax = (float)cfg.GetValue("camera", "zoom_max", ZoomMax).AsDouble();
        EdgeScroll = cfg.GetValue("camera", "edge_scroll", EdgeScroll).AsBool();
        WindowMode = cfg.HasSectionKey("display", "window_mode")
            ? (DisplayWindowMode)cfg.GetValue("display", "window_mode", (int)WindowMode).AsInt32()
            : cfg.GetValue("display", "fullscreen", false).AsBool() ? DisplayWindowMode.Borderless : DisplayWindowMode.Windowed;
        WindowSize = new Vector2I(cfg.GetValue("display", "window_width", WindowSize.X).AsInt32(),
            cfg.GetValue("display", "window_height", WindowSize.Y).AsInt32());
        Monitor = cfg.GetValue("display", "monitor", Monitor).AsInt32();
        VSync = cfg.GetValue("display", "vsync", VSync).AsBool();
        UiScaleAuto = cfg.GetValue("display", "ui_scale_auto", UiScaleAuto).AsBool();
        UiScale = (float)cfg.GetValue("display", "ui_scale", UiScale).AsDouble();
        AutosaveMinutes = cfg.GetValue("game", "autosave_minutes", AutosaveMinutes).AsInt32();
        PlayerName = cfg.GetValue("game", "player_name", PlayerName).AsString();
        OfferGuide = cfg.GetValue("guide", "offer", OfferGuide).AsBool();
        GuideMatch = cfg.GetValue("guide", "match", GuideMatch).AsString();
        GuideStep = cfg.GetValue("guide", "step", GuideStep).AsString();
        Audio = LoadAudio(cfg);
        ShowPirateZones = cfg.GetValue("map", "show_pirate_zones", ShowPirateZones).AsBool();
        AlwaysShowGrid = cfg.GetValue("map", "always_show_grid", AlwaysShowGrid).AsBool();
        DayNightCycle = cfg.GetValue("atmosphere", "day_night", DayNightCycle).AsBool();
        WeatherEffects = cfg.GetValue("atmosphere", "weather", WeatherEffects).AsBool();
        ShowTerritory = cfg.GetValue("map", "show_territory", ShowTerritory).AsBool();
        ShowFertility = cfg.GetValue("map", "show_fertility", ShowFertility).AsBool();
        ShowRoutes = cfg.GetValue("map", "show_routes", ShowRoutes).AsBool();
        MinimapSpan = (float)cfg.GetValue("map", "minimap_span", MinimapSpan).AsDouble();
        if (cfg.HasSectionKey("hud", "pinned_goods"))
            PinnedGoods = cfg.GetValue("hud", "pinned_goods").AsString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        SteamAppId = (uint)Math.Max(0, cfg.GetValue("steam", "app_id", (long)SteamAppId).AsInt64());
        LastDirectHost = cfg.GetValue("network", "direct_host", LastDirectHost).AsString();
        DirectPort = cfg.GetValue("network", "direct_port", DirectPort).AsInt32();
        RejoinAddress = cfg.GetValue("network", "rejoin_address", RejoinAddress).AsString();
        RejoinToken = cfg.GetValue("network", "rejoin_token", RejoinToken).AsString();
        WideLayout = (WideScreenLayout)cfg.GetValue("display", "wide_layout", (int)WideLayout).AsInt32();
        RecentHosts.Clear();
        foreach (var line in cfg.GetValue("network", "recent_hosts", Array.Empty<string>()).AsStringArray())
            if (RecentHost.Parse(line) is { } r) RecentHosts.Add(r);
        Sanitize();
    }

    /// <summary>Volumes. A file from before them with sound effects switched off starts with effects and interface at 0.</summary>
    internal static AudioVolumes LoadAudio(ConfigFile cfg)
    {
        var d = AudioVolumes.Default;
        if (!cfg.HasSectionKey("audio", "master"))
            return cfg.GetValue("audio", "sfx", true).AsBool() ? d : d with { Effects = 0f, Interface = 0f };
        float V(string key, float fallback) => (float)cfg.GetValue("audio", key, fallback).AsDouble();
        return new AudioVolumes(V("master", d.Master), V("music", d.Music), V("ambience", d.Ambience), V("effects", d.Effects),
            V("interface", d.Interface), cfg.GetValue("audio", "mute_in_background", d.MuteInBackground).AsBool()).Clamped();
    }

    /// <summary>Graphics and frame limit. A new PC and a file from before the graphics settings (then with "unlimited" as its
    /// default) start with the safe preset and the safe limit.</summary>
    internal static void LoadGraphics(ConfigFile cfg)
    {
        MaxFps = cfg.GetValue("display", "max_fps", GraphicsSettings.DefaultMaxFps).AsInt32();
        if (cfg.HasSectionKey("graphics", "options"))
        {
            GraphicsSettings.Options = GraphicsSettings.Options.With(cfg.GetValue("graphics", "options").AsString());
            LowFpsHintShown = cfg.GetValue("graphics", "low_fps_hint_shown", false).AsBool();
        }
        else if (MaxFps == 0) MaxFps = GraphicsSettings.DefaultMaxFps;
    }

    /// <summary>Graphics of this run only: <c>--quality</c>, <c>--gfx</c>, and High for pictures and tests.</summary>
    private static void ApplyLaunchGraphics()
    {
        if (Enum.TryParse<GraphicsPreset>(LaunchOptions.Quality, true, out var preset)) GraphicsSettings.Options = GraphicsOptions.Of(preset);
        else if (LaunchOptions.Automated && !LaunchOptions.Bench) GraphicsSettings.Options = GraphicsOptions.High;
        if (LaunchOptions.Gfx is { } gfx) GraphicsSettings.Options = GraphicsSettings.Options.With(gfx);
    }

    private static bool GraphicsOverridden => LaunchOptions.Quality is not null || LaunchOptions.Gfx is not null || LaunchOptions.Automated;

    public static void Save()
    {
        if (OS.GetCmdlineUserArgs().Contains("--network-smoke") || LaunchOptions.Bench) return;
        Sanitize();
        var cfg = new ConfigFile();
        cfg.SetValue("camera", "pan_speed", CameraPanSpeed);
        cfg.SetValue("camera", "rotate_speed", CameraRotateSpeed);
        cfg.SetValue("camera", "zoom_speed", CameraZoomSpeed);
        cfg.SetValue("camera", "zoom_min", ZoomMin);
        cfg.SetValue("camera", "zoom_max", ZoomMax);
        cfg.SetValue("camera", "edge_scroll", EdgeScroll);
        cfg.SetValue("display", "window_mode", (int)WindowMode);
        cfg.SetValue("display", "window_width", WindowSize.X);
        cfg.SetValue("display", "window_height", WindowSize.Y);
        cfg.SetValue("display", "monitor", Monitor);
        cfg.SetValue("display", "vsync", VSync);
        cfg.SetValue("display", "max_fps", MaxFps);
        cfg.SetValue("display", "ui_scale_auto", UiScaleAuto);
        cfg.SetValue("display", "ui_scale", UiScale);
        cfg.SetValue("game", "autosave_minutes", AutosaveMinutes);
        cfg.SetValue("game", "player_name", PlayerName);
        cfg.SetValue("guide", "offer", OfferGuide);
        cfg.SetValue("guide", "match", GuideMatch);
        cfg.SetValue("guide", "step", GuideStep);
        cfg.SetValue("audio", "master", Audio.Master);
        cfg.SetValue("audio", "music", Audio.Music);
        cfg.SetValue("audio", "ambience", Audio.Ambience);
        cfg.SetValue("audio", "effects", Audio.Effects);
        cfg.SetValue("audio", "interface", Audio.Interface);
        cfg.SetValue("audio", "mute_in_background", Audio.MuteInBackground);
        cfg.SetValue("map", "show_pirate_zones", ShowPirateZones);
        cfg.SetValue("map", "always_show_grid", AlwaysShowGrid);
        cfg.SetValue("atmosphere", "day_night", DayNightCycle);
        cfg.SetValue("atmosphere", "weather", WeatherEffects);
        cfg.SetValue("map", "show_territory", ShowTerritory);
        cfg.SetValue("map", "show_fertility", ShowFertility);
        cfg.SetValue("map", "show_routes", ShowRoutes);
        cfg.SetValue("map", "minimap_span", MinimapSpan);
        cfg.SetValue("hud", "pinned_goods", string.Join(",", PinnedGoods));
        cfg.SetValue("steam", "app_id", (long)SteamAppId);
        cfg.SetValue("network", "direct_host", LastDirectHost);
        cfg.SetValue("network", "direct_port", DirectPort);
        cfg.SetValue("network", "rejoin_address", RejoinAddress);
        cfg.SetValue("network", "rejoin_token", RejoinToken);
        cfg.SetValue("display", "wide_layout", (int)WideLayout);
        if (!GraphicsOverridden)
        {
            cfg.SetValue("graphics", "options", GraphicsSettings.Options.Serialize());
            cfg.SetValue("graphics", "low_fps_hint_shown", LowFpsHintShown);
        }
        else if (new ConfigFile() is var old && old.Load(Path) == Error.Ok && old.HasSection("graphics"))
            foreach (var key in old.GetSectionKeys("graphics")) cfg.SetValue("graphics", key, old.GetValue("graphics", key));
        cfg.SetValue("network", "recent_hosts", RecentHosts.Select(r => r.Serialize()).ToArray());
        var err = cfg.Save(Path);
        if (err != Error.Ok) GD.PushWarning($"Settings could not be saved: {err}");
        Changed?.Invoke();
    }

    private static void Sanitize()
    {
        Audio = Audio.Clamped();
        CameraPanSpeed = Math.Clamp(CameraPanSpeed, 0.2f, 4f);
        CameraRotateSpeed = Math.Clamp(CameraRotateSpeed, 0.25f, 4f);
        CameraZoomSpeed = Math.Clamp(CameraZoomSpeed, 0.25f, 4f);
        MinimapSpan = float.IsFinite(MinimapSpan) ? Math.Clamp(MinimapSpan, MinimapSpanMin, MinimapSpanMax) : 160f;
        ZoomMin = Math.Clamp(ZoomMin, 5f, 40f);
        ZoomMax = Math.Clamp(ZoomMax, ZoomMin + 5f, 140f);
        if (!Enum.IsDefined(WindowMode)) WindowMode = DisplayWindowMode.Windowed;
        WindowSize = new Vector2I(Math.Clamp(WindowSize.X, 800, 7680), Math.Clamp(WindowSize.Y, 600, 4320));
        Monitor = Math.Max(-1, Monitor);
        MaxFps = Math.Clamp(MaxFps, 0, 1000);
        UiScale = Math.Clamp(UiScale, 0.8f, 1.5f);
        AutosaveMinutes = Math.Clamp(AutosaveMinutes, 0, 60);
        DirectPort = Math.Clamp(DirectPort, 1024, 65535);
        if (PlayerName.Length > 24) PlayerName = PlayerName[..24];
        PinnedGoods = PinnedGoods.Where(g => g.Length > 0).Distinct(StringComparer.Ordinal).Take(12).ToList();
        if (!Enum.IsDefined(WideLayout)) WideLayout = WideScreenLayout.Edges;
        if (RecentHosts.Count > RecentHostLimit) RecentHosts.RemoveRange(RecentHostLimit, RecentHosts.Count - RecentHostLimit);
    }

    /// <summary>Logical design size of the UI (project.godot viewport). Every UI pixel value is authored for it.</summary>
    public static readonly Vector2 DesignSize = new(1920, 1080);

    /// <summary>Smallest logical canvas the layout supports (1280 x 720 at 80 %).</summary>
    public static readonly Vector2 MinLogicalSize = new(1600, 900);

    /// <summary>UI scale for a window of <paramref name="window"/> physical pixels: auto = height / 1080 (also
    /// limited by width / 1600 so the 1600 px content column always fits), manual = <see cref="UiScale"/>.
    /// Both never go below 80 %. Manual values that would push the canvas under 1600 x 900 are capped so
    /// nothing leaves the screen.</summary>
    public static float UiScaleFor(Vector2 window)
    {
        if (window.X <= 0 || window.Y <= 0) return 1f;
        var fit = Math.Min(window.Y / MinLogicalSize.Y, window.X / MinLogicalSize.X);
        var scale = UiScaleAuto
            ? Math.Min(window.Y / DesignSize.Y, window.X / MinLogicalSize.X)
            : Math.Min(Math.Clamp(UiScale, 0.8f, 1.5f), fit);
        return Math.Max(0.8f, scale);
    }

    /// <summary>Current effective UI scale (1 UI pixel = this many physical pixels).</summary>
    public static float EffectiveUiScale { get; private set; } = 1f;

    private static Window? _scaledRoot;

    /// <summary>Sets <c>Root.ContentScaleFactor</c> so the canvas_items stretch (base 1920 x 1080, aspect expand)
    /// ends up at <see cref="UiScaleFor"/>. The 3D view keeps rendering at the full window resolution.</summary>
    public static void ApplyUiScale(Window root)
    {
        if (_scaledRoot != root)
        {
            _scaledRoot = root;
            root.SizeChanged += () => ApplyUiScale(root);
        }
        var window = (Vector2)root.Size;
        var stretch = Math.Min(window.X / DesignSize.X, window.Y / DesignSize.Y);
        EffectiveUiScale = UiScaleFor(window);
        var factor = stretch > 0 ? EffectiveUiScale / stretch : 1f;
        if (!Mathf.IsEqualApprox(root.ContentScaleFactor, factor)) root.ContentScaleFactor = factor;
    }

    private static string? _appliedWindow;

    /// <summary>UI scale, graphics quality, frame limit, VSync and window geometry. Window calls are skipped in headless
    /// runs, and the geometry is only touched when its settings changed, so saving unrelated settings never moves
    /// or resizes a window the player arranged by hand.</summary>
    public static void Apply(SceneTree tree)
    {
        ApplyUiScale(tree.Root);
        GraphicsSettings.Apply(tree.Root);
        FramePacer.Update();
        if (DisplayServer.GetName() == "headless") return;
        DisplayServer.WindowSetVsyncMode(VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        var signature = $"{WindowMode}:{WindowSize}:{Monitor}";
        if (signature == _appliedWindow) return;
        _appliedWindow = signature;
        if (Monitor >= 0 && Monitor < DisplayServer.GetScreenCount() && DisplayServer.WindowGetCurrentScreen() != Monitor)
            DisplayServer.WindowSetCurrentScreen(Monitor);
        DisplayServer.WindowSetMode(WindowMode switch
        {
            DisplayWindowMode.Fullscreen => DisplayServer.WindowMode.ExclusiveFullscreen,
            DisplayWindowMode.Borderless => DisplayServer.WindowMode.Fullscreen,
            _ => DisplayServer.WindowMode.Windowed,
        });
        if (WindowMode != DisplayWindowMode.Windowed) return;
        var usable = DisplayServer.ScreenGetUsableRect(DisplayServer.WindowGetCurrentScreen());
        var size = new Vector2I(Math.Min(WindowSize.X, usable.Size.X), Math.Min(WindowSize.Y, usable.Size.Y));
        DisplayServer.WindowSetSize(size);
        DisplayServer.WindowSetPosition(usable.Position + (usable.Size - size) / 2);
    }

    /// <summary>Size of a screen (-1 = the window's current screen) in physical pixels.</summary>
    public static Vector2I ScreenSize(int monitor)
    {
        if (DisplayServer.GetName() == "headless") return new Vector2I(7680, 4320);
        var screen = monitor >= 0 && monitor < DisplayServer.GetScreenCount() ? monitor : DisplayServer.WindowGetCurrentScreen();
        return DisplayServer.ScreenGetSize(screen);
    }

    /// <summary>Name shown to other players: settings → Steam persona → "Player".</summary>
    public static string EffectivePlayerName(string? steamName)
    {
        if (!string.IsNullOrWhiteSpace(PlayerName)) return PlayerName.Trim();
        if (!string.IsNullOrWhiteSpace(steamName)) return steamName!;
        return "Player";
    }
}

/// <summary>Where the extra width of a 21:9 screen goes during play. Stored as int in the settings file.</summary>
public enum WideScreenLayout
{
    /// <summary>Side panels sit at the screen edges, the world gets the middle.</summary>
    Edges = 0,
    /// <summary>The HUD stays in a centred 16:9 area.</summary>
    Centered = 1,
}

/// <summary>One "Recent" direct connect host: address, port, who it was (host name or "This PC") and when.</summary>
public sealed record RecentHost(string Host, int Port, string Label, long UnixSeconds)
{
    /// <summary>"host|port|label|unix" (label without "|").</summary>
    public string Serialize() => $"{Host}|{Port}|{Label.Replace('|', ' ')}|{UnixSeconds}";

    /// <summary>Parses <see cref="Serialize"/> output, null for malformed lines.</summary>
    public static RecentHost? Parse(string line)
    {
        var p = line.Split('|');
        if (p.Length != 4 || p[0].Length == 0 || !int.TryParse(p[1], out var port) || port is < 1 or > 65535 || !long.TryParse(p[3], out var t)) return null;
        return new RecentHost(p[0], port, p[2], t);
    }
}

/// <summary>Fullscreen = exclusive fullscreen, Borderless = borderless fullscreen window. Stored as int in the settings file.</summary>
public enum DisplayWindowMode
{
    Fullscreen = 0,
    Borderless = 1,
    Windowed = 2,
}
