using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Base for menu pages shown inside <see cref="MainMenu"/> (and reused in game for settings/load):
/// title, scrollable body, footer with a Back button. Built in code.</summary>
public abstract partial class MenuScreen : VBoxContainer
{
    protected VBoxContainer Body = null!;
    protected HBoxContainer Footer = null!;
    protected Label Status = null!;

    /// <summary>Navigation callbacks set by the host (main menu or in-game menu).</summary>
    public Action? Back { get; set; }
    public Action<MenuScreen>? Push { get; set; }

    public abstract string Title { get; }

    /// <summary>Preferred width of the panel showing this screen.</summary>
    public virtual float PreferredWidth => 560;

    /// <summary>Preferred height of the panel; the menu clamps it to the viewport.</summary>
    public virtual float PreferredHeight => 640;

    /// <summary>DD-084: on 21:9 the content column stays at most this wide and centred; the backdrop keeps the full width.</summary>
    public const float MaxContentWidth = 1600;

    protected float ContentWidth => Math.Min(PreferredWidth, MaxContentWidth);

    /// <summary>False: <see cref="Body"/> fills the screen without a scroll container (the screen scrolls its own parts).</summary>
    protected virtual bool ScrollBody => true;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 8);
        var title = UiTheme.Label(Title, 24, new Color(1f, 0.88f, 0.6f));
        title.HorizontalAlignment = HorizontalAlignment.Center;
        AddChild(title);
        AddChild(new HSeparator());
        Body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        Body.AddThemeConstantOverride("separation", 6);
        if (ScrollBody)
        {
            var scroll = new ScrollContainer
            {
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(ContentWidth, 0),
            };
            AddChild(scroll);
            scroll.AddChild(Body);
        }
        else
        {
            Body.SizeFlagsVertical = SizeFlags.ExpandFill;
            Body.CustomMinimumSize = new Vector2(ContentWidth, 0);
            AddChild(Body);
        }
        Status = UiTheme.Label("", 14, new Color(1f, 0.78f, 0.6f));
        Status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Status.CustomMinimumSize = new Vector2(ContentWidth, 0);
        Status.Visible = false;
        AddChild(Status);
        AddChild(new HSeparator());
        Footer = new HBoxContainer();
        Footer.AddThemeConstantOverride("separation", 8);
        AddChild(Footer);
        if (Back is not null) Footer.AddChild(MenuButton("Back", () => Back?.Invoke(), "Return to the previous screen"));
        Footer.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        Build();
    }

    protected abstract void Build();

    /// <summary>Called by the menu every frame while visible (status polling).</summary>
    public virtual void Tick(double delta) { }

    /// <summary>Called when the screen is popped (leave lobbies, stop connecting, ...).</summary>
    public virtual void OnClosed() { }

    protected void ShowStatus(string text, bool error = true)
    {
        Status.Text = text;
        Status.AddThemeColorOverride("font_color", error ? new Color(1f, 0.6f, 0.5f) : new Color(0.75f, 0.95f, 0.7f));
        Status.Visible = !string.IsNullOrEmpty(text);
    }

    public static Button MenuButton(string text, Action? onPressed, string tooltip = "", int minHeight = 34)
    {
        var b = new Button { Text = text, TooltipText = tooltip, CustomMinimumSize = new Vector2(0, minHeight), Disabled = onPressed is null };
        if (onPressed is not null) b.Pressed += onPressed;
        return b;
    }

    protected static HBoxContainer Row(string label, Control control, float labelWidth = 190)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        var l = UiTheme.Label(label, 14);
        l.CustomMinimumSize = new Vector2(labelWidth, 0);
        row.AddChild(l);
        control.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(control);
        return row;
    }

    protected static SpinBox Spin(double min, double max, double value, double step = 1)
    {
        var s = new SpinBox { MinValue = min, MaxValue = max, Step = step, Value = value, Rounded = step >= 1, UpdateOnTextChanged = true };
        return s;
    }

    protected static OptionButton Options(IEnumerable<string> items, int selected = 0)
    {
        var o = new OptionButton();
        foreach (var i in items) o.AddItem(i);
        if (o.ItemCount > 0) o.Selected = Math.Clamp(selected, 0, o.ItemCount - 1);
        return o;
    }

    protected static Label Note(string text, Color? color = null)
    {
        var l = UiTheme.Label(text, 13, color ?? Palette.UiTextDim);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return l;
    }

    protected static Label Section(string text) => UiTheme.Label(text, 17, new Color(1f, 0.86f, 0.55f));

    /// <summary>Framed group with an optional section header; add the group's controls to <paramref name="content"/>.</summary>
    protected static PanelContainer Card(string? title, out VBoxContainer content)
    {
        var style = new StyleBoxFlat
        {
            BgColor = Palette.UiPanel.Darkened(0.18f),
            BorderColor = Palette.UiBorder.Darkened(0.4f),
            CornerDetail = 4,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 6,
            ContentMarginBottom = 8,
        };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(5);
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", style);
        content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 6);
        card.AddChild(content);
        if (title is not null) content.AddChild(Section(title));
        return card;
    }
}
