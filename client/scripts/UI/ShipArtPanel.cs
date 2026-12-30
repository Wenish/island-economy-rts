using Godot;
using IslandEconomyRTS.Client.Game;
using IslandEconomyRTS.Client.World;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Part of the F8 panel (DD-126): puts ship models on show with any load, colour and heading. Display only
/// (<see cref="ShipPreview"/>), so it also works for guests and while the game is paused.</summary>
public sealed partial class ShipArtPanel : VBoxContainer
{
    private static readonly (string Name, string Hex)[] Colours = [("Blue", "#3a6fd0"), ("Red", "#c23b2e"), ("Green", "#3f8f4f"), ("Yellow", "#e6c36a"), ("Violet", "#7a4fa0")];

    private GameRoot _game = null!;
    private readonly OptionButton _type = new() { FocusMode = FocusModeEnum.None };

    public ShipPreview Preview { get; private set; } = null!;

    public void Initialize(GameRoot game)
    {
        _game = game;
        Preview = new ShipPreview { Name = "ShipPreview", Air = game.Atmosphere, Impacts = game.Impacts };
        game.AddChild(Preview);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(UiTheme.Label("Ships on show (this screen only)", 15));
        _type.AddItem("All types in formation");
        foreach (var ship in game.Driver.Content.Ships) _type.AddItem(ship.Name);
        _type.ItemSelected += i => { Preview.Type = i == 0 ? null : game.Driver.Content.Ships[(int)i - 1].VisualId; Preview.Refresh(); };
        AddChild(_type);
        Row("", ("Show at view centre", () => Preview.Display(game.CameraRig.Focus)), ("Remove", Preview.Clear), ("Hit", Preview.Hit), ("Sink", Preview.Sink));
        Row("Turn", ("-45", () => Preview.Heading -= Mathf.Pi / 4f), ("+45", () => Preview.Heading += Mathf.Pi / 4f), ("Side", () => Preview.Heading = Mathf.Pi * 0.75f), ("Bow", () => Preview.Heading = Mathf.Pi * 1.25f), ("Stern", () => Preview.Heading = Mathf.Pi * 0.25f));
        Row("Owner", [.. Colours.Select(c => (c.Name, (Action)(() => Preview.Colour = c.Hex)))]);
        Row("Goods", Shares(s => Preview.Cargo = s));
        Row("Guns", Shares(s => Preview.Guns = s));
        Row("Soldiers", Shares(s => Preview.Troops = s));
        Row("Damage", ("None", () => Preview.Damage = 0f), ("Light", () => Preview.Damage = 0.3f), ("Heavy", () => Preview.Damage = 0.6f), ("Burning", () => Preview.Damage = 0.9f));
        Row("Zoom", [.. new[] { 7f, 26f, 85f }.Select(z => ($"{z:0}", (Action)(() => game.CameraRig.JumpTo(game.CameraRig.Focus, z))))]);
        Toggle("Motion", true, on => Preview.Moves = on);
        Toggle("Masts, sails and ropes", true, on => { Preview.Rigged = on; Preview.Refresh(); });
        Toggle("Outline only", false, on => { Preview.Silhouette = on; Preview.Refresh(); });
    }

    private static (string, Action)[] Shares(Action<float> set) => [("None", () => set(0f)), ("Half", () => set(0.5f)), ("All", () => set(1f))];

    private void Toggle(string text, bool on, Action<bool> set)
    {
        var box = new CheckBox { Text = text, ButtonPressed = on, FocusMode = FocusModeEnum.None };
        box.Toggled += v => set(v);
        AddChild(box);
    }

    private void Row(string title, params (string Text, Action Run)[] buttons)
    {
        var row = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        AddChild(row);
        if (title.Length > 0) row.AddChild(UiTheme.Label(title, 13));
        foreach (var (text, run) in buttons)
        {
            // No focus: the arrow keys and Space belong to the camera and the game.
            var b = new Button { Text = text, FocusMode = FocusModeEnum.None };
            b.Pressed += run;
            row.AddChild(b);
        }
    }
}
