using Godot;
using IslandEconomyRTS.Client.Audio;
using IslandEconomyRTS.Client.Steam;

namespace IslandEconomyRTS.Client.Core;

/// <summary>Autoload (project.godot): loads settings, initializes Steam once at startup (non-fatal), pumps Steam
/// callbacks every frame and shuts everything down on exit. Lives across scene changes.</summary>
public sealed partial class AppServices : Node
{
    public AudioManager Audio { get; private set; } = null!;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        ProcessPriority = -1000;
        AppSettings.Load();
        AppSettings.Apply(GetTree());
        Audio = new AudioManager { Name = "Audio" };
        AddChild(Audio);
        AppSettings.Changed += () =>
        {
            AppSettings.Apply(GetTree());
            Audio.ApplyVolumes(AppSettings.Audio);
        };
        AddChild(new FramePacer { Name = "FramePacer" });
        SteamManager.Initialize();
    }

    public override void _Process(double delta) => SteamManager.RunCallbacks();

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest || what == NotificationPredelete)
        {
            MatchLauncher.Current?.Dispose();
            SteamManager.Shutdown();
        }
    }
}
