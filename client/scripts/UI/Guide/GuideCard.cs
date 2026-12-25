using Godot;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.UI.Guide;

/// <summary>DD-118: the step log of the beginner guide, top right below the top bar. "Part 1, step 3 of 9" with a bar, the
/// finished steps as ticked lines (folded to one line), then the current step with its reason, a checklist with live
/// counters and a hint. <see cref="Wide"/> px, <see cref="Narrow"/> next to an open window. Shows what the
/// <see cref="GuideController"/> gives it.</summary>
public sealed partial class GuideCard : PanelContainer
{
    public const int Wide = 300;
    /// <summary>Fits into the space every window leaves free at the right edge (<see cref="Panels.UiWindow.RightReserve"/>).</summary>
    public const int Narrow = 216;

    private readonly KitLabel _step, _title, _body, _hint;
    private readonly ThinBar _bar;
    private readonly KitButton _collapse, _earlier, _next;
    private readonly VBoxContainer _done, _tasks, _content;
    private readonly PanelContainer _hintBox;
    private readonly List<TaskRow> _rows = new();
    private string _doneKey = "";
    private bool _collapsed, _tight;
    private float _fullHeight;

    /// <summary>Skip step, Continue at the end of part 1, or Finish on the last step.</summary>
    public event Action? NextRequested;
    /// <summary>The X.</summary>
    public event Action? StopRequested;

