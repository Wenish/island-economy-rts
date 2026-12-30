using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.Audio;

/// <summary>Gives every button and slider that enters the scene tree its click. A <see cref="KitButton"/> can choose
/// another sound or none with <see cref="KitButton.ClickSound"/>.</summary>
internal sealed partial class ControlSounds : Node
{
    private static readonly StringName Hooked = "control_sound";
    private static readonly StringName Silent = "control_silent";

    /// <summary>No generic click for <paramref name="control"/>, e.g. because it plays its own sound.</summary>
    public static void Silence(Control control) => control.SetMeta(Silent, true);

    public override void _Ready()
    {
        var tree = GetTree();
        tree.NodeAdded += OnNodeAdded;
        HookTree(tree.Root);
    }

    public override void _ExitTree() => GetTree().NodeAdded -= OnNodeAdded;

    private static void HookTree(Node node)
    {
        OnNodeAdded(node);
        foreach (var child in node.GetChildren(true)) HookTree(child);
    }

    private static void OnNodeAdded(Node node)
    {
        if (node is not (BaseButton or Slider) || node.HasMeta(Hooked)) return;
        node.SetMeta(Hooked, true);
        switch (node)
        {
            case Slider slider:
                slider.DragEnded += changed => { if (changed && !slider.HasMeta(Silent)) SoundFx.ControlClick(); };
                break;
            case BaseButton button:
                button.Pressed += () => OnPressed(button);
                if (button is OptionButton options) options.ItemSelected += _ => SoundFx.ControlClick();
                break;
        }
    }

    private static void OnPressed(BaseButton button)
    {
        if (!button.IsNodeReady() || button.HasMeta(Silent)) return;
        if (button is KitButton kit)
        {
            if (kit.ClickSound is { } id) SoundFx.ControlClick(id);
            return;
        }
        SoundFx.ControlClick();
    }
}
