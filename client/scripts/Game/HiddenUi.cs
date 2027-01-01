using Godot;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.UI.Panels;
using IslandEconomyRTS.Client.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>DD-131: F10 hides the UI and every marking in the world, F10 or Esc brings them back. Meanwhile only camera and
/// speed work, so nobody builds or orders blindly, and moving the mouse shows which key helps. Everything stays as it was:
/// selection, open windows and the active tool are only invisible. Added after the HUD and the tools, so it sees input first.</summary>
public sealed partial class HiddenUi : Node
{
    public const string ToggleAction = "toggle_ui";
    private const double HintSeconds = 2, HintFadeSeconds = 0.4;
    private const int Edge = 16;

    private readonly GameRoot _game;
    private readonly MatchControls _controls;
    private readonly CanvasLayer[] _layers;
    private readonly Node3D[] _markings;
    private readonly TerrainRenderer _terrain;
    private readonly StringName[] _allowed;
    private PanelContainer _hint = null!;
    private double _still;

    /// <summary>True while the UI is hidden.</summary>
    public bool Active { get; private set; }

    /// <summary>The photo mode hides the UI through this node and handles all input itself (DD-170).</summary>
    public bool Photo { get; private set; }

    /// <summary>True while the hint with the key is on screen.</summary>
    public bool HintVisible => _hint.Visible;

    public HiddenUi(GameRoot game, MatchControls controls, TerrainRenderer terrain, CanvasLayer[] layers, Node3D[] markings)
    {
        (_game, _controls, _terrain, _layers, _markings) = (game, controls, terrain, layers, markings);
        _allowed = InputMap.GetActions().Where(a => a.ToString() is var n && (n.StartsWith("cam_", StringComparison.Ordinal)
            || n.StartsWith("speed_", StringComparison.Ordinal))).ToArray();
    }

    public override void _Ready()
    {
        var layer = new CanvasLayer { Name = "Hint", Layer = 2 };
        AddChild(layer);
        // The hint ignores the mouse: the wheel does not zoom over a control.
        _hint = new PanelContainer { Theme = UiTheme.Get(), ThemeTypeVariation = UiTheme.PopupPanelKind, Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        var text = Ui.Text("Show UI", TextStyle.Body, UiTokens.Text2);
        text.MouseFilter = Control.MouseFilterEnum.Ignore;
        var key = Ui.Key(Sel.KeyOf(ToggleAction, "F10"));
        key.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        var row = Ui.HBox(UiTokens.S8, key, text);
        row.MouseFilter = Control.MouseFilterEnum.Ignore;
        _hint.AddThemeStyleboxOverride("panel", UiStyles.Popup(10, 6));
        _hint.AddChild(row);
        layer.AddChild(_hint);
        _hint.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        _hint.GrowHorizontal = Control.GrowDirection.Begin;
        _hint.GrowVertical = Control.GrowDirection.Begin;
        _hint.OffsetLeft = _hint.OffsetRight = _hint.OffsetTop = _hint.OffsetBottom = -Edge;
    }

    /// <summary>The player has to see or decide something: the UI cannot be hidden and comes back by itself.</summary>
    public bool NeedsPlayer => _controls.NeedsPlayer || PopupLayer.Modals.GetChildCount() > 0;

    /// <summary>Hides or shows the UI. Hiding does nothing while the player has to answer something.</summary>
    public void Set(bool hidden)
    {
        if (hidden == Active || (hidden && NeedsPlayer)) return;
        Active = hidden;
        foreach (var layer in _layers) layer.Visible = !hidden;
        foreach (var node in _markings) node.Visible = !hidden;
        _terrain.HideGrid = hidden;
        _game.CameraRig.Camera.SetCullMaskValue(BuildingRenderer.HealthBarLayer, !hidden);
        _game.SelectTool.Suspended = hidden;
        if (!hidden) Photo = false;
        if (hidden) ShowHint();
        else _hint.Visible = false;
    }

    /// <summary>Hides the UI for the photo mode; false if the player has to answer something first.</summary>
    public bool EnterPhoto()
    {
        Set(true);
        Photo = Active;
        _hint.Visible = false;
        return Active;
    }

    private void ShowHint()
    {
        _still = 0;
        _hint.Modulate = Colors.White;
        _hint.Visible = true;
    }

    public override void _Process(double delta)
    {
        if (!Active || Photo) return;
        if (NeedsPlayer)
        {
            Set(false);
            return;
        }
        if (!_hint.Visible) return;
        _still += delta;
        _hint.Modulate = new Color(1, 1, 1, (float)Math.Clamp((HintSeconds + HintFadeSeconds - _still) / HintFadeSeconds, 0, 1));
        _hint.Visible = _still < HintSeconds + HintFadeSeconds;
    }

    public override void _Input(InputEvent e)
    {
        if (Photo) return;
        if (e.IsActionPressed(ToggleAction))
        {
            // A drag with the mouse (selection, road, formation) ends first.
            if (Active || !(Godot.Input.IsMouseButtonPressed(MouseButton.Left) || Godot.Input.IsMouseButtonPressed(MouseButton.Right))) Set(!Active);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (!Active) return;
        switch (e)
        {
            case InputEventMouseMotion motion:
                if (motion.Relative != Vector2.Zero) ShowHint();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle or MouseButton.WheelUp or MouseButton.WheelDown }:
                break;
            case InputEventMouseButton:
                Block();
                break;
            case InputEventKey { Pressed: true } when e.IsActionPressed("cancel"):
                Set(false);
                GetViewport().SetInputAsHandled();
                break;
            case InputEventKey { Pressed: true } when !_allowed.Any(a => e.IsAction(a)):
                Block();
                break;
        }
    }

    private void Block()
    {
        ShowHint();
        GetViewport().SetInputAsHandled();
    }
}
