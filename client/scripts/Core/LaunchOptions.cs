using Godot;

namespace IslandEconomyRTS.Client.Core;

/// <summary>Command line options. User args go after "--" (e.g. <c>Godot --path client -- --smoke-test</c>);
/// engine args are checked too so flags also work without the separator. Values may be given as
/// <c>--flag value</c> or <c>--flag=value</c>.
/// <list type="bullet">
/// <item><c>--smoke-test</c>: headless smoke test (Quick Play driven through the UI layer, exit 0/1).</item>
/// <item><c>--screenshot=&lt;png&gt;</c>: smoke or scenario test also saves screenshots (windowed runs).</item>
/// <item><c>--scenario-test</c>: with <c>--scenario chains</c> or <c>--scenario pirates</c>, run that scenario's
/// end-to-end test (exit 0/1).</item>
/// <item><c>--scenario &lt;id|number&gt;</c>: start a development scenario directly (dev session).</item>
/// <item><c>--direct-host &lt;port&gt;</c>: host a Quick Play multiplayer match over TCP.</item>
/// <item><c>--direct-join &lt;host:port&gt;</c>: join a TCP host.</item>
/// <item><c>--map &lt;id&gt;</c>: Quick Play / <c>--direct-host</c> / smoke test on another map id, e.g. a generated
/// archipelago <c>proc_isles_g7_&lt;fair|rand&gt;_&lt;ns|rc|fc&gt;_&lt;players 1-10&gt;_&lt;seed&gt;_&lt;islands a|6-80&gt;_&lt;min&gt;&lt;max&gt;[j]</c>
/// (climate north/south, random or fair (DD-039); island classes t/s/m/l/h as smallest+largest, trailing <c>j</c> = shared start on huge mainlands), e.g.
/// <c>proc_isles_g7_fair_ns_4_1234_a_tl</c>, <c>proc_isles_g7_rand_ns_1_9_a_tl</c> (solo),
/// <c>proc_isles_g7_fair_fc_2_5_a_shj</c> or the 1000×1000 map <c>proc_isles_g7_rand_ns_10_1_80_lh</c>; default Four Isles).</item>
/// <item><c>--camera=x,y[,zoom[,quarter turns]][;x,y...]</c>: dev screenshots. Starts Quick Play, jumps the camera to each tile,
/// saves <c>cam_x_y.png</c> into the <c>--screenshot</c> directory and quits (windowed runs).</item>
/// <item><c>--photo=x,z,height,yaw,pitch[,lens[,sun]][;...]</c>: the same through the free camera of the photo mode (DD-170), saved as
/// <c>photo_1.png</c> and so on. Angles in degrees, <c>sun</c> turns the light. <c>@night,rain</c> at the end of a spot chooses its mood (<c>--atmosphere</c>).</item>
/// <item><c>--photo-path=&lt;json&gt;</c>: plays a saved camera path of the photo mode and quits, for videos (<c>tools/build/trailer.sh</c>).</item>
/// <item><c>--paint-sky=&lt;dir&gt;</c>: paints the clouds of the photo mode, copy <c>clouds.png</c> and <c>deck.png</c> to <c>client/assets/sky</c>.</item>
/// <item><c>--no-gui</c>: hides the HUD (world screenshots with <c>--camera</c>, <c>--art-lab</c>).</item>
/// <item><c>--art-lab[=island|coast|rivers|walls|mountain|peaks|range|regions|herds|residents|wildlife|cats|legends|doorstep|workers|residences|sheet|sheet:&lt;id,id&gt;]</c>: art sandbox in the real renderer: a small test island with every
/// asset category, the waterfront on all four sides, or every building model in rows. With <c>--camera</c> it saves screenshots and quits.</item>
/// <item><c>--atmosphere=&lt;time&gt;[,&lt;weather&gt;[,&lt;strength&gt;]]</c>: fixed time of day and weather (DD-117), e.g. <c>sunset,fog</c>,
/// <c>23.5,storm</c>. Times: an hour or dawn, noon, afternoon, golden, sunset, night. Weather: clear, rain, fog, storm;
/// <c>,strike</c> at the end holds a lightning. Tests and pictures
/// stay on a clear afternoon without it; <c>auto</c> lets them follow the match.</item>
/// <item><c>--regions=&lt;off|0.10...&gt;</c>: strength of the regional colours (DD-167) for comparisons, <c>off</c> = default palette everywhere.</item>
/// <item><c>--dev</c>: dev session (debug panel + dev actions) for normal matches.</item>
/// <item><c>--guide[=step]</c>: starts the beginner guide without the question at the start of the match (DD-118), e.g.
/// <c>--load-save=... --bench --guide=Bricks</c> to measure a step.</item>
/// <item><c>--guide-shots=&lt;dir&gt;</c>: dev screenshots of the beginner guide: question, every step of part 1 with its pointers
/// (Quick Play, windowed runs, size with <c>--shot-size</c>). With <c>--guide-part2</c> a test player plays part 2 through the marked
/// buttons instead, headless too: it ends with an error when a click leads nowhere.</item>
/// <item><c>--no-steam</c>: do not initialize Steam (also implied by the smoke test).</item>
/// <item><c>--profile-load[=seconds]</c>: print match build step timings and the cost of the minimap, tree and
/// territory rebuilds, then quit after the given real seconds (default 20; DD-019 large maps).</item>
/// <item><c>--profile-frames</c>: write per-frame section timings every 2 s to <c>user://profile-frames.ndjson</c>.</item>
/// <item><c>--bench</c>: performance test (DD-094): camera tour of about a minute through the match without frame limit, then a verdict
/// and a JSON result in <c>user://benchmarks</c>. Starts <c>--scenario lategame</c> unless another match is given. With
/// <c>--bench-out=&lt;json&gt;</c> (result file), <c>--bench-compare=&lt;json&gt;</c> (reports sections more than 10 % slower than that
/// result, exit 1), <c>--bench-quit</c> (no result screen), <c>--bench-sections=&lt;names&gt;</c>, <c>--bench-hide=&lt;renderers&gt;</c> and <c>--bench-buildings=&lt;n&gt;</c> (size, 500 to 8000).</item>
/// <item><c>--quality=&lt;low|medium|high|ultra&gt;</c>: graphics preset for this run only (never saved). With <c>--bench</c> also
/// <c>all</c>: every section runs once per preset. Pictures and tests use High unless told otherwise.</item>
/// <item><c>--gfx=&lt;option=value,...&gt;</c>: single graphics options for this run (names as in the settings file, e.g.
/// <c>--gfx=shadows=Off,aa=Fxaa,lines=800</c>), to measure what one effect costs.</item>
/// <item><c>--load-save &lt;path&gt;</c>: load a save file directly as a local match (e.g. to profile a long game).</item>
/// <item><c>--ui-gallery</c>: dev screen with every UI kit component and state (DD-087). With
/// <c>--screenshot=&lt;png&gt;</c> it saves one PNG per gallery page (<c>name_1.png</c>, ...) and quits (windowed runs).</item>
/// <item><c>--overlay-shots=&lt;dir&gt;</c>: dev screenshots of the Events log, match menu, victory, reconnect, player
/// lost banner and chat (windowed runs, with <c>--scenario chains</c> for a populated island).</item>
/// <item><c>--ship-shots=&lt;dir&gt;</c>: dev screenshots of a ship that sails and turns: selection ring, order marker and
/// wake (Quick Play, windowed runs).</item>
/// <item><c>--unit-shots=&lt;dir&gt;</c>: dev pictures of every land unit walking, fighting and dying, <c>--unit-motion=side|front|fight|death</c>
/// for one motion only (with <c>--scenario military</c>, windowed runs). With <c>--scenario battle</c>: a whole land battle.</item>
/// <item><c>--menu-shots=&lt;dir&gt;</c>: dev screenshots of every menu screen and dialog (with sample lobbies and
/// saves) at 1920 x 1080, plus the main menu at 1280 x 720 and 2560 x 1080, saved as PNGs into the directory, then
/// quits (windowed runs).</item>
/// <item><c>--splash-shots=&lt;dir&gt;</c>: renders the boot splash and the loading screen as PNGs into the directory, then
/// quits (windowed runs). Copy <c>boot_splash.png</c> to <c>client/assets/splash</c> after a change of the sea chart.</item>
/// </list></summary>
public static class LaunchOptions
{
    private static bool? _smoke;
    private static bool _consumed;

