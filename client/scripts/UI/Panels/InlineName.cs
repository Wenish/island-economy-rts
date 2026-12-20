using Godot;
using IslandEconomyRTS.Simulation.Commands;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-064: a name label with an optional "Rename" button that swaps the label for a line edit. Enter
/// submits (the callback sends the rename command), Esc or leaving the field cancels.</summary>
public sealed partial class InlineName : HBoxContainer
{
    private Label _label = null!;
    private LineEdit _edit = null!;
    private Button _rename = null!;
    private Func<string, bool>? _submit;
    private string _current = "";

    public static InlineName Create(Label label)
    {
        var name = new InlineName();
        name.Setup(label);
        return name;
    }

    private void Setup(Label label)
    {
        _label = label;
        _label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _label.ClipText = true;
        _label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        AddThemeConstantOverride("separation", 4);
        MouseFilter = MouseFilterEnum.Pass;
        AddChild(_label);
        _edit = new LineEdit { MaxLength = NameRules.MaxLength, Visible = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(140, 0) };
        _edit.AddThemeFontSizeOverride("font_size", 14);
        _edit.TextSubmitted += Submit;
        _edit.FocusExited += Cancel;
        _edit.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Keycode: Key.Escape }) return;
            Cancel();
            _edit.AcceptEvent();
        };
        AddChild(_edit);
        _rename = new Button { Text = "Rename", FocusMode = FocusModeEnum.None, Visible = false, TooltipText = $"Rename (1-{NameRules.MaxLength} characters)" };
        _rename.AddThemeFontSizeOverride("font_size", 11);
        _rename.Pressed += Begin;
        AddChild(_rename);
    }

    public string Text
    {
        get => _label.Text;
        set { if (_label.Text != value) _label.Text = value; }
    }

    public bool Editing => _edit.Visible;

    /// <summary>Enables renaming (<paramref name="submit"/> returns true when the command was accepted) with
    /// <paramref name="current"/> as the start text; null disables it.</summary>
    public void SetRename(string? current, Func<string, bool>? submit)
    {
        _submit = current is null ? null : submit;
        _current = current ?? "";
        var allowed = _submit is not null;
        if (!allowed && Editing) Cancel();
        _rename.Visible = allowed && !Editing;
    }

    private void Begin()
    {
        if (_submit is null) return;
        _edit.Text = _current;
        _label.Visible = _rename.Visible = false;
        _edit.Visible = true;
        _edit.GrabFocus();
        _edit.SelectAll();
    }

    private void Submit(string text)
    {
        var submit = _submit;
        if (submit is not null && text.Trim() != _current && !submit(text)) return; // keep editing after a rejection
        if (text.Trim().Length > 0 && submit is not null) _label.Text = text.Trim();
        End();
    }

    private void Cancel()
    {
        if (Editing) End();
    }

    private void End()
    {
        _edit.Visible = false;
        _label.Visible = true;
        _rename.Visible = _submit is not null;
    }
}
