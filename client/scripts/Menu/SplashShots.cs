using Godot;
using IslandEconomyRTS.Client.UI;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Dev option <c>-- --splash-shots=&lt;dir&gt;</c> (windowed run): renders the <see cref="SeaChart"/> as
/// <c>boot_splash.png</c> (copy it to <c>client/assets/splash</c> after a change) and the loading screen at several
/// steps and screen shapes, then quits.</summary>
public static class SplashShots
{
    public static async Task Run(Node node, string dir)
    {
        var tree = node.GetTree();
        if (DisplayServer.GetName() == "headless")
        {
            GD.PrintErr("SPLASH SHOTS: needs a window, run without --headless.");
            tree.Quit(1);
            return;
        }
        System.IO.Directory.CreateDirectory(dir);
        foreach (var (name, w, h, progress, status) in new (string, int, int, float, string?)[]
        {
            ("boot_splash", 1920, 1080, 0, null),
            ("loading_1920x1080", 1920, 1080, 0.45f, "Planting the forests"),
            ("loading_2560x1080", 2560, 1080, 0.65f, "Raising the towns"),
            ("loading_1920x1200", 1920, 1200, 0.2f, "Shaping the coast"),
            ("loading_1280x720", 1280, 720, 1, "Land ahoy"),
        })
        {
            var view = new SubViewport
            {
                Size = new Vector2I(w, h), Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            };
            tree.Root.AddChild(view);
            view.AddChild(new SeaChart { Progress = progress, Status = status });
            for (var i = 0; i < 5; i++) await node.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            var image = view.GetTexture().GetImage();
            image.Convert(Image.Format.Rgb8);
            var path = System.IO.Path.Combine(dir, name + ".png");
            GD.Print($"SPLASH SHOTS: {path} {image.GetWidth()}x{image.GetHeight()} ({image.SavePng(path)})");
            view.QueueFree();
        }
        tree.Quit();
    }
}
