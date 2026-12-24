using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>Dev screen (<c>-- --ui-gallery</c>) that shows every kit component and state, laid out like the
/// Penpot frames design-system, ds-1-foundations, ds-2-components-and-states and dynamic-content-and-overflow.
/// With <c>--screenshot=&lt;png&gt;</c> it saves one PNG per page and quits. Esc quits, the switcher top right
/// changes pages.</summary>
public sealed partial class UiGallery : Control
{
    private static readonly string[] PageNames = { "Foundations", "Controls", "Components", "Window", "Dialog" };
    private readonly Control[] _pages = new Control[PageNames.Length];
    private SegmentedControl _switcher = null!;
    private Control _pageHost = null!;
    private ModalDialog? _dialog;
    private Dropdown? _edgeDropdown;

    /// <inheritdoc/>
    public override void _Ready()
    {
        Theme = UiTheme.Get();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(new ColorRect { Color = UiTokens.Bg, AnchorRight = 1, AnchorBottom = 1 });
        _pageHost = new Control { AnchorRight = 1, AnchorBottom = 1 };
        AddChild(_pageHost);
        _pages[0] = Foundations();
        _pages[1] = ControlsPage();
        _pages[2] = Components();
        _pages[3] = WindowPage();
        _pages[4] = WindowPage();
        foreach (var p in _pages) { p.Visible = false; _pageHost.AddChild(p); }

        _switcher = new SegmentedControl(PageNames, 0, 0, 36);
        _switcher.SetAnchorsPreset(LayoutPreset.TopRight);
        _switcher.GrowHorizontal = GrowDirection.Begin;
        _switcher.OffsetLeft = -24; _switcher.OffsetRight = -24; _switcher.OffsetTop = 24; _switcher.OffsetBottom = 60;
        _switcher.SelectionChanged += ShowPage;
        AddChild(_switcher);
        ShowPage(0);

        if (LaunchOptions.ScreenshotPath is { } path) _ = Capture(path);
    }

    private void ShowPage(int index)
    {
        _dialog?.Close();
        _dialog = null;
        for (var i = 0; i < _pages.Length; i++) _pages[i].Visible = i == index;
        _switcher.Selected = index;
        if (index == 4)
        {
            OpenDialog();
            if (_edgeDropdown is not null) Callable.From(() => _edgeDropdown.EmitSignal(BaseButton.SignalName.Pressed)).CallDeferred();
        }
    }