    public GuideCard()
    {
        Name = "GuideCard";
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", UiStyles.Box(new Color(UiTokens.Surface, 0.98f), UiTokens.Line, 1, UiTokens.RadiusPanel, 14, 12).WithShadow(10, 6));
        SetAnchorsPreset(LayoutPreset.TopRight);
        GrowHorizontal = GrowDirection.Begin;
        OffsetTop = UiTokens.TopBarHeight + 16;
        OffsetRight = -16;
        CustomMinimumSize = new Vector2(Wide, 0);

        var col = Ui.VBox(0);
        AddChild(col);
        var head = Ui.HBox(2);
        _step = Ui.Text("", TextStyle.SmallStrong, UiTokens.Brass, ellipsis: true);
        _step.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _step.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(_step);
        _collapse = Quiet(Ui.IconBtn("chevronUp", "", () => Collapsed = !Collapsed, bare: true, iconSize: 16));
        head.AddChild(_collapse);
        head.AddChild(Quiet(Ui.IconBtn("close", "Stop the guide", () => StopRequested?.Invoke(), bare: true, iconSize: 14)));
        col.AddChild(head);
        col.AddChild(Ui.Gap(0, 6));
        _bar = new ThinBar(0, UiTokens.Brass, 4) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddChild(_bar);
        col.AddChild(Ui.Gap(0, 8));

        _content = Ui.VBox(8);
        col.AddChild(_content);
        _earlier = Quiet(Ui.Btn("", ButtonKind.Ghost, ToggleEarlier, size: ButtonSize.Compact));
        _earlier.CustomMinimumSize = new Vector2(0, 24);
        _earlier.Alignment = HorizontalAlignment.Left;
        _earlier.AddThemeFontSizeOverride("font_size", 13);
        foreach (var s in new[] { "normal", "hover", "pressed", "hover_pressed" }) _earlier.AddThemeStyleboxOverride(s, UiStyles.Empty(0, 0));
        _content.AddChild(_earlier);
        _done = Ui.VBox(2);
        _done.Visible = false;
        _content.AddChild(_done);

        _title = Ui.Paragraph("", TextStyle.BannerTitle, UiTokens.Text);
        col.AddChild(_title);
        var rest = Ui.VBox(8);
        col.AddChild(rest);
        _body = Ui.Paragraph("", TextStyle.Small, UiTokens.Text2);
        rest.AddChild(_body);
        _tasks = Ui.VBox(4);
        rest.AddChild(_tasks);
        _hintBox = new PanelContainer();
        _hintBox.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusInput, 10, 7));
        _hint = Ui.Paragraph("", TextStyle.Small, UiTokens.Text);
        _hintBox.AddChild(_hint);
        rest.AddChild(_hintBox);
        var foot = Ui.HBox(0);
        foot.AddChild(Ui.Spacer());
        _next = Quiet(Ui.Btn("Skip step", ButtonKind.Ghost, () => NextRequested?.Invoke(), size: ButtonSize.Compact));
        foot.AddChild(_next);
        rest.AddChild(foot);
        _rest = rest;
        Collapsed = false;
    }

    private readonly VBoxContainer _rest;

    /// <summary>Only the step and its title stay visible. The pointers rest as well.</summary>
    public bool Collapsed
    {
        get => _collapsed;
        set
        {
            _collapsed = value;
            _content.Visible = _rest.Visible = !value;
            _collapse.SetUiIcon(value ? "chevronDown" : "chevronUp", 16);
            _collapse.Tip = TooltipSpec.Label(value ? "Show the step and the pointers" : "Fold up and hide the pointers");
        }
    }

    private static KitButton Quiet(KitButton b)
    {
        b.FocusMode = FocusModeEnum.None; // Space keeps pausing the game
        return b;
    }

    private void ToggleEarlier()
    {
        _done.Visible = !_done.Visible;
        _fullHeight = 0;
        EarlierText();
    }

    private void EarlierText()
    {
        var n = _done.GetChildCount();
        _earlier.Visible = n > 0;
        _earlier.Text = n == 1 ? "1 step behind you" : $"{n} steps behind you";
        _earlier.SetUiIcon(_done.Visible ? "chevronDown" : "chevronRight", 14);
    }

    /// <summary>Shows step <paramref name="index"/> (from 0) of <paramref name="count"/> and the finished ones before it. Part 2 (DD-130)
    /// starts at step <paramref name="partTwo"/>, both parts count on their own.</summary>
    public void Show(int index, int count, int partTwo, IReadOnlyList<string> done, GuideView view)
    {
        var second = index >= partTwo;
        var (at, of) = second ? (index - partTwo + 1, count - partTwo) : (index + 1, partTwo);
        _step.Text = $"Guide part {(second ? 2 : 1)}, step {at} of {of}";
        _bar.Value = (float)at / of;
        var key = string.Join("|", done);
        if (key != _doneKey)
        {
            _doneKey = key;
            foreach (var c in _done.GetChildren())
            {
                _done.RemoveChild(c);
                c.QueueFree();
            }
            foreach (var title in done)
            {
                var row = new TaskRow();
                row.Set(new GuideTask(title, "", true));
                _done.AddChild(row);
            }
            EarlierText();
        }
        var changed = _title.Text != view.Title;
        _title.Text = view.Title;
        if (_body.Text != view.Body) _body.Text = view.Body;
        while (_rows.Count < view.Tasks.Count)
        {
            var row = new TaskRow();
            _rows.Add(row);
            _tasks.AddChild(row);
        }
        for (var i = 0; i < _rows.Count; i++)
        {
            _rows[i].Visible = i < view.Tasks.Count;
            if (i < view.Tasks.Count) _rows[i].Set(view.Tasks[i]);
        }
        _tasks.Visible = view.Tasks.Count > 0;
        changed |= _hint.Text != view.Hint;
        if (_hint.Text != view.Hint) _hint.Text = view.Hint;
        _hintBox.Visible = view.Hint.Length > 0;
        var last = index == count - 1;
        var half = index == partTwo - 1;
        _next.Text = last ? "Finish" : half ? "Continue" : "Skip step";
        _next.Kind = last || half ? ButtonKind.Primary : ButtonKind.Ghost;
        if (changed) _fullHeight = 0;
    }

    /// <summary>Fits the card to its place: <paramref name="width"/> px and at most <paramref name="maxHeight"/>. When the
    /// list of players leaves too little room the explanation gives way, the tasks and the hint stay.</summary>
    public void Arrange(int width, float maxHeight)
    {
        if ((int)CustomMinimumSize.X != width)
        {
            CustomMinimumSize = new Vector2(width, 0);
            _fullHeight = 0;
        }
        var need = GetCombinedMinimumSize().Y;
        if (!_tight) _fullHeight = need;
        _tight = _fullHeight > maxHeight;
        _body.Visible = !_tight;
        // Not in a container, so the card shrinks back only when told.
        if (Size.X != width || Size.Y != need)
        {
            Size = new Vector2(width, need);
            Position = new Vector2(GetParentAreaSize().X - 16 - width, UiTokens.TopBarHeight + 16);
        }
    }

    /// <summary>Tick or empty box, text, counter.</summary>
    private sealed partial class TaskRow : HBoxContainer
    {
        private readonly TextureRect _check = Ui.Icon("check", 16);
        private readonly KitLabel _text = Ui.Paragraph("", TextStyle.Small), _value = Ui.Text("", TextStyle.SmallStrong, UiTokens.Text2);
        private bool _done;

        public TaskRow()
        {
            AddThemeConstantOverride("separation", 8);
            var box = new Control { CustomMinimumSize = new Vector2(16, 18), MouseFilter = MouseFilterEnum.Ignore };
            _check.Position = new Vector2(0, 1);
            box.AddChild(_check);
            box.Draw += () =>
            {
                if (!_done) box.DrawArc(new Vector2(8, 9), 5.5f, 0, Mathf.Tau, 24, UiTokens.Text3, 1.5f, true);
            };
            AddChild(box);
            AddChild(_text);
            _value.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
            _value.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            AddChild(_value);
        }

        public void Set(GuideTask task)
        {
            _done = task.Done;
            _check.Visible = task.Done;
            _check.SelfModulate = UiTokens.Success;
            if (_text.Text != task.Text) _text.Text = task.Text;
            _value.Text = task.Value;
            _value.Visible = task.Value.Length > 0;
            Ui.Tint(_text, task.Done ? UiTokens.Text3 : UiTokens.Text);
            GetChild<Control>(0).QueueRedraw();
        }
    }
}
