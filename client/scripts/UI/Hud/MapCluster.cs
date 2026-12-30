using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI;

/// <summary>H01 map cluster, bottom right, 260 wide: goal card with progress, score list (own row highlighted),
/// minimap frame with the large map button, layer toggles (Territory, Routes, Pirates).</summary>
public sealed partial class MapCluster : VBoxContainer
{
    public const int Width = 260;
    private const int RowHeight = 19;

    private readonly Hud _hud;
    private readonly VBoxContainer _goal;
    private readonly KitLabel _goalTitle, _goalValue;
    private readonly ThinBar _goalBar;
    private readonly VBoxContainer _scores;
    private readonly List<ScoreRow> _scoreRows = new();

    public MapCluster(Hud hud, Minimap minimap)
    {
        _hud = hud;
        Name = "MapCluster";
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 8);
        SetAnchorsPreset(LayoutPreset.BottomRight);
        GrowHorizontal = GrowDirection.Begin;
        GrowVertical = GrowDirection.Begin;
        OffsetLeft = -(Width + 16);
        OffsetRight = -16;
        OffsetBottom = -16;
        OffsetTop = -16;
        CustomMinimumSize = new Vector2(Width, 0);

        // Goal and ranking card.
        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        card.AddThemeStyleboxOverride("panel", UiStyles.Box(new Color(UiTokens.Surface, 0.97f), UiTokens.Line, 1, UiTokens.RadiusPanel, 14, 12));
        var col = Ui.VBox(0);
        col.MouseFilter = MouseFilterEnum.Ignore;
        card.AddChild(col);
        _goal = Ui.VBox(4);
        _goal.MouseFilter = MouseFilterEnum.Ignore;
        // Progress next to the overline, so long goals like "1,000,000 coins" get the full width.
        var goalHead = Ui.HBox(8);
        goalHead.MouseFilter = MouseFilterEnum.Ignore;
        var overline = Ui.Overline("Goal", true);
        overline.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        goalHead.AddChild(overline);
        _goalValue = Ui.Text("", TextStyle.SmallStrong, UiTokens.Text2);
        _goalValue.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        goalHead.AddChild(_goalValue);
        _goal.AddChild(goalHead);
        _goalTitle = GoodsStock.Cut(Ui.Text("", TextStyle.BodyStrong));
        _goalTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _goal.AddChild(_goalTitle);
        _goalBar = new ThinBar(0, UiTokens.Brass, 6);
        _goalBar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _goal.AddChild(_goalBar);
        _goal.AddChild(Ui.Gap(0, 8));
        _goal.AddChild(Ui.Divider());
        _goal.AddChild(Ui.Gap(0, 6));
        col.AddChild(_goal);
        col.AddChild(Ui.Overline("Score", true));
        col.AddChild(Ui.Gap(0, 3));
        _scores = Ui.VBox(0);
        _scores.MouseFilter = MouseFilterEnum.Ignore;
        // Rows reach 8 px into the card padding so the own-row highlight is wider than the text column.
        var bleed = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        bleed.AddThemeConstantOverride("margin_left", -8);
        bleed.AddThemeConstantOverride("margin_right", -8);
        bleed.AddChild(_scores);
        col.AddChild(bleed);
        foreach (var _ in hud.GameSim.State.Players)
        {
            var row = new ScoreRow();
            _scores.AddChild(row);
            _scoreRows.Add(row);
        }
        AddChild(card);