    private async System.Threading.Tasks.Task Capture(string path)
    {
        if (DisplayServer.GetName() == "headless")
        {
            GD.Print("ui-gallery: screenshots need a windowed run");
            GetTree().Quit(1);
            return;
        }
        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        DisplayServer.WindowSetSize(new Vector2I(1920, 1080));
        var stem = path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? path[..^4] : path;
        for (var i = 0; i < _pages.Length; i++)
        {
            ShowPage(i);
            for (var f = 0; f < 12; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var img = GetViewport().GetTexture().GetImage();
            var file = $"{stem}_{i + 1}.png";
            var err = img.SavePng(file);
            GD.Print($"ui-gallery: page {i + 1} {img.GetWidth()}x{img.GetHeight()} scale {AppSettings.EffectiveUiScale:0.00} -> {file} ({err})");
        }
        GetTree().Quit(0);
    }

    /// <inheritdoc/>
    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) GetTree().Quit(0);
    }

    // ---- Page 1: foundations ---------------------------------------------------------------------------

    private static Control Page(string title, string subtitle, out HBoxContainer columns)
    {
        var page = Ui.VBox(28);
        page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        page.OffsetLeft = 64; page.OffsetTop = 40; page.OffsetRight = -64; page.OffsetBottom = -32;
        var head = Ui.VBox(6);
        var t = Ui.Text(title);
        t.AddThemeFontOverride("font", UiFonts.SpectralSemiBold);
        t.AddThemeFontSizeOverride("font_size", 40);
        head.AddChild(t);
        head.AddChild(Ui.Text(subtitle, TextStyle.BodyMenu, UiTokens.Text2));
        page.AddChild(head);
        columns = Ui.HBox(64);
        columns.SizeFlagsVertical = SizeFlags.ExpandFill;
        page.AddChild(columns);
        return page;
    }

    private static VBoxContainer Column(HBoxContainer columns, float ratio = 1)
    {
        var c = Ui.VBox(24);
        c.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        c.SizeFlagsStretchRatio = ratio;
        columns.AddChild(c);
        return c;
    }

    private static VBoxContainer Section(VBoxContainer parent, string overline, int gap = 12)
    {
        var s = Ui.VBox(gap);
        s.AddChild(Ui.Overline(overline));
        parent.AddChild(s);
        return s;
    }

    private Control Foundations()
    {
        var page = Page("Island Economy RTS: UI kit", "Design system for menu and match. Target 1920 x 1080 at 100 %, scales to 1280 x 720 and 21:9.", out var cols);
        var left = Column(cols, 1.05f);
        var right = Column(cols, 1f);

        var type = Section(left, "Typography", 6);
        type.AddChild(Ui.Text("Display, Spectral SemiBold 56", TextStyle.Display));
        type.AddChild(Ui.Text("Screen title, Spectral SemiBold 32", TextStyle.ScreenTitle));
        type.AddChild(Ui.Text("Window title, Spectral SemiBold 26", TextStyle.WindowTitle));
        type.AddChild(Ui.Text("Section title, Spectral Medium 22", TextStyle.SectionTitle));
        type.AddChild(Ui.Text("Body, Source Sans 3 Regular 16. Readable at 1 m viewing distance", TextStyle.BodyMenu));
        type.AddChild(Ui.Text("UI control, Source Sans 3 SemiBold 15", TextStyle.Control));
        type.AddChild(Ui.Text("Secondary, Source Sans 3 Regular 14", TextStyle.Secondary));
        type.AddChild(Ui.Overline("Overline, Source Sans 3 SemiBold 12, tracking 1.2"));
        type.AddChild(Ui.Text("Numbers 1,280   3 / 8   00:14:32 (tabular figures)", TextStyle.Number));

        var buttons = Section(left, "Buttons: exactly one primary per view", 10);
        var grid = new GridContainer { Columns = 5 };
        grid.AddThemeConstantOverride("h_separation", 20);
        grid.AddThemeConstantOverride("v_separation", 14);
        grid.AddChild(Ui.Gap(70));
        foreach (var h in new[] { "default", "hover", "keyboard focus", "disabled" }) grid.AddChild(Ui.Text(h, TextStyle.Caption));
        foreach (var (kind, label) in new[] { (ButtonKind.Primary, "Start match"), (ButtonKind.Secondary, "Invite friends"), (ButtonKind.Ghost, "Back"), (ButtonKind.Danger, "Leave lobby") })
        {
            grid.AddChild(Ui.Text(kind.ToString().ToLowerInvariant(), TextStyle.Secondary));
            for (var state = 0; state < 4; state++) grid.AddChild(StateButton(kind, label, state));
        }
        buttons.AddChild(grid);
        buttons.AddChild(Ui.Paragraph("Primary: brass fill, the one action that moves the player forward. Secondary: raised with an outline. Ghost: navigation such as Back and Esc. Danger: outline only, always followed by a confirmation.", TextStyle.Secondary));

        // Right column: colours, inputs, tooltip.
        var colors = Section(right, "Colours", 10);
        colors.AddChild(Ui.Text("Surfaces", TextStyle.SmallStrong, UiTokens.Text2));
        colors.AddChild(Swatches(new[] { ("Background", UiTokens.Bg), ("Surface", UiTokens.Surface), ("Surface 2", UiTokens.Surface2), ("Raised", UiTokens.Raised), ("Line", UiTokens.Line), ("Line strong", UiTokens.LineStrong) }));
        colors.AddChild(Ui.Text("Text", TextStyle.SmallStrong, UiTokens.Text2));
        colors.AddChild(Swatches(new[] { ("Primary", UiTokens.Text), ("Secondary", UiTokens.Text2), ("Tertiary", UiTokens.Text3), ("Scrim", UiTokens.Scrim) }));
        colors.AddChild(Ui.Text("Action and state", TextStyle.SmallStrong, UiTokens.Text2));
        colors.AddChild(Swatches(new[] { ("Brass", UiTokens.Brass), ("Hover", UiTokens.BrassHover), ("Focus", UiTokens.Focus), ("Success", UiTokens.Success), ("Warning", UiTokens.Warning), ("Danger", UiTokens.Danger) }));
        colors.AddChild(Ui.Text("Player colours. Always shown together with name and slot number.", TextStyle.SmallStrong, UiTokens.Text2));
        colors.AddChild(Swatches(UiTokens.PlayerColors.Select((c, i) => ((i + 1).ToString(), c)).ToArray(), 64, 40));

        var inputs = Section(right, "Inputs", 8);
        var fields = new GridContainer { Columns = 2 };
        fields.AddThemeConstantOverride("h_separation", 20);
        fields.AddThemeConstantOverride("v_separation", 8);
        var name = Ui.Input("Jonas");
        var empty = Ui.Input("", "Player name");
        var focused = Ui.Input("192.168.1.20");
        focused.AddThemeStyleboxOverride("normal", UiStyles.Input(UiTokens.Focus));
        var error = Ui.Input("192.168.1.");
        Ui.SetError(error, true);
        foreach (var c in new Control[] { name, empty, focused, error }) { c.CustomMinimumSize = new Vector2(280, 40); fields.AddChild(c); }
        fields.AddChild(Ui.Gap(0));
        fields.AddChild(Ui.Text("Enter a full IPv4 address or host name.", TextStyle.Small, UiTokens.DangerLabel));
        var diff = new Dropdown(new[] { new DropdownItem("Easy", "Later", true), new DropdownItem("Medium"), new DropdownItem("Hard", "Later", true), new DropdownItem("Unbeatable", "Later", true) }, 1) { CustomMinimumSize = new Vector2(280, 40) };
        var blue = new Dropdown(UiTokens.PlayerColorNames.Select((n, i) => new DropdownItem(n, i == 1 ? "Mara" : null, i == 1, UiTokens.PlayerColors[i])), 0) { CustomMinimumSize = new Vector2(280, 40) };
        fields.AddChild(diff);
        fields.AddChild(blue);
        inputs.AddChild(fields);
        var disabledToggle = Ui.Toggle("Peaceful", false);
        disabledToggle.Disabled = true;
        inputs.AddChild(Ui.HBox(40,
            Ui.ToggleRow("Pirates", true),
            Ui.ToggleRow("Natives", false, null, new TooltipSpec("Natives", "Native villages are self-sufficient.", "Default: on")),
            disabledToggle));

        return page;
    }

    // ---- Page 2: controls and overflow -----------------------------------------------------------------

    private Control ControlsPage()
    {
        var page = Page("Controls and overflow", "Nothing may leave the screen. Only named regions scroll, headers stay, long text is cut with three dots and shown in full on hover.", out var cols);
        var left = Column(cols, 1f);
        var right = Column(cols, 1f);
        var controls = Section(left, "Controls", 16);
        controls.AddChild(Ui.HBox(20,
            new SegmentedControl(new[] { "Continuous", "Skirmish" }, 1, 156),
            new SegmentedControl(new[] { "1x", "2x", "4x" }, 0, 64),
            new Stepper(2, 16, 8)));
        controls.AddChild(Ui.HBox(20,
            new Stepper(100, 99999, 1000, 100, 200) { Format = v => $"{v} coins" },
            new Stepper(4, 60, 20, 1, 120) { Editable = false },
            new NumberEdit(0, 1_000_000, 25000, 500) { CustomMinimumSize = new Vector2(160, UiTokens.InputHeight) },
            new NumberEdit(0, 999, 0) { PlaceholderText = "Fill", Format = v => v > 0 ? $"{v} t" : "", CustomMinimumSize = new Vector2(90, UiTokens.InputHeight) }));
        controls.AddChild(new TabStrip(new[] { "Map", "Rules" }) { CustomMinimumSize = new Vector2(600, 0), SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
        var group = RadioCard.Group();
        controls.AddChild(Ui.HBox(20,
            new RadioCard("Steam, public", "Listed in the lobby browser.", group, true) { CustomMinimumSize = new Vector2(360, 64) },
            new RadioCard("Direct connect", "Players enter your address.", group) { CustomMinimumSize = new Vector2(360, 64) }));
        var misc = Ui.HBox(20);
        misc.AddChild(Ui.Status("Ready", Tone.Success, 24));
        misc.AddChild(Ui.Status("Not ready", Tone.Warning, 24));
        misc.AddChild(Ui.Status("Host", Tone.Neutral, 24));
        misc.AddChild(Ui.IconBtn("more", "Player options", null, null, bare: true, iconSize: 20));
        misc.AddChild(new Dropdown(UiTokens.PlayerColorNames.Select((n, i) => new DropdownItem(n, null, false, UiTokens.PlayerColors[i])), 1) { CustomMinimumSize = new Vector2(130, 32) });
        misc.AddChild(Ui.Info("Natives", "Native villages are self-sufficient. You can barter goods with them.", "Default: on"));
        misc.AddChild(new StepIndicator(StepState.Done));
        misc.AddChild(new StepIndicator(StepState.Active));
        misc.AddChild(new StepIndicator(StepState.Failed));
        var slider = Ui.Slider(50, 150, 100, 5);
        slider.CustomMinimumSize = new Vector2(240, 24);
        misc.AddChild(slider);
        misc.AddChild(Ui.Text("100 %", TextStyle.Number));
        controls.AddChild(misc);

        var tip = Section(left, "Tooltip: explains a mechanic, opens after 400 ms hover or on keyboard focus", 8);
        tip.AddChild(Ui.HBox(24, StaticTooltip(new TooltipSpec("Natives",
            "Native villages are self-sufficient. You can barter goods with them. Attacking one tribe only affects relations with that tribe.",
            "Default: on")), Ui.Paragraph("Max 380 px wide. The title is the option name, followed by 1 to 3 sentences on what it changes in play. The last line gives the default or the consequence.", TextStyle.Secondary)));

        var slot = Section(right, "Slot row (players table)", 8);
        var table = new DataTable(new[]
        {
            new DataColumn("#", 24), new DataColumn("", 52), new DataColumn("Player"), new DataColumn("Type", 110),
            new DataColumn("Team", 76), new DataColumn("Ping", 60), new DataColumn("Status", 80), new DataColumn("", 32),
        }) { CustomMinimumSize = new Vector2(0, 190) };
        var colorPick = new Dropdown(UiTokens.PlayerColorNames.Select((n, i) => new DropdownItem("", null, false, UiTokens.PlayerColors[i])), 1) { CustomMinimumSize = new Vector2(52, 32) };
        var colorPick2 = new Dropdown(UiTokens.PlayerColorNames.Select((n, i) => new DropdownItem("", null, false, UiTokens.PlayerColors[i])), 0) { CustomMinimumSize = new Vector2(52, 32) };
        table.SetRows(new[]
        {
            new DataRow(1, new object[] { Ui.Text("1", TextStyle.Secondary, UiTokens.Text3), colorPick, "Mara", Ui.Text("Human", TextStyle.Secondary), new Dropdown(new[] { "1", "2", "3", "4" }, 1) { CustomMinimumSize = new Vector2(76, 36) }, Ui.Text("38 ms", TextStyle.NumberSmall, UiTokens.Ping(38)), Ui.Status("Ready", Tone.Success, 24), Ui.IconBtn("more", "Player options", null, null, true, 18) }),
            new DataRow(2, new object[] { Ui.Text("2", TextStyle.Secondary, UiTokens.Text3), colorPick2, "Admiral Horatio Wellington the Third", Ui.Text("Human", TextStyle.Secondary), new Dropdown(new[] { "1", "2", "3", "4" }, 1) { CustomMinimumSize = new Vector2(76, 36) }, Ui.Text("128 ms", TextStyle.NumberSmall, UiTokens.Ping(128)), Ui.Status("Not ready", Tone.Warning, 24), Ui.IconBtn("more", "Player options", null, null, true, 18) }),
        });
        table.Selected = 2;
        slot.AddChild(Ui.Panel(UiTheme.SurfacePanel, table));
        slot.AddChild(Ui.Text("Status colours always come with a word. Ping: green under 80 ms, amber under 150 ms, red above.", TextStyle.Secondary, UiTokens.Text3));

        var lists = Ui.HBox(24);
        lists.SizeFlagsVertical = SizeFlags.ExpandFill;
        var lobbies = Ui.TitledPanel("Lobbies", out var lc);
        lobbies.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var lt = new DataTable(new[] { new DataColumn("Lobby"), new DataColumn("Ping", 64, HorizontalAlignment.Right) });
        lt.SetRows(new[] { ("Kestrel's Trade League", 40), ("Old Harbour", 57), ("Nordsee Haendler", 74), ("Big Map Test", 91), ("Admiral Horatio Wellington's very long lobby name", 108), ("Castaway", 125), ("Night shift", 160) }
            .Select(l => new DataRow(l.Item1, new object[] { l.Item1, Ui.Text(l.Item2 + " ms", TextStyle.NumberSmall, UiTokens.Ping(l.Item2)) })));
        lc.AddChild(lt);
        lists.AddChild(lobbies);
        var chat = Ui.TitledPanel("Chat", out var cc);
        chat.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var log = new ScrollRegion(8);
        foreach (var (who, line) in new[] { ("Mara", "Did you see the pirates near the east isles?"), ("Teun", "yes, they hit my cloth ship twice"), ("Jonas", "I'll build a watchtower at the strait"), ("Mara", "good, I can send cannons later"), ("Teun", "thanks") })
            log.Content.AddChild(Ui.VBox(0, Ui.Text(who, TextStyle.SmallStrong, UiTokens.Text2), Ui.Paragraph(line, TextStyle.Secondary, UiTokens.Text)));
        cc.AddChild(log);
        var newMsgs = Ui.Btn("3 new messages", ButtonKind.Secondary, size: ButtonSize.Compact);
        newMsgs.AddThemeFontSizeOverride("font_size", 13);
        newMsgs.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        cc.AddChild(newMsgs);
        cc.AddChild(Ui.Input("", "Message (Enter to send)"));
        lists.AddChild(chat);
        right.AddChild(lists);

        var growth = Section(right, "Text growth (German, about 35 % longer)", 12);
        growth.AddChild(Ui.HBox(20, Sized(Ui.Primary("Start match", null, "Enter", size: ButtonSize.Dialog), 240), Sized(Ui.Primary("Partie starten", null, "Enter", size: ButtonSize.Dialog), 240), Sized(Ui.Secondary("Zuschauen statt mitspielen", size: ButtonSize.Dialog), 260)));
        return page;
    }

    private static Control StateButton(ButtonKind kind, string label, int state)
    {
        var b = Ui.Btn(label, kind);
        b.CustomMinimumSize = new Vector2(190, 44);
        b.Alignment = HorizontalAlignment.Center;
        var t = UiTheme.Get();
        switch (state)
        {
            case 1:
                b.AddThemeStyleboxOverride("normal", t.GetStylebox("hover", b.ThemeTypeVariation));
                foreach (var n in new[] { "font_color", "icon_normal_color" }) b.AddThemeColorOverride(n, t.GetColor("font_hover_color", b.ThemeTypeVariation));
                break;
            case 2:
                var ring = new Panel { MouseFilter = MouseFilterEnum.Ignore };
                ring.AddThemeStyleboxOverride("panel", UiStyles.FocusRing());
                ring.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
                b.AddChild(ring);
                break;
            case 3:
                b.DisabledReason = "Two players must be ready.";
                break;
        }
        return b;
    }

    private static Control Swatches((string Name, Color Color)[] items, int w = 84, int h = 44)
    {
        var row = Ui.HBox(14);
        foreach (var (n, c) in items)
        {
            var col = Ui.VBox(4);
            var sw = new Panel { CustomMinimumSize = new Vector2(w, h) };
            sw.AddThemeStyleboxOverride("panel", UiStyles.Box(c, UiTokens.Line, 1, UiTokens.RadiusInput));
            col.AddChild(sw);
            col.AddChild(Ui.Text(n, TextStyle.Caption));
            col.AddChild(Ui.Text("#" + c.ToHtml(false).ToUpperInvariant(), TextStyle.Caption, UiTokens.Text3));
            row.AddChild(col);
        }
        return row;
    }

    private static Control StaticTooltip(TooltipSpec spec)
    {
        var p = new PanelContainer { ThemeTypeVariation = UiTheme.PopupPanelKind, SizeFlagsVertical = SizeFlags.ShrinkBegin, SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        p.AddChild(RichTooltip.Build(spec));
        return p;
    }

    // ---- Page 2: components ----------------------------------------------------------------------------

    private Control Components()
    {
        var page = Page("Components and states", "Every state appears in at least one frame. Colour never carries meaning alone: each state also has an icon, a word or a shape change.", out var cols);
        var left = Column(cols, 2.15f);
        var right = Column(cols, 1f);

        var buttons = Section(left, "Buttons");
        var row = new HFlowContainer();
        row.AddThemeConstantOverride("h_separation", 16);
        row.AddThemeConstantOverride("v_separation", 12);
        var go = Ui.Btn("Go to Sheep Farm", ButtonKind.Primary, null, icon: "goto");
        go.CustomMinimumSize = new Vector2(220, 44);
        row.AddChild(go);
        row.AddChild(Sized(Ui.Secondary("Trade offers"), 180));
        row.AddChild(Sized(Ui.Ghost("Show on map"), 160));
        row.AddChild(Sized(Ui.Danger("Declare war"), 180));
        row.AddChild(Sized(Ui.Btn("Offer alliance", ButtonKind.Primary, disabledReason: "Needs relation 60."), 180));
        row.AddChild(Sized(Ui.Secondary("Save game", null, "F5"), 220));
        buttons.AddChild(row);

        var chips = Section(left, "Top bar resource chip");
        var chipRow = Ui.HBox(20);
        foreach (var (id, n, st) in new[] { ("wood", 42, GoodsState.Normal), ("bricks", 8, GoodsState.Low), ("cloth", 4, GoodsState.EmptySoon), ("food", 50, GoodsState.Full) })
        {
            var col = Ui.VBox(8);
            var chip = new ResourceChip(id, framed: true, iconSize: 28);
            chip.Set(n, st);
            chip.Tip = new TooltipSpec(char.ToUpperInvariant(id[0]) + id[1..], $"{n} t of 50 t in stock. Production 1.2 t / min, use 0.8 t / min.");
            col.AddChild(chip);
            col.AddChild(Ui.Text(GoodsStates.Word(st), TextStyle.SmallStrong));
            chipRow.AddChild(col);
        }
        chips.AddChild(chipRow);
        var topbar = new PanelContainer { ThemeTypeVariation = UiTheme.TopBarPanel, CustomMinimumSize = new Vector2(0, 48) };
        var tb = Ui.HBox(20);
        foreach (var (id, n, st) in new[] { ("wood", 42, GoodsState.Normal), ("tools", 12, GoodsState.Normal), ("bricks", 8, GoodsState.Low), ("food", 50, GoodsState.Full), ("cloth", 4, GoodsState.Empty), ("alcohol", 27, GoodsState.Normal) })
        {
            var c = new ResourceChip(id);
            c.Set(n, st);
            tb.AddChild(c);
        }
        tb.AddChild(Ui.VDivider());
        foreach (var (icon, label, key) in new[] { ("economy", "Economy", "G"), ("fleet", "Fleet", "L"), ("diplomacy", "Diplomacy", "Y"), ("events", "Events", "N") })
            tb.AddChild(Ui.IconBtn(icon, label, null, key));
        topbar.AddChild(tb);
        chips.AddChild(topbar);

        var cards = Section(left, "Build card states");
        var cardRow = Ui.HBox(46);
        var weaver = new BuildCard("Weaver", "cloth", 200);
        var sheep = new BuildCard("Sheep Farm", "wool", 200);
        sheep.AddThemeStyleboxOverride("normal", UiStyles.Box(UiTokens.Raised, UiTokens.Text3, 1, UiTokens.RadiusCard));
        var placing = new BuildCard("Weaver", "cloth", 200) { State = BuildCardState.Placing };
        var butcher = new BuildCard("Butcher", "food", 150);
        butcher.SetCost(150, "bricks", 10);
        var shipyard = new BuildCard("Small Shipyard", "wood", 0);
        shipyard.SetLocked("120 Settlers");
        foreach (var (card, label) in new (BuildCard, string)[] { (weaver, "Default"), (sheep, "Hover"), (placing, "Placing"), (butcher, "Missing material"), (shipyard, "Locked") })
            cardRow.AddChild(Ui.VBox(8, card, Ui.Text(label, TextStyle.SmallStrong)));
        cards.AddChild(cardRow);

        var tips = Section(left, "Tooltip types");
        tips.AddChild(Ui.HBox(36,
            StaticTooltip(TooltipSpec.Label("Demolish", "X")),
            StaticTooltip(new TooltipSpec("Trade agreement", "Lets both sides buy and sell at each other's Trading Posts and use them as route stops. Raises relation slowly while you trade.", "Can be cancelled by either side.")),
            StaticTooltip(new TooltipSpec("Weaver", "Turns 2 Wool into 1 Cloth every 31 s. Needs Wool delivered by road from a Sheep Farm.\n\nCost 200 coins, 6 Wood, 3 Tools. Upkeep 10 per min.", "Settlers need Cloth to grow.", "B", TooltipKind.Building))));

        var icons = Section(left, "Icons");
        var iconRow = Ui.HBox(22);
        foreach (var g in new[] { "wood", "tools", "bricks", "cloth", "food", "spices", "jewelry", "muskets" }) iconRow.AddChild(Ui.Goods(g, 48));
        iconRow.AddChild(Ui.Gap(40));
        foreach (var u in new[] { "economy", "fleet", "diplomacy", "events", "build", "road", "pirates", "natives", "warning", "routes" }) iconRow.AddChild(Ui.Icon(u, 24));
        icons.AddChild(iconRow);

        // Right column.
        var pills = Section(right, "Pills and keycaps");
        pills.AddChild(Ui.HBox(12, Ui.Status("Friendly", Tone.Success), Ui.Status("Waits for Wool", Tone.Warning), Ui.Status("Urgent", Tone.Danger), Ui.Status("Peace"), Ui.Status("Trade agreement", Tone.Info)));
        pills.AddChild(Ui.HBox(10, Ui.Key("Esc"), Ui.Key("B"), Ui.Key("F5"), Ui.Key("Enter"), Ui.Key("P")));

        var cells = Section(right, "Goods cell");
        var cellRow = new HFlowContainer();
        cellRow.AddThemeConstantOverride("h_separation", 16);
        cellRow.AddThemeConstantOverride("v_separation", 12);
        foreach (var (id, n, st) in new[] { ("wool", 6, GoodsState.Normal), ("bricks", 8, GoodsState.Low), ("cloth", 4, GoodsState.Empty) })
        {
            var cell = new GoodsCell(id);
            cell.Set(n, 50, st);
            cellRow.AddChild(cell);
        }
        cellRow.AddChild(new GoodsCell(null));
        cells.AddChild(cellRow);

        var cond = Section(right, "Condition rows", 10);
        cond.AddChild(new ConditionRow("Weaver built", "1 on Isla Verde", ConditionState.Met));
        cond.AddChild(new ConditionRow("Connect the second Sheep Farm", "road", ConditionState.Missing));
        cond.AddChild(new ConditionRow("Alliance", "Needs relation 60", ConditionState.Locked));

        var notes = Section(right, "Notifications", 12);
        notes.AddChild(new NotificationCard(NotificationPriority.Urgent, "Isla Verde runs out of Cloth", "4 t left, about 20 min. Then Settlers stop growing.", "1:23:52", "Go to Trading Post"));
        notes.AddChild(new NotificationCard(NotificationPriority.Warning, "Weaver waits for Wool", "Only 1 of 2 Sheep Farms delivers.", "1:22:10", "Go to Weaver"));
        notes.AddChild(new NotificationCard(NotificationPriority.Info, "15 Settlers reached", "Unlocked Quarry, Stonemason and Fire Station.", "1:20:31", "Open build menu"));
        return page;
    }

    private static Control Sized(Control c, int w)
    {
        c.CustomMinimumSize = new Vector2(w, c.CustomMinimumSize.Y);
        return c;
    }

    // ---- Page 3 and 4: window, table, dialog, dropdown --------------------------------------------------

    private Control WindowPage()
    {
        var page = new Control();
        page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var frame = new WindowFrame("Economy", "G");
        frame.Position = new Vector2(240, 140);
        frame.Size = new Vector2(1440, 800);
        frame.AddTabs("Goods", "Population", "Finance", "Statistics");
        var scope = new Dropdown(new[] { "All islands", "Isla Verde", "Kestrel Rock" }) { CustomMinimumSize = new Vector2(200, 36) };
        frame.HeaderExtras.AddChild(scope);

        var body = Ui.HBox(28);
        var left = Ui.VBox(16);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        left.SizeFlagsStretchRatio = 2.2f;
        var filters = Ui.HBox(8);
        var group = new ButtonGroup();
        foreach (var (f, i) in new[] { "All", "Deficit", "Building", "Needs", "Raw", "Intermediate" }.Select((f, i) => (f, i))) filters.AddChild(Ui.Chip(f, i == 0, group));
        filters.AddChild(Ui.Spacer());
        filters.AddChild(Ui.Text("Per minute, last 5 minutes", TextStyle.Caption));
        left.AddChild(filters);
        var table = new DataTable(new[]
        {
            new DataColumn("Good", 0, HorizontalAlignment.Left, true),
            new DataColumn("Stock", 70, HorizontalAlignment.Right, true),
            new DataColumn("Capacity", 80, HorizontalAlignment.Right),
            new DataColumn("Produced", 90, HorizontalAlignment.Right, true),
            new DataColumn("Used", 80, HorizontalAlignment.Right, true),
            new DataColumn("Balance", 90, HorizontalAlignment.Right, true),
            new DataColumn("State", 120),
        }, 52);
        var goods = new (string Id, string Name, int Stock, double Prod, double Used, GoodsState State)[]
        {
            ("cloth", "Cloth", 4, 0, 0.6, GoodsState.Empty), ("bricks", "Bricks", 8, 0.4, 0.9, GoodsState.Low),
            ("tools", "Tools", 12, 0.5, 0.5, GoodsState.Normal), ("wood", "Wood", 42, 2.1, 1.4, GoodsState.Normal),
            ("food", "Food", 50, 1.8, 1.1, GoodsState.Full), ("alcohol", "Alcohol", 27, 0.6, 0.4, GoodsState.Normal),
            ("wool", "Wool", 6, 0.8, 0.8, GoodsState.Normal), ("tobacco_products", "Tobacco products from the very long named distant plantation", 3, 0, 0.1, GoodsState.EmptySoon),
            ("spices", "Spices", 0, 0, 0, GoodsState.Normal), ("grain", "Grain", 18, 1.0, 0.7, GoodsState.Normal),
        };
        table.SetRows(goods.Select(g =>
        {
            var name = Ui.HBox(10, Ui.Goods(g.Id, 32), Ui.Text(g.Name, TextStyle.BodyStrong, null, true));
            var bal = g.Prod - g.Used;
            var balance = Ui.Text((bal >= 0 ? "+" : "") + bal.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), TextStyle.NumberSmall, bal < 0 ? UiTokens.DangerText : bal > 0 ? UiTokens.Success : UiTokens.Text2);
            balance.HorizontalAlignment = HorizontalAlignment.Right;
            var stock = Ui.Text(g.Stock.ToString(), TextStyle.NumberSmall, GoodsStates.Text(g.State));
            stock.HorizontalAlignment = HorizontalAlignment.Right;
            return new DataRow(g.Id, new object[]
            {
                name, stock, "100", g.Prod.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
                g.Used.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), balance,
                g.State == GoodsState.Normal ? Ui.Text("Normal", TextStyle.Small) : Ui.Status(GoodsStates.Word(g.State), g.State == GoodsState.Full ? Tone.Info : g.State == GoodsState.Low ? Tone.Warning : Tone.Danger),
            }, new IComparable?[] { g.Name, g.Stock, 100, g.Prod, g.Used, bal, (int)g.State });
        }));
        table.SortBy(5, true);
        table.Selected = "cloth";
        left.AddChild(table);
        body.AddChild(left);

        var detail = Ui.Panel(UiTheme.CardPanel);
        detail.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var dcol = Ui.VBox(12);
        dcol.AddChild(Ui.HBox(12, Ui.Goods("cloth", 40), Ui.Text("Cloth", TextStyle.DetailHeading)));
        dcol.AddChild(Ui.Status("Empty while needed", Tone.Danger));
        dcol.AddChild(Ui.Paragraph("Settlers on Isla Verde need Cloth. Nothing produces it yet, so happiness falls in about 20 min.", TextStyle.Secondary));
        dcol.AddChild(Ui.Overline("Chain", true));
        dcol.AddChild(new ConditionRow("Sheep Farm", "2 built", ConditionState.Met));
        dcol.AddChild(new ConditionRow("Weaver", "none", ConditionState.Missing));
        dcol.AddChild(new ConditionRow("Tailor", "Needs Citizens", ConditionState.Locked));
        dcol.AddChild(Ui.Overline("Edge of the screen", true));
        _edgeDropdown = new Dropdown(new[] { new DropdownItem("Easy", "Later", true), new DropdownItem("Medium"), new DropdownItem("Hard", "Later", true), new DropdownItem("Unbeatable", "Later", true) }, 1);
        dcol.AddChild(Ui.Spacer());
        dcol.AddChild(_edgeDropdown);
        detail.AddChild(dcol);
        body.AddChild(detail);
        frame.SetContent(body);

        frame.AddFooterLeft(Ui.Secondary("Show on map", null, null, "goto"));
        frame.AddFooterLeft(Ui.Danger("Stop imports"));
        frame.AddFooterRight(Ui.Reason("Weaver needs 6 Wood, you have 42."));
        frame.AddFooterRight(Ui.Primary("Build a Weaver", null, "Enter", "build"));
        page.AddChild(frame);
        return page;
    }

    private void OpenDialog()
    {
        var d = new ModalDialog("Continue saved match", 560, dividers: true);
        var group = new ButtonGroup();
        foreach (var (s, i) in new[] { "Old Harbour, 4 players", "Spice league, 3 players", "Friday archipelago, 5 players", "Test with Lina, 2 players", "Long run, 6 players", "Admiral Horatio Wellington's very long harbour league, 8 players", "Castaway, 2 players", "Night shift, 3 players" }.Select((s, i) => (s, i)))
        {
            var row = Ui.Row(s);
            row.ToggleMode = true;
            row.ButtonGroup = group;
            row.ButtonPressed = i == 0;
            row.Ellipsis = true;
            d.Body.AddChild(row);
        }
        d.SetCancel("Cancel");
        d.SetPrimary("Host lobby", () => d.Close());
        _dialog = d.Open();
    }
}
