using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Floating window: title bar (drag to move) with a close button and a content column. Subclasses build
/// their controls in <see cref="Build"/> and update them in <see cref="Refresh"/> (called a few times per second
/// while visible). Windows only read sim state and submit commands through <see cref="UiActions"/>.</summary>
public abstract partial class UiWindow : PanelContainer
{
    protected SimDriver Driver = null!;
    protected UiActions Actions = null!;
    protected Selection Selection = null!;
    protected VBoxContainer Body = null!;
    private InlineName _title = null!;
    private bool _dragging;
    private double _refresh;

    protected GameSimulation Sim => Driver.Sim;
    protected int Player => Driver.LocalPlayerId;

    public string Title
    {
        get => _title.Text;
        set => _title.Text = value;
    }

    /// <summary>DD-064: shows a Rename button in the title bar (<paramref name="current"/> = start text, null hides it).</summary>
    protected void SetRename(string? current, Func<string, bool>? submit) => _title.SetRename(current, submit);

    public event Action? Closed;

    /// <summary>Asks the HUD to move the camera to a world position (lists, event log).</summary>
    public event Action<Vector3>? JumpRequested;

    protected void JumpTo(Vector3 world) => JumpRequested?.Invoke(world);

    public void Setup(SimDriver driver, UiActions actions, Selection selection, string title, Vector2 minSize)
    {
        Driver = driver;
        Actions = actions;
        Selection = selection;
        CustomMinimumSize = minSize;
        MouseFilter = MouseFilterEnum.Stop;
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 6);
        AddChild(col);

        var bar = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.Move };
        bar.GuiInput += OnBarInput;
        var titleLabel = UiTheme.Label(title, 17, new Color(1f, 0.9f, 0.65f));
        titleLabel.MouseFilter = MouseFilterEnum.Pass;
        _title = InlineName.Create(titleLabel);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bar.AddChild(_title);
        var close = new Button { Text = "x", FocusMode = FocusModeEnum.None, TooltipText = "Close", CustomMinimumSize = new Vector2(26, 0) };
        close.Pressed += Close;
        bar.AddChild(close);
        col.AddChild(bar);
        col.AddChild(new HSeparator());

        Body = new VBoxContainer();
        Body.AddThemeConstantOverride("separation", 5);
        col.AddChild(Body);
        Build();
    }

    protected abstract void Build();

    /// <summary>Updates the displayed values from sim state.</summary>
    public abstract void Refresh();

    /// <summary>Where a floating window first appears: (0,0) = top left, (1,0) = top right of the screen,
    /// below the top bar. Ignored for windows inside a container (selection panels).</summary>
    public Vector2 DefaultAnchor { get; set; } = new(0.5f, 0);

    private bool _placed;

    public void Open()
    {
        if (!Visible)
        {
            Visible = true;
            SoundFx.Play(Sfx.Click);
        }
        Refresh();
        MoveToFront();
        if (!_placed && GetParent() is not Container)
        {
            _placed = true;
            ResetSize();
            var area = GetParentAreaSize();
            const float margin = 14f, top = 64f;
            var x = margin + (area.X - Size.X - 2 * margin) * DefaultAnchor.X;
            Position = new Vector2(Mathf.Max(margin, x), top + DefaultAnchor.Y * (area.Y - Size.Y - top));
        }
    }

    public void Close()
    {
        if (!Visible) return;
        Visible = false;
        Closed?.Invoke();
    }

    public void Toggle()
    {
        if (Visible) Close();
        else Open();
    }

    public override void _Process(double delta)
    {
        if (!Visible || Driver?.Sim is null) return;
        _refresh -= delta;
        if (_refresh > 0) return;
        _refresh = 0.25;
        Refresh();
    }

    private void OnBarInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mb:
                _dragging = mb.Pressed;
                if (mb.Pressed) MoveToFront();
                AcceptEvent();
                break;
            case InputEventMouseMotion mm when _dragging && GetParent() is not Container:
                var parentSize = GetParentAreaSize();
                Position = (Position + mm.Relative).Clamp(Vector2.Zero, parentSize - new Vector2(80, 40));
                AcceptEvent();
                break;
        }
    }

    // ---------------------------------------------------------------- small builders

    protected static Button SmallButton(string text, Action onPressed, string tooltip = "", int minWidth = 0)
    {
        var b = new Button { Text = text, FocusMode = FocusModeEnum.None, TooltipText = tooltip };
        if (minWidth > 0) b.CustomMinimumSize = new Vector2(minWidth, 0);
        b.AddThemeFontSizeOverride("font_size", 13);
        b.Pressed += onPressed;
        return b;
    }

    protected static Label Small(string text = "", Color? color = null) => UiTheme.Label(text, 13, color);

    protected static Label Heading(string text) => UiTheme.Label(text, 15, new Color(1f, 0.86f, 0.55f));

    protected static void ClearChildren(Node node)
    {
        foreach (var c in node.GetChildren())
        {
            node.RemoveChild(c);
            c.QueueFree();
        }
    }

    protected static string Fmt(double v) => v.ToString(Math.Abs(v) >= 100 ? "0" : "0.#");
}
