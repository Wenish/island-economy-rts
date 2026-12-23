using Godot;

namespace IslandEconomyRTS.Client.Core;

/// <summary>Frame limit for what the player does right now (DD-094): their own limit in a match, 30 in the menu, 15 while
/// another window is in front. A multiplayer host stays at 30 in the background, because its frames also serve the guests.
/// Tests, benchmarks and an explicit <c>--max-fps</c> keep the engine as they set it.</summary>
public sealed partial class FramePacer : Node
{
    private static bool _inMatch, _hosting;
    private static bool _focused = true;
    private static readonly bool Exempt = LaunchOptions.Automated || OS.GetCmdlineArgs().Contains("--max-fps");

    /// <summary>Set by the match when it starts and ends.</summary>
    public static void SetMatch(bool running, bool hosting)
    {
        (_inMatch, _hosting) = (running, hosting);
        Update();
    }

    public static int LimitFor(int own, bool inMatch, bool hosting, bool focused)
    {
        var cap = !focused ? hosting ? GraphicsSettings.BackgroundHostFps : GraphicsSettings.BackgroundFps : inMatch ? 0 : GraphicsSettings.MenuFps;
        return cap == 0 ? own : own == 0 ? cap : Math.Min(own, cap);
    }

    public static void Update()
    {
        if (!Exempt) Engine.MaxFps = LimitFor(AppSettings.MaxFps, _inMatch, _hosting, _focused);
    }

    public override void _Ready() => ProcessMode = ProcessModeEnum.Always;

    public override void _Notification(int what)
    {
        if (what != NotificationApplicationFocusIn && what != NotificationApplicationFocusOut) return;
        _focused = what == NotificationApplicationFocusIn;
        Update();
    }
}