        // Minimap frame: ocean ground, map clipped to the rounded frame, outline and large map button on top.
        var frame = new Control { CustomMinimumSize = new Vector2(Width, 248), MouseFilter = MouseFilterEnum.Ignore };
        var clip = new Panel { ClipChildren = ClipChildrenMode.AndDraw, MouseFilter = MouseFilterEnum.Ignore };
        clip.AddThemeStyleboxOverride("panel", UiStyles.Box(Minimap.OceanColor, null, 0, UiTokens.RadiusPanel));
        clip.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        frame.AddChild(clip);
        minimap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        clip.AddChild(minimap);
        var outline = new Panel { MouseFilter = MouseFilterEnum.Ignore };
        outline.AddThemeStyleboxOverride("panel", UiStyles.Outline(UiTokens.Line, 1, UiTokens.RadiusPanel));
        outline.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        frame.AddChild(outline);
        var large = Ui.IconBtn("map", "Large map", () => _hud.LargeMap.Toggle(), "M", iconSize: 18);
        large.CustomMinimumSize = new Vector2(30, 30);
        large.FocusMode = FocusModeEnum.None;
        large.AddThemeStyleboxOverride("normal", UiStyles.Box(new Color(UiTokens.Surface, 0.9f), null, 0, UiTokens.RadiusInput, 6, 6));
        large.AddThemeStyleboxOverride("hover", UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusInput, 6, 6));
        large.SetAnchorsPreset(LayoutPreset.TopRight);
        large.OffsetLeft = -38;
        large.OffsetRight = -8;
        large.OffsetTop = 8;
        large.OffsetBottom = 38;
        frame.AddChild(large);
        AddChild(frame);

        // Layer toggles.
        var layers = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        layers.AddThemeStyleboxOverride("panel", UiStyles.Box(new Color(UiTokens.Surface, 0.97f), UiTokens.Line, 1, UiTokens.RadiusCard, 3, 3));
        var lrow = Ui.HBox(2);
        layers.AddChild(lrow);
        lrow.AddChild(LayerButton("Territory", "Land colours by owner and territory borders.", () => AppSettings.ShowTerritory, v => AppSettings.ShowTerritory = v, minimap));
        lrow.AddChild(LayerButton("Routes", "Your trade routes as lines between their stops.", () => AppSettings.ShowRoutes, v => AppSettings.ShowRoutes = v, minimap));
        lrow.AddChild(LayerButton("Pirates", "Pirate waters you know of, rumours as dashed circles, nests as skulls.", () => AppSettings.ShowPirateZones, v => AppSettings.ShowPirateZones = v, minimap));
        AddChild(layers);
        Refresh();
    }

    private readonly List<(KitButton Button, Func<bool> Get)> _layers = new();

    private KitButton LayerButton(string label, string body, Func<bool> get, Action<bool> set, Minimap minimap)
    {
        var b = new KitButton(label) { ToggleMode = true, FocusMode = FocusModeEnum.None, Tip = new TooltipSpec(label, body, "Shown on the minimap and the large map.") };
        b.CustomMinimumSize = new Vector2(62, 24);
        b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        b.AddThemeStyleboxOverride("normal", UiStyles.Empty(4, 0));
        b.AddThemeStyleboxOverride("hover", UiStyles.Box(UiTokens.Surface2, null, 0, UiTokens.RadiusInput, 4, 0));
        b.AddThemeStyleboxOverride("pressed", UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusInput, 4, 0));
        b.AddThemeStyleboxOverride("hover_pressed", UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusInput, 4, 0));
        b.AddThemeFontSizeOverride("font_size", 12);
        b.AddThemeColorOverride("font_color", UiTokens.Text3);
        b.AddThemeColorOverride("font_hover_color", UiTokens.Text2);
        b.AddThemeColorOverride("font_pressed_color", UiTokens.Text);
        b.AddThemeColorOverride("font_hover_pressed_color", UiTokens.Text);
        b.SetPressedNoSignal(get());
        _layers.Add((b, get));
        b.Toggled += on =>
        {
            set(on);
            AppSettings.Save();
            minimap.LayersChanged();
        };
        return b;
    }

    /// <summary>Updates goal progress and the ranking (once a second).</summary>
    public void Refresh()
    {
        foreach (var (button, get) in _layers)
            if (button.ButtonPressed != get()) button.SetPressedNoSignal(get());
        var sim = _hud.GameSim;
        var victory = sim.State.Victory;
        var condition = sim.Content.FindVictoryCondition(victory.ConditionId);
        var hasGoal = !victory.Continued && condition is not null && condition.Type != VictoryType.None
            && (!condition.HasTarget || victory.Target > 0);
        _goal.Visible = hasGoal;
        if (hasGoal) RefreshGoal(sim, condition!);

        var scores = ScoreRules.ComputeAll(sim);
        var ranked = sim.State.Players.Values.OrderByDescending(pl => scores[pl.Id].Total).ThenBy(pl => pl.Id).ToList();
        for (var i = 0; i < _scoreRows.Count; i++)
        {
            if (i >= ranked.Count) { _scoreRows[i].Visible = false; continue; }
            var pl = ranked[i];
            var s = scores[pl.Id];
            _scoreRows[i].Visible = true;
            _scoreRows[i].Set(i + 1, pl.Name, Palette.FromHex(pl.Color), s.Total, pl.Id == _hud.LocalPlayer,
                new TooltipSpec(pl.Name, $"Buildings {s.Buildings:N0}, residents {s.Residents:N0}, goods produced {s.Goods:N0}, money {s.Money:N0}, settled area {s.Area:N0}, siege {s.Siege:N0}.", null));
        }
    }

    /// <summary>DD-134: own progress towards the target, or the opponents left in a Military match.</summary>
    private void RefreshGoal(GameSimulation sim, VictoryConditionDefinition condition)
    {
        var victory = sim.State.Victory;
        var me = _hud.LocalPlayer;
        var watching = !sim.State.Players.ContainsKey(me);
        var opponents = VictoryText.Opponents(sim, me);
        var own = victory.Progress.GetValueOrDefault(me);
        var title = VictoryText.Name(condition);
        if (!condition.HasTarget)
        {
            var left = opponents.Where(p => !p.IsDefeated).ToList();
            var noun = watching ? "player" : "opponent";
            _goalTitle.Text = "Last side standing";
            _goalValue.Text = $"{left.Count} {noun}{(left.Count == 1 ? "" : "s")} left";
            _goalBar.Value = opponents.Count > 0 ? (opponents.Count - left.Count) / (float)opponents.Count : 0;
            var names = left.Count > 0 ? $" Still in the match: {string.Join(", ", left.Select(p => p.Name))}." : "";
            var conquests = watching ? "" : $" You conquered {VictoryText.Number(own)} settlement{(own == 1 ? "" : "s")}.";
            _goalTitle.Tip = new TooltipSpec(title, VictoryText.Description(condition) + names + conquests);
            return;
        }

        var leader = opponents.Where(p => !p.IsDefeated)
            .OrderByDescending(p => victory.Progress.GetValueOrDefault(p.Id)).ThenBy(p => p.Id).FirstOrDefault();
        var best = leader is null ? 0 : victory.Progress.GetValueOrDefault(leader.Id);
        var shown = watching ? best : own;
        var goal = VictoryText.Amount(sim.Content, condition, victory.Target);
        _goalTitle.Text = goal;
        _goalValue.Text = $"{VictoryText.Number(shown)} / {VictoryText.Number(victory.Target)}";
        _goalBar.Value = Math.Clamp(shown / (float)victory.Target, 0f, 1f);
        var higher = VictoryText.HasHigherTier(sim.Content, condition) ? " Residents of higher tiers count too." : "";
        var mine = watching ? "" : $" You have {VictoryText.Number(own)}.";
        var rival = leader is null ? "" : $" {leader.Name} has {VictoryText.Number(best)}.";
        _goalTitle.Tip = new TooltipSpec(title, $"The first player with {goal} wins.{higher}{mine}{rival}");
        _hud.WatchVictoryProgress();
    }

    /// <summary>Ranking row: rank, colour square, name, score. The own row is bold on a raised ground.</summary>
    private sealed partial class ScoreRow : PanelContainer
    {
        private readonly KitLabel _rank, _name, _score;
        private readonly ColorRect _swatch;
        private TooltipSpec? _tip;
        private bool? _own;

        public ScoreRow()
        {
            MouseFilter = MouseFilterEnum.Stop;
            CustomMinimumSize = new Vector2(0, RowHeight);
            var row = Ui.HBox(0);
            row.MouseFilter = MouseFilterEnum.Ignore;
            AddChild(row);
            _rank = Ui.Text("", TextStyle.Small, UiTokens.Text3);
            _rank.AddThemeFontOverride("font", UiFonts.RegularTabular);
            _rank.CustomMinimumSize = new Vector2(16, 0);
            row.AddChild(_rank);
            _swatch = new ColorRect { CustomMinimumSize = new Vector2(10, 10), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
            row.AddChild(_swatch);
            row.AddChild(Ui.Gap(8));
            _name = GoodsStock.Cut(Ui.Text("", TextStyle.Small, UiTokens.Text2));
            _name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(_name);
            _score = Ui.Text("", TextStyle.Small, UiTokens.Text2);
            _score.AddThemeFontOverride("font", UiFonts.RegularTabular);
            _score.HorizontalAlignment = HorizontalAlignment.Right;
            row.AddChild(_score);
        }

        public void Set(int rank, string name, Color color, long score, bool own, TooltipSpec tip)
        {
            _rank.Text = rank.ToString(CultureInfo.InvariantCulture);
            _name.Text = name;
            _swatch.Color = color;
            _score.Text = score.ToString("N0", CultureInfo.InvariantCulture);
            _tip = tip;
            TooltipText = tip.PlainText;
            if (_own == own) return;
            _own = own;
            AddThemeStyleboxOverride("panel", own ? UiStyles.Box(UiTokens.Raised, null, 0, 3, 8, 0) : UiStyles.Empty(8, 0));
            var font = own ? UiFonts.BoldTabular : UiFonts.RegularTabular;
            _score.AddThemeFontOverride("font", font);
            _name.AddThemeFontOverride("font", own ? UiFonts.Bold : UiFonts.Regular);
            Ui.Tint(_name, own ? UiTokens.Text : UiTokens.Text2);
            Ui.Tint(_score, own ? UiTokens.Text : UiTokens.Text2);
        }

        public override GodotObject? _MakeCustomTooltip(string forText) => _tip is null ? null : RichTooltip.Build(_tip);
    }
}
