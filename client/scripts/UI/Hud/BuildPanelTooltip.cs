using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Building tooltip of the build panel, opened after 400 ms on a card and placed above the panel, centred
/// on the card (H02b: never over the panel, selection panel or map cluster).
/// Full (H02, 380 wide): name, footprint, purpose, recipe with icons and cycle, cost, upkeep, placement needs,
/// extras, unlock progress as a bar (DD-127), balancing hint, controls line. Compact (H02b, 300 wide, while placing): name, recipe sentence
/// with hint, cost and upkeep sentence, "Click to switch to this building."</summary>
public sealed partial class BuildPanelTooltip : PanelContainer
{
    private const int FullWidth = 380;
    private const int CompactWidth = 300;
    private const int Inner = FullWidth - 32;

    private readonly VBoxContainer _col;

    public BuildPanelTooltip()
    {
        Name = "BuildTooltip";
        TopLevel = true;
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 20;
        AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Popup, UiTokens.LineStrong, 1, UiTokens.RadiusCard, 16, 14).WithShadow(12, 8));
        _col = Ui.VBox(8);
        _col.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_col);
    }

    /// <summary>Shows the tooltip for <paramref name="e"/> above <paramref name="anchor"/> (global rect of the card),
    /// keeping <paramref name="bottom"/> (top of the panel minus a gap) as the lowest edge.</summary>
    public void Open(GameSimulation sim, BuildEntry e, BuildEntryState state, bool compact, bool current, Rect2 anchor, float bottom, Vector2 screen)
    {
        foreach (var c in _col.GetChildren())
        {
            _col.RemoveChild(c);
            c.QueueFree();
        }
        if (compact) FillCompact(sim, e, state, current);
        else FillFull(sim, e, state);
        var width = compact ? CompactWidth : FullWidth;
        CustomMinimumSize = new Vector2(width, 0);
        Size = new Vector2(width, 0);
        Visible = true;
        ResetSize();
        var size = GetCombinedMinimumSize();
        Size = new Vector2(width, size.Y);
        var x = Mathf.Clamp(anchor.GetCenter().X - width / 2f, UiTokens.PopupEdge, screen.X - width - UiTokens.PopupEdge);
        var y = Math.Max(UiTokens.TopBarHeight + 8, bottom - Size.Y);
        GlobalPosition = new Vector2(x, y);
    }

    public void Close() => Visible = false;

    // ---------------------------------------------------------------- layouts

    private void FillFull(GameSimulation sim, BuildEntry e, BuildEntryState state)
    {
        var head = Ui.HBox(12);
        head.MouseFilter = MouseFilterEnum.Ignore;
        var title = Text(e.Name, UiFonts.Bold, 16, UiTokens.Text);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        var size = Text(BuildCatalog.FootprintText(e), UiFonts.Regular, 12, UiTokens.Text3);
        size.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(size);
        _col.AddChild(head);
        var purpose = BuildCatalog.Purpose(sim, e);
        if (purpose.Length > 0) _col.AddChild(Wrap(purpose, 13, UiTokens.Text2, Inner));

        if (e.Def?.Recipe is { Outputs.Count: > 0 } recipe)
        {
            var box = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
            box.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface, null, 0, UiTokens.RadiusInput, 12, 10));
            var row = Ui.HBox(8);
            row.MouseFilter = MouseFilterEnum.Ignore;
            foreach (var i in recipe.Inputs) row.AddChild(GoodAmount(sim, i.Resource, i.Amount));
            if (recipe.Inputs.Count > 0) row.AddChild(Ui.Icon("chevronRight", 20, UiTokens.Text3));
            foreach (var o in recipe.Outputs) row.AddChild(GoodAmount(sim, o.Resource, o.Amount));
            row.AddChild(Ui.Spacer());
            var cycle = Text($"every {recipe.CycleSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s", UiFonts.Regular, 13, UiTokens.Text2);
            cycle.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(cycle);
            box.AddChild(row);
            _col.AddChild(Ui.Gap(0, 4));
            _col.AddChild(box);
            _col.AddChild(Ui.Gap(0, 2));
        }

        var grid = new GridContainer { Columns = 2, MouseFilter = MouseFilterEnum.Ignore };
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 8);
        if (BuildCatalog.Cost(sim, e) is { } cost)
        {
            AddLabel(grid, "Cost");
            var costRow = Ui.HBox(6);
            costRow.MouseFilter = MouseFilterEnum.Ignore;
            if (cost.Coins > 0 || cost.Goods.Count == 0) costRow.AddChild(CostItem("coins", cost.Coins, state.CoinsShort));
            foreach (var g in cost.Goods) costRow.AddChild(CostItem(g.Resource, g.Amount, state.MissingGood == g.Resource));
            if (e.Kind is BuildEntryKind.Tree or BuildEntryKind.Field) costRow.AddChild(Text("each", UiFonts.Regular, 13, UiTokens.Text3));
            if (e.Kind == BuildEntryKind.Surface) costRow.AddChild(Text("per tile", UiFonts.Regular, 13, UiTokens.Text3));
            grid.AddChild(costRow);
        }
        if (BuildCatalog.Upkeep(e) is { } upkeep) AddRow(grid, "Upkeep", upkeep, UiTokens.Text2);
        AddRow(grid, "Needs", BuildCatalog.Needs(sim, e), UiTokens.Text2);
        foreach (var (label, value) in BuildCatalog.Extras(sim, e)) AddRow(grid, label, value, UiTokens.Text2);
        if (state.Lock is { Progress: null } plain) AddRow(grid, "Unlocks", plain.Detail, UiTokens.Warning);
        _col.AddChild(grid);
        if (state.Lock is { Progress: { } progress })
        {
            _col.AddChild(Ui.Gap(0, 2));
            _col.AddChild(ProgressBox(progress, Inner));
        }

        var hint = state.Locked ? null : BuildCatalog.Hint(sim, e);
        _col.AddChild(Ui.Gap(0, 2));
        _col.AddChild(Ui.Divider());
        if (hint is not null)
        {
            var hintRow = Ui.HBox(8);
            hintRow.MouseFilter = MouseFilterEnum.Ignore;
            var icon = Ui.Icon("info", 16, UiTokens.Focus);
            icon.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            hintRow.AddChild(icon);
            hintRow.AddChild(Wrap(hint, 13, UiTokens.Text, Inner - 24));
            _col.AddChild(hintRow);
        }
        _col.AddChild(Wrap(state.Locked ? "Locked. You can look, but not place it yet." : BuildCatalog.Controls(e), 12, UiTokens.Text3, Inner));
    }

    private void FillCompact(GameSimulation sim, BuildEntry e, BuildEntryState state, bool current)
    {
        _col.AddThemeConstantOverride("separation", 6);
        _col.AddChild(Text(e.Name, UiFonts.Bold, 14, UiTokens.Text));
        var sentence = BuildCatalog.RecipeSentence(sim, e) ?? BuildCatalog.Purpose(sim, e);
        if (BuildCatalog.Hint(sim, e) is { } hint && !state.Locked) sentence += " " + hint;
        if (sentence.Length > 0) _col.AddChild(Wrap(sentence, 13, UiTokens.Text2, CompactWidth - 28));
        if (BuildCatalog.Cost(sim, e) is { } cost)
        {
            var parts = new List<string>();
            if (cost.Coins > 0) parts.Add($"{cost.Coins} coins");
            foreach (var g in cost.Goods) parts.Add($"{g.Amount} {Core.GameText.ResourceName(sim, g.Resource)}");
            var text = "Cost " + (parts.Count == 0 ? "nothing" : string.Join(", ", parts)) + ".";
            if (e.Def is { UpkeepPerMinute: > 0 } d) text += $" Upkeep {d.UpkeepPerMinute.ToString("0.#", CultureInfo.InvariantCulture)} / min.";
            _col.AddChild(Wrap(text, 13, state.CoinsShort || state.MissingGood is not null ? UiTokens.DangerText : UiTokens.Text2, CompactWidth - 28));
        }
        if (state.Lock is { Progress: { } progress }) _col.AddChild(ProgressBox(progress, CompactWidth - 32));
        else if (state.Lock is { } plain) _col.AddChild(Wrap(plain.Detail, 13, UiTokens.Warning, CompactWidth - 28));
        _col.AddChild(Ui.Gap(0, 2));
        _col.AddChild(Wrap(state.Locked ? "Locked for now." : current ? "Click to stop placing it." : "Click to switch to this building.", 12, UiTokens.Text3, CompactWidth - 28));
    }

    // ---------------------------------------------------------------- pieces

    private static Label Text(string text, Font font, int size, Color color)
    {
        var l = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        l.AddThemeFontOverride("font", font);
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    private static Label Wrap(string text, int size, Color color, int width)
    {
        var l = Text(text, UiFonts.Regular, size, color);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.CustomMinimumSize = new Vector2(width, 0);
        return l;
    }

    /// <summary>Unlock progress: what counts, have / need, the bar and a short note.</summary>
    private static Control ProgressBox(UnlockProgress p, int width)
    {
        var box = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface, null, 0, UiTokens.RadiusInput, 12, 10));
        var col = Ui.VBox(7);
        col.MouseFilter = MouseFilterEnum.Ignore;
        var head = Ui.HBox(6);
        head.MouseFilter = MouseFilterEnum.Ignore;
        var icon = p.TierId is { } tier && UiIcons.HasIcon("tier_" + tier) ? "tier_" + tier : "lock";
        head.AddChild(Ui.Icon(icon, 18, UiTokens.Text2));
        var title = Text(p.Title, UiFonts.SemiBold, 13, UiTokens.Text);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        head.AddChild(Text(p.Have.ToString(CultureInfo.InvariantCulture), UiFonts.BoldTabular, 14, UiTokens.Text));
        head.AddChild(Text($"/ {p.Need.ToString(CultureInfo.InvariantCulture)} {p.Unit}".TrimEnd(), UiFonts.SemiBoldTabular, 14, UiTokens.Text2));
        col.AddChild(head);
        col.AddChild(new ThinBar(p.Share, UiTokens.Brass, 8));
        col.AddChild(Wrap(p.Note, 12, UiTokens.Text2, width - 24));
        box.AddChild(col);
        return box;
    }

    private static Control GoodAmount(GameSimulation sim, string resource, int amount)
    {
        var row = Ui.HBox(6);
        row.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(Ui.Goods(resource, 32));
        var l = Text($"{amount} {Core.GameText.ResourceName(sim, resource)}", UiFonts.SemiBold, 13, UiTokens.Text);
        l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(l);
        return row;
    }

    private static Control CostItem(string resource, int amount, bool missing)
    {
        var row = Ui.HBox(4);
        row.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(Ui.Goods(resource, 18));
        var l = Text(amount.ToString(CultureInfo.InvariantCulture), missing ? UiFonts.BoldTabular : UiFonts.SemiBoldTabular, 13, missing ? UiTokens.DangerText : UiTokens.Text);
        l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(l);
        row.AddChild(Ui.Gap(6));
        return row;
    }

    private static void AddLabel(GridContainer grid, string label)
    {
        var l = Text(label, UiFonts.Regular, 13, UiTokens.Text3);
        l.CustomMinimumSize = new Vector2(68, 0);
        l.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        grid.AddChild(l);
    }

    private static void AddRow(GridContainer grid, string label, string value, Color color)
    {
        AddLabel(grid, label);
        grid.AddChild(Wrap(value, 13, color, Inner - 80));
    }
}
