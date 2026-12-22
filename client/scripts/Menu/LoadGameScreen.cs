using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Load game (frame 11): filter All / Manual / Autosaves with counts, search, save table (name with an Auto
/// pill, map, game time, saved) and a details panel with map preview, game time, victory, population, treasury and
/// players. Primary Load game (Enter, double click). Delete asks for confirmation. Saves that cannot be loaded stay
/// listed with the reason. The table scrolls under its sticky header, the details panel on its own.</summary>
public partial class LoadGameScreen : MenuScreen
{
    private SegmentedControl _filter = null!;
    private LineEdit _search = null!;
    private DataTable _table = null!;
    private VBoxContainer _listState = null!;
    private VBoxContainer _details = null!;
    private HBoxContainer _detailActions = null!;
    private List<SaveEntry> _saves = new();
    private string? _selected;

    /// <summary>In-game use: called instead of starting the match directly (e.g. to confirm leaving).</summary>
    public Func<string, string?>? LoadOverride { get; set; }

    public override string Title => "Load game";

    /// <summary>Saves listed here: singleplayer saves. Multiplayer saves are hosted from Multiplayer, Create lobby.</summary>
    protected virtual bool Include(SaveEntry e) => e.Header?.IsMultiplayer != true;

    protected override void Build()
    {
        Body.AddThemeConstantOverride("separation", 0);
        var top = Ui.HBox(UiTokens.S16);
        _filter = new SegmentedControl(new[] { "All", "Manual", "Autosaves" }, 0, 137);
        _filter.CustomMinimumSize = new Vector2(420, UiTokens.InputHeight);
        _filter.SelectionChanged += _ => Fill();
        top.AddChild(_filter);
        top.AddChild(Ui.Spacer());
        _search = Ui.Input("", "Search saves");
        _search.CustomMinimumSize = new Vector2(300, UiTokens.InputHeight);
        _search.SizeFlagsHorizontal = SizeFlags.Fill;
        _search.TextChanged += _ => Fill();
        top.AddChild(_search);
        Body.AddChild(top);
        Body.AddChild(Ui.Gap(0, 28));

        var page = Ui.HBox(UiTokens.S24);
        page.SizeFlagsVertical = SizeFlags.ExpandFill;
        var left = Ui.VBox(0);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _table = new DataTable(new[]
        {
            new DataColumn("Save"), new DataColumn("Map", 214), new DataColumn("Game time", 144), new DataColumn("Saved", 164),
        }, 52);
        _table.RowSelected += key => { _selected = (string)key; ShowDetails(); };
        _table.SizeFlagsVertical = SizeFlags.ExpandFill;
        _table.RowActivated += key => { _selected = (string)key; LoadSelected(); };
        left.AddChild(_table);
        _listState = Ui.VBox(0);
        _listState.SizeFlagsVertical = SizeFlags.ExpandFill;
        left.AddChild(_listState);
        page.AddChild(left);

        var col = Ui.VBox(0);
        var scroll = new ScrollRegion(0);
        _details = scroll.Content;
        col.AddChild(scroll);
        _detailActions = Ui.HBox(UiTokens.S12);
        var actions = Ui.VBox(UiTokens.S16);
        actions.AddChild(Ui.Divider());
        actions.AddChild(_detailActions);
        col.AddChild(actions);
        var panel = DetailsPanel(col);
        panel.CustomMinimumSize = new Vector2(636, 0);
        page.AddChild(panel);
        Body.AddChild(page);

        SetPrimary("Load game", LoadSelected);
        Refresh();
    }

    public override void OnShown()
    {
        if (_table is not null) Refresh();
        base.OnShown();
    }

    /// <summary>Reads the save folder again and keeps the selection when the save still exists.</summary>
    protected void Refresh()
    {
        _saves = (MenuDemo.Active ? MenuDemo.Saves() : SaveManager.List(MatchLauncher.Content)).Where(Include).ToList();
        var auto = _saves.Count(e => e.IsAutosave);
        var segs = _filter.Segments;
        segs[0].Text = $"All  {_saves.Count}";
        segs[1].Text = $"Manual  {_saves.Count - auto}";
        segs[2].Text = $"Autosaves  {auto}";
        Fill();
    }

    private IEnumerable<SaveEntry> Shown()
    {
        var q = _search.Text.Trim();
        return _saves.Where(e => _filter.Selected switch { 1 => !e.IsAutosave, 2 => e.IsAutosave, _ => true })
            .Where(e => q.Length == 0 || e.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.Header is { } h && MenuText.MapShort(MatchLauncher.Content, h.MapId).Contains(q, StringComparison.OrdinalIgnoreCase));
    }

    private void Fill()
    {
        foreach (var c in _listState.GetChildren()) { _listState.RemoveChild(c); c.QueueFree(); }
        var shown = Shown().ToList();
        Control? state = null;
        if (_saves.Count == 0)
            state = MenuParts.EmptyState("save", "No saves yet",
                AppSettings.AutosaveMinutes > 0
                    ? $"Save from the match menu (Esc) at any time. The game also saves on its own every {AppSettings.AutosaveMinutes} min."
                    : "Save from the match menu (Esc) at any time. Autosave is off in Settings, Gameplay.");
        else if (shown.Count == 0)
            state = MenuParts.EmptyState("search", "No save matches", "Clear the search or pick another filter.",
                Ui.Btn("Show all saves", ButtonKind.Secondary, () => { _search.Text = ""; _filter.Selected = 0; Fill(); }));
        _table.Visible = state is null;
        _listState.Visible = state is not null;
        if (state is not null) _listState.AddChild(state);
        _table.SetRows(shown.Select(Row));
        if (shown.All(e => e.Path != _selected)) _selected = shown.FirstOrDefault(e => e.Compatible)?.Path ?? shown.FirstOrDefault()?.Path;
        _table.Selected = _selected;
        ShowDetails();
    }

    private static DataRow Row(SaveEntry e)
    {
        var ok = e.Compatible;
        var h = e.Header;
        var nameCell = Ui.HBox(UiTokens.S12);
        nameCell.AddChild(Ui.Text(e.DisplayName, TextStyle.BodyStrong, ok ? UiTokens.Text : UiTokens.Text3, ellipsis: true));
        if (e.IsAutosave) nameCell.AddChild(Ui.Status("Auto", Tone.Neutral, 24));
        var map = Ui.Text(h is null ? "Unknown" : MenuText.MapShort(MatchLauncher.Content, h.MapId), TextStyle.Secondary, ok ? UiTokens.Text2 : UiTokens.Text3, ellipsis: true);
        Control time, saved;
        if (ok)
        {
            time = Ui.Text(MenuText.GameTime(h!.Tick), TextStyle.NumberSmall, UiTokens.Text2);
            saved = Ui.Text(MenuText.Saved(h.CreatedUtc), TextStyle.Secondary, UiTokens.Text2, ellipsis: true);
        }
        else
        {
            // The reason runs across the game time and saved columns (frame 11 "Cannot load, made with 0.0.0").
            time = new Control { CustomMinimumSize = new Vector2(0, 20), MouseFilter = Control.MouseFilterEnum.Ignore };
            var reason = Ui.Text(ShortError(e), TextStyle.Secondary, UiTokens.DangerLabel, ellipsis: true);
            reason.Tip = new TooltipSpec("Cannot load", e.Error ?? "This save cannot be loaded.");
            reason.SetAnchorsPreset(Control.LayoutPreset.LeftWide);
            reason.OffsetRight = 144 + 16 + 164;
            time.AddChild(reason);
            saved = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        }
        return new DataRow(e.Path, new object[] { nameCell, map, time, saved });
    }

    private static string ShortError(SaveEntry e)
    {
        if (e.Header is null) return "Cannot load, the file is damaged";
        if (e.Header.GameVersion != Simulation.Save.SaveGameSerializer.GameVersion) return $"Cannot load, made with {e.Header.GameVersion}";
        return e.Error?.Contains("map", StringComparison.OrdinalIgnoreCase) == true ? "Cannot load, unknown map" : "Cannot load, different game data";
    }

    private void ShowDetails()
    {
        foreach (var c in _details.GetChildren()) { _details.RemoveChild(c); c.QueueFree(); }
        foreach (var c in _detailActions.GetChildren()) { _detailActions.RemoveChild(c); c.QueueFree(); }
        var e = _saves.FirstOrDefault(s => s.Path == _selected);
        UpdatePrimary("Load game", LoadSelected, e is null ? (_saves.Count == 0 ? "There are no saves yet." : "Pick a save first.") : e.Compatible ? null : ShortError(e) + ".");
        SetFooterNote(e is { Compatible: false } ? ShortError(e) + "." : "");
        _detailActions.GetParent<Control>().Visible = e is not null;
        if (e is null)
        {
            var empty = MenuParts.EmptyState("save", "No save selected", "Pick a save to see its map, population and players.");
            empty.CustomMinimumSize = new Vector2(0, 600);
            _details.AddChild(empty);
            return;
        }
        var content = MatchLauncher.Content;
        var h = e.Header;
        var head = Ui.HBox(UiTokens.S24);
        var preview = new MapPreviewBox();
        preview.Show(h?.MapId);
        head.AddChild(preview);
        var info = Ui.VBox(0);
        info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        info.AddChild(MenuParts.DetailTitle(e.DisplayName));
        info.AddChild(Ui.Gap(0, 8));
        if (e.IsAutosave)
        {
            info.AddChild(Ui.Status("Autosave", Tone.Neutral, 24));
            info.AddChild(Ui.Gap(0, 12));
        }
        if (h is not null)
        {
            var line = MenuText.MapShort(content, h.MapId) + (h.Seed is { } seed ? $", seed {seed}" : "") + $", version {h.GameVersion}";
            info.AddChild(Ui.Text(line, TextStyle.Secondary, UiTokens.Text2, ellipsis: true));
            info.AddChild(Ui.Gap(0, 18));
            var local = MenuText.LocalPlayer(h);
            var kv = new KeyValueList();
            kv.Add("Game time", MenuText.GameTime(h.Tick));
            kv.Add("Saved", MenuText.Saved(h.CreatedUtc, true).Replace("Today ", "Today, ").Replace("Yesterday ", "Yesterday, "));
            kv.Add("Victory", h.VictoryConditionId is null ? "Unknown" : MenuText.Victory(content, h.VictoryConditionId));
            kv.Add("Population", MenuText.Population(content, local));
            kv.Add("Treasury", MenuText.Coins(local?.Treasury));
            info.AddChild(kv);
        }
        head.AddChild(info);
        _details.AddChild(head);
        if (!e.Compatible)
        {
            _details.AddChild(Ui.Gap(0, 16));
            _details.AddChild(Ui.Paragraph(e.Error ?? "This save cannot be loaded.", TextStyle.Secondary, UiTokens.DangerLabel));
        }
        if (h is not null && h.Players.Count > 0)
        {
            _details.AddChild(Ui.Gap(0, 24));
            _details.AddChild(Ui.Divider());
            _details.AddChild(Ui.Gap(0, 20));
            _details.AddChild(Ui.Overline("Players"));
            _details.AddChild(Ui.Gap(0, 8));
            var local = MenuText.LocalPlayer(h);
            foreach (var p in h.Players.OrderBy(p => p.SlotIndex).ThenBy(p => p.Id))
                _details.AddChild(MenuParts.PlayerLine(null, MenuText.PlayerColor(p.Color, p.SlotIndex), p.Name,
                    p.IsAi ? MenuText.AiNote(content, p.AiDifficultyId) : p == local ? "you" : "", height: 36));
        }

        var folder = Ui.Btn("Show in folder", ButtonKind.Ghost, () => ShowInFolder(e.Path), size: ButtonSize.Compact);
        folder.CustomMinimumSize = new Vector2(170, 40);
        _detailActions.AddChild(folder);
        _detailActions.AddChild(Ui.Spacer());
        var delete = Ui.Btn("Delete", ButtonKind.Danger, () => ConfirmDelete(e), size: ButtonSize.Compact);
        delete.CustomMinimumSize = new Vector2(140, 40);
        _detailActions.AddChild(delete);
    }

    private static void ShowInFolder(string path)
    {
        if (MenuDemo.Active) return;
        System.IO.Directory.CreateDirectory(SaveManager.Directory);
        if (System.IO.File.Exists(path)) OS.ShellShowInFileManager(path);
        else OS.ShellOpen(SaveManager.Directory);
    }

    private void ConfirmDelete(SaveEntry e)
    {
        var when = e.Header is { } h ? MenuText.Saved(h.CreatedUtc, true).ToLowerInvariant() : "unknown date";
        var dialog = new ModalDialog("Delete this save?", 560);
        dialog.Body.AddChild(Ui.Paragraph($"\"{e.DisplayName}\" from {when} is removed from your disk. This cannot be undone.", TextStyle.BodyMenu, UiTokens.Text2));
        dialog.SetCancel("Keep it");
        dialog.SetPrimary("Delete save", () =>
        {
            dialog.Close();
            if (MenuDemo.Active) return;
            if (!SaveManager.Delete(e.Path)) SetFooterNote("The save could not be deleted. It may be open in another program.", UiTokens.DangerLabel);
            var index = Shown().ToList().FindIndex(s => s.Path == e.Path);
            Refresh();
            var rest = Shown().ToList();
            _selected = rest.Count == 0 ? null : rest[Math.Clamp(index, 0, rest.Count - 1)].Path;
            _table.Selected = _selected;
            ShowDetails();
        });
        dialog.Open();
    }

    private void LoadSelected()
    {
        var e = _saves.FirstOrDefault(s => s.Path == _selected);
        if (e is not { Compatible: true } || MenuDemo.Active) return;
        var error = LoadOverride is not null ? LoadOverride(e.Path) : MatchLauncher.LoadAndStart(GetTree(), e.Path);
        if (error is not null) ShowStatus(error);
    }
}
