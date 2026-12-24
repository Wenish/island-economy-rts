using Godot;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Smoke check of the number fields (DD-113): real mouse and key events through the viewport against a
/// stepper and a <see cref="NumberEdit"/> in a scrolling list. Add it, wait a few frames for the layout, then
/// <see cref="Run"/>.</summary>
public sealed partial class NumberInputCheck : CanvasLayer
{
    private readonly ScrollRegion _list = new();
    private readonly Stepper _stepper = new(2, 400, 20, 5) { Format = v => $"{v} coins" };
    private readonly NumberEdit _amount = new(0, 999, 0) { Format = v => v > 0 ? $"{v} t" : "", PlaceholderText = "Fill" };
    private readonly Button _button = new() { Text = "Set offer", FocusMode = Control.FocusModeEnum.None };
    private int _events, _sent;

    /// <inheritdoc/>
    public override void _Ready()
    {
        Layer = 120;
        var panel = new PanelContainer { Position = new Vector2(300, 200), Size = new Vector2(300, 260) };
        AddChild(panel);
        panel.AddChild(_list);
        _list.Content.AddChild(_stepper);
        _list.Content.AddChild(_amount);
        _list.Content.AddChild(_button);
        _list.Content.AddChild(new Control { CustomMinimumSize = new Vector2(0, 900) });
        _stepper.ValueChanged += _ => _events++;
        _button.Pressed += () => _sent = _stepper.Value;
    }

    /// <summary>Throws with the failed expectation.</summary>
    public void Run()
    {
        var field = _stepper.Field;

        // Without focus the wheel scrolls the list and changes nothing.
        Wheel(field, up: false);
        Expect(_stepper.Value == 20 && _events == 0 && _list.ScrollVertical > 0, "wheel without focus scrolls the list");
        _list.ScrollVertical = 0;

        // With focus it steps, up to the end of the range.
        Click(field);
        Wheel(field, up: true);
        Expect(_stepper.Value == 25 && field.Text == "25" && _events == 1, "wheel with focus");
        for (var i = 0; i < 6; i++) Wheel(field, up: false);
        Expect(_stepper.Value == 2 && _list.ScrollVertical == 0, "wheel at the minimum must not scroll the list");

        Press(Key.Enter);

        // Typing replaces the number. It counts on Enter and is clamped.
        Click(field);
        Expect(field.HasFocus() && field.Text == "2", "a click shows the plain number");
        field.SelectAll();
        Type("1x5");
        Expect(_stepper.Value == 2, "typing waits for Enter");
        Press(Key.Enter);
        Expect(_stepper.Value == 15 && !field.HasFocus() && field.Text == "15 coins", "Enter commits the digits only");
        Click(field);
        field.SelectAll();
        Type("99999");
        Press(Key.Enter);
        Expect(_stepper.Value == 400, "typed number is clamped");

        // Esc discards. Writing the same value back keeps the half typed text.
        Click(field);
        field.SelectAll();
        Type("7");
        _stepper.Value = _stepper.Value;
        Expect(field.Text == "7", "writing the same value keeps the typed text");
        Press(Key.Escape);
        Expect(_stepper.Value == 400 && !field.HasFocus() && field.Text == "400 coins", "Esc discards");

        // A button without focus sees the typed number.
        Click(field);
        field.SelectAll();
        Type("33");
        Click(_button);
        Expect(_sent == 33 && !field.HasFocus(), "click on a button commits first");

        // Focused field: the wheel works elsewhere, too, also over another number field. Arrow keys step.
        Click(field);
        Wheel(_button, up: true);
        Expect(_stepper.Value == 38 && _list.ScrollVertical == 0, "wheel with focus and the mouse elsewhere");
        Wheel(_amount, up: true);
        Expect(_stepper.Value == 43 && _amount.Value == 0, "a hovered field without focus stays unchanged");
        Press(Key.Down);
        Expect(_stepper.Value == 38, "arrow key steps");
        Press(Key.Enter);

        // Emptied field: 0 and the placeholder.
        Click(_amount);
        Wheel(_amount, up: true);
        Expect(_amount.Value == 1, "wheel on the amount");
        _amount.SelectAll();
        Press(Key.Backspace);
        Press(Key.Enter);
        Expect(_amount.Value == 0 && _amount.Text.Length == 0, "an empty field means 0");

        // Locked: no change, the list scrolls.
        _stepper.Editable = false;
        Click(field);
        Wheel(field, up: false);
        Expect(_stepper.Value == 38 && !field.HasFocus(), "a locked field ignores wheel and click");
        Expect(_list.ScrollVertical > 0, "the list scrolls over a locked field");
    }

    private static void Expect(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("number field: " + what);
    }

    private void Send(InputEvent e) => GetViewport().PushInput(e, true);

    private Vector2 Hover(Control target)
    {
        var at = target.GetGlobalRect().GetCenter();
        Send(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        return at;
    }

    private void MouseClick(Control target, MouseButton button)
    {
        var at = Hover(target);
        foreach (var pressed in new[] { true, false })
            Send(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = pressed, Factor = 1 });
    }

    private void Click(Control target) => MouseClick(target, MouseButton.Left);

    private void Wheel(Control target, bool up) => MouseClick(target, up ? MouseButton.WheelUp : MouseButton.WheelDown);

    private void Press(Key key, long unicode = 0)
    {
        foreach (var pressed in new[] { true, false })
            Send(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = unicode, Pressed = pressed });
    }

    private void Type(string text)
    {
        foreach (var c in text) Press((Key)char.ToUpperInvariant(c), c);
    }
}
