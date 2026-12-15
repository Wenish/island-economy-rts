using Godot;

namespace IslandEconomyRTS.Client.Core;

public static class AppInfo
{
    public static string Version => ProjectSettings.GetSetting("application/config/version", "0.0.1").AsString();
    public static string Title => $"Island Economy RTS {Version}";
}