    /// <summary>Headless smoke test: start Quick Play, drive a few seconds of play through commands, exit 0/1.</summary>
    public static bool SmokeTest => _smoke ??= Has("--smoke-test");

    /// <summary>End-to-end scenario test: run the started scenario at 4x, check chains, walkers and panels, exit 0/1.</summary>
    public static bool ScenarioTest => Has("--scenario-test");

    /// <summary>Optional <c>--screenshot=&lt;path&gt;</c>: the smoke test saves a PNG of the match view (windowed runs only).</summary>
    public static string? ScreenshotPath => Value("--screenshot");

    public static string? SteamLobby => Value("+connect_lobby");
    public static string? Scenario => Value("--scenario") ?? (Bench && LoadSave is null && MapId is null && ArtLab is null ? "lategame" : null);
    /// <summary>Map of <c>--scenario midgame</c> (<c>--scenario-seed 7</c>), other scenarios only use it as match seed.</summary>
    public static ulong ScenarioSeed => ulong.TryParse(Value("--scenario-seed"), out var n) ? n : 1;
    public static string? DirectHost => Value("--direct-host");
    public static string? DirectJoin => Value("--direct-join");
    /// <summary>Network smoke extension (DD-078): the guest drops its connection, reconnects and chats.</summary>
    public static bool NetworkReconnect => Has("--network-reconnect");
    /// <summary>Network smoke extension (DD-079): a third process watches as a spectator; the host waits for it.</summary>
    public static bool NetworkSpectator => Has("--network-spectator");
    public static string? MapId => Value("--map");
    public static string? CameraShots => Value("--camera");
    /// <summary>Dev pictures through the free camera (<see cref="Game.PhotoShots"/>).</summary>
    public static string? PhotoShots => Value("--photo");
    /// <summary>Camera path that is played for a video (<see cref="Game.PhotoShots"/>).</summary>
    public static string? PhotoPath => Value("--photo-path");
    public static string? PaintSky => Value("--paint-sky");
    /// <summary>Building whose placement preview the camera screenshots show at the middle of the picture (with <c>--camera</c>).</summary>
    public static string? PlacePreview => Value("--place");
    /// <summary>Dev option <c>--grid</c>: painted tile grid without a build tool (pictures).</summary>
    public static bool Grid => Has("--grid");
    public static bool NoGui => Has("--no-gui") || ArtLab != null;
    /// <summary>Art sandbox (<see cref="Game.ArtLab"/>): "island", "coast", "fishing", "mountain", "ships[:options]" or "sheet[:ids]".</summary>
    public static string? ArtLab => Value("--art-lab") ?? (Has("--art-lab") ? "island" : null);
    /// <summary>Fixed time of day and weather, see <see cref="World.Atmosphere.TryParse"/>.</summary>
    public static string? Atmosphere => Value("--atmosphere");
    /// <summary>Influence of the regional palettes instead of <see cref="World.RegionStyle.MaxInfluence"/>, 0 = off.</summary>
    public static float? Regions => Value("--regions") is not { } text ? null : float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0f;
    public static bool DevFlag => Has("--dev");
    public static bool ProfileLoad => Has("--profile-load") || Value("--profile-load") != null;
    public static double ProfileLoadSeconds =>
        double.TryParse(Value("--profile-load"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : 20;
    public static bool ProfileFrames => Has("--profile-frames");
    /// <summary>Performance test (<see cref="Game.Benchmark"/>).</summary>
    public static bool Bench { get; } = Has("--bench");
    public static string? BenchOut => Value("--bench-out");
    public static string? BenchCompare => Value("--bench-compare");
    /// <summary>Only these sections of the tour, comma separated (quick checks while developing).</summary>
    public static string[]? BenchSections => Value("--bench-sections")?.Split(',');
    /// <summary>Renderers (child nodes of the match) hidden during the test, comma separated: what does one of them cost?</summary>
    public static string[] BenchHide => Value("--bench-hide")?.Split(',') ?? [];
    /// <summary>Dev option <c>--freeze</c>: the simulation stands still (pictures and GPU comparisons of the same moment).</summary>
    public static bool Freeze => Has("--freeze");
    public static bool BenchQuit => Has("--bench-quit");
    public static int? BenchBuildings => int.TryParse(Value("--bench-buildings"), out var n) ? n : null;
    /// <summary>Graphics preset of this run ("all" with <see cref="Bench"/>), null = the player's settings.</summary>
    public static string? Quality => Value("--quality");
    public static string? Gfx => Value("--gfx");
    /// <summary>Tests, pictures and measurements: they must not depend on the player's graphics settings or frame limits.</summary>
    public static bool Automated { get; } = Bench || SmokeTest || ScenarioTest || ProfileLoad || ProfileFrames || CameraShots is not null || PhotoShots is not null || PhotoPath is not null || PaintSky is not null || MenuShots is not null || SplashShots is not null
        || OverlayShots is not null || GuideShots is not null || ShipShots is not null || UnitShots is not null || UiGallery || Has("--network-smoke") || Has("--selection-shots") || Has("--profile-client");
    public static string? LoadSave => Value("--load-save");
    /// <summary>Dev UI kit gallery instead of the menu (screenshots with <see cref="ScreenshotPath"/>).</summary>
    public static bool UiGallery => Has("--ui-gallery");
    /// <summary>Dev menu screenshots into this directory (<see cref="Menu.MenuShots"/>).</summary>
    public static string? MenuShots => Value("--menu-shots");
    /// <summary>Renders the boot splash and the loading screen into this directory (<see cref="Menu.SplashShots"/>).</summary>
    public static string? SplashShots => Value("--splash-shots");
    /// <summary>Dev screenshots of the match overlays O01 to O05 into this directory (<see cref="Game.OverlayShots"/>).
    /// Combine with <c>--scenario chains</c> for a populated island, otherwise Quick Play starts.</summary>
    public static string? OverlayShots => Value("--overlay-shots");
    /// <summary>Dev screenshots of ship effects on the water into this directory (<see cref="Game.ShipShots"/>).</summary>
    public static string? ShipShots => Value("--ship-shots");
    /// <summary>Dev pictures of walking and fighting land units into this directory (<see cref="Game.UnitShots"/>).</summary>
    public static string? UnitShots => Value("--unit-shots");
    /// <summary>Only this motion: side, front, fight or death.</summary>
    public static string? UnitMotion => Value("--unit-motion");
    /// <summary>Dev option <c>--shot-size=1280x720</c>: windowed scenario tests render at this size (the settings file
    /// otherwise restores the saved window size), e.g. to check the HUD at 1280 x 720 and 2560 x 1080.</summary>
    public static Vector2I? ShotSize => Value("--shot-size")?.Split('x') is [var w, var h] && int.TryParse(w, out var x) && int.TryParse(h, out var y)
        ? new Vector2I(x, y) : null;
    /// <summary>Dev option <c>--guide</c>: starts the beginner guide (DD-118) without asking.</summary>
    public static bool Guide => Has("--guide") || GuideStep is not null;
    /// <summary>Step to start with (<c>--guide=Bricks</c>), e.g. to measure the guide in a loaded save.</summary>
    public static string? GuideStep => Value("--guide");
    /// <summary>Dev screenshots of the beginner guide into this directory (<see cref="Game.GuideShots"/>).</summary>
    public static string? GuideShots => Value("--guide-shots");
    /// <summary>With <c>--guide-shots</c>: plays part 2 of the guide instead (<see cref="Game.GuidePartTwoShots"/>).</summary>
    public static bool GuidePartTwo => Has("--guide-part2");
    public static bool NoSteam => Has("--no-steam") || SmokeTest || ScenarioTest;

    /// <summary>The start-up actions (scenario, direct host/join) run once; returning to the menu shows the menu.</summary>
    public static bool ConsumeStartupAction()
    {
        if (_consumed) return false;
        _consumed = true;
        return true;
    }

    private static IEnumerable<string> AllArgs() => OS.GetCmdlineUserArgs().Concat(OS.GetCmdlineArgs());

    private static bool Has(string flag) => AllArgs().Any(a => a == flag);

    private static string? Value(string flag)
    {
        foreach (var args in new[] { OS.GetCmdlineUserArgs(), OS.GetCmdlineArgs() })
        {
            for (var i = 0; i < args.Length; i++)
            {
                if (args[i].StartsWith(flag + "=", StringComparison.Ordinal)) return args[i][(flag.Length + 1)..];
                if (args[i] == flag && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) return args[i + 1];
            }
        }
        return null;
    }
}
