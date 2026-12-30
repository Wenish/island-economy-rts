using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Players table of the match setup and lobby (frames 07, 08, 10): one row per slot that is not closed with
/// number, colour, player, type, team, AI level, ping, status and row menu, then Add AI opponent / Add slot and the
/// spectators. The column header stays put while slots and spectators scroll together (08b).</summary>
public sealed partial class MatchSetupScreen
{
    /// <summary>Client copy of one slot of the <see cref="MatchConfig"/>. Closed slots are hidden in the table.</summary>
    private sealed class SlotModel
    {
        public int Index;
        public SlotKind Kind;
        public string Name = "";
        public int Color;
        public int Team;
        public int Difficulty;
    }

    private readonly List<SlotModel> _slots = [];

    private PanelContainer _playersPanel = null!;
    private KitLabel _playersNote = null!;
    private ScrollRegion _slotScroll = null!;
    /// <summary>Singleplayer: "Add AI opponent" stays put under the scrolling list. The lobby keeps "Add slot" in it.</summary>
    private VBoxContainer? _addHolder;
    private HBoxContainer _tableHeader = null!;
    private readonly Dictionary<int, KitLabel> _pingLabels = [];
    private string _tableSignature = "";

    // Column widths (frame 08, row 908 wide): number, colour, player (flexible), type, team, AI, ping, status, menu.
    private const int ColNumber = 48, ColColor = 68, ColPlayer = 220, ColType = 132, ColTeam = 92, ColAi = 150, ColPing = 60, ColStatus = 88, ColMenu = 32;
    private const int RowHeight = 48;
    /// <summary>The singleplayer list grows to 5 rows while there is room and always keeps 2 (1280 x 720).</summary>
    private const int VisibleRowsSingleplayer = 5, MinRowsSingleplayer = 2;

    private int DefaultDifficulty => Math.Max(0, _difficulties.FindIndex(d => d.Id == Content.Balance.DefaultAiDifficultyId));

    /// <summary>Slot 2 gets the first captain (slot 1 is usually the human player).</summary>
    private static string AiName(int index) => AiNames[(index + AiNames.Length - 1) % AiNames.Length];

    /// <summary>Gives a cut-with-dots label its natural width up to <paramref name="max"/> so text after it stays
    /// close ("Jonas  you") instead of being pushed to the far end.</summary>
    private static KitLabel Natural(KitLabel label, TextStyle style, float max)
    {
        var (font, size) = UiFonts.Of(style);
        var w = font.GetStringSize(label.Text, HorizontalAlignment.Left, -1, size).X + 2;
        label.CustomMinimumSize = new Vector2(Math.Min(w, max), 0);
        label.SizeFlagsHorizontal = SizeFlags.Fill;
        return label;
    }

    private int SlotCountForMap() => GeneratedMode is null ? Math.Max(2, EmbeddedMap.StartPositions.Count) : ProceduralMaps.IslesMaxPlayers;

    private int ActivePlayers => _slots.Count(s => s.Kind is SlotKind.Human or SlotKind.Ai);

    /// <summary>Default slots: you plus one AI opponent (singleplayer), or two open player slots (lobby).</summary>
    private void InitSlots()
    {
        _slots.Clear();
        ResizeSlots(ProceduralMaps.IslesMaxPlayers);
        _slots[0].Kind = SlotKind.Human;
        _slots[0].Name = AppSettings.EffectivePlayerName(SteamManager.PersonaName);
        _slots[1].Kind = IsLobbyMode ? SlotKind.Human : SlotKind.Ai;
    }

    /// <summary>Keeps the slot list at <paramref name="count"/> entries; settings of kept slots survive a map change.</summary>
    private void ResizeSlots(int count)
    {
        while (_slots.Count > count) _slots.RemoveAt(_slots.Count - 1);
        while (_slots.Count < count)
        {
            var i = _slots.Count;
            _slots.Add(new SlotModel { Index = i, Kind = SlotKind.Closed, Name = AiName(i), Color = i % Colors.Length, Team = i + 1, Difficulty = DefaultDifficulty });
        }
    }

    /// <summary>First free colour, preferring the slot's own default.</summary>
    private int FreeColor(SlotModel slot)
    {
        bool Used(int c) => _slots.Any(s => s != slot && s.Kind != SlotKind.Closed && s.Color == c);
        if (!Used(slot.Index % Colors.Length)) return slot.Index % Colors.Length;
        for (var c = 0; c < Colors.Length; c++) if (!Used(c)) return c;
        return slot.Color;
    }

    private void AddSlot()
    {
        if (_slots.FirstOrDefault(s => s.Kind == SlotKind.Closed) is not { } slot) return;
        slot.Kind = IsLobbyMode ? SlotKind.Human : SlotKind.Ai;
        slot.Color = FreeColor(slot);
        slot.Name = AiName(slot.Index);
        slot.Team = slot.Index + 1;
        slot.Difficulty = DefaultDifficulty;
        SlotsChanged();
        ShowRow(slot);
    }

    /// <summary>Scrolls the row of <paramref name="slot"/> into view once the new rows are laid out.</summary>
    private void ShowRow(SlotModel slot)
    {
        if (!IsInsideTree()) return;
        var row = _slots.Where(s => s.Kind != SlotKind.Closed).TakeWhile(s => s != slot).Count();
        GetTree().Connect(SceneTree.SignalName.ProcessFrame, Callable.From(() =>
        {
            if (IsInstanceValid(_slotScroll) && row < _slotScroll.Content.GetChildCount())
                _slotScroll.EnsureControlVisible(_slotScroll.Content.GetChild<Control>(row));
        }), (uint)ConnectFlags.OneShot);
    }

    private void RemoveSlot(SlotModel slot)
    {
        slot.Kind = SlotKind.Closed;
        SlotsChanged();
    }

    /// <summary>Dev screenshots: adds or removes opponents until <paramref name="count"/> players are in the table.</summary>
    internal void DemoPlayers(int count)
    {
        while (ActivePlayers > count) RemoveSlot(_slots.Last(s => s.Kind != SlotKind.Closed));
        while (ActivePlayers < Math.Min(count, _slots.Count)) AddSlot();
    }

    private void SlotsChanged()
    {
        RebuildPlayers();
        Validate();
    }

    // ---- Panel ---------------------------------------------------------------------------------------------

    private void BuildPlayers()
    {
        _playersPanel = TitledPanel("Players", out var content, out _playersNote, 0);
        // Frame 08 spacing: the table header sits close under the title so the spectators row fits at 1080.
        content.AddChild(Ui.Gap(0, 4));
        _tableHeader = Ui.HBox(0);
        _tableHeader.CustomMinimumSize = new Vector2(0, 32);
        content.AddChild(_tableHeader);
        content.AddChild(Ui.Divider());
        content.AddChild(Ui.Gap(0, 6));
        _slotScroll = new ScrollRegion(4);
        content.AddChild(_slotScroll);
        if (!IsLobbyMode)
        {
            _addHolder = Ui.VBox(0);
            content.AddChild(_addHolder);
        }
        BuildHeader();
    }

    private void BuildHeader()
    {
        foreach (var c in _tableHeader.GetChildren()) c.QueueFree();
        KitLabel H(string text) => Ui.Overline(text);
        var hash = H("#");
        hash.VerticalAlignment = VerticalAlignment.Center;
        _tableHeader.AddChild(Cell(ColNumber, Ui.Pad(hash, 16, 0, 0, 0)));
        _tableHeader.AddChild(Cell(ColColor, new Control()));
        _tableHeader.AddChild(Cell(ColPlayer, H("Player"), expand: true));
        _tableHeader.AddChild(Cell(ColType, H("Type")));
        _tableHeader.AddChild(Cell(ColTeam, H("Team")));
        var ai = Ui.HBox(8, H("AI"), new InfoDot(DifficultyTip()) { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        _tableHeader.AddChild(Cell(ColAi, ai));
        if (IsLobbyMode)
        {
            _tableHeader.AddChild(Cell(ColPing, H("Ping")));
            _tableHeader.AddChild(Cell(ColStatus, H("Status")));
        }
        else _tableHeader.AddChild(Cell(ColPing + ColStatus, new Control()));
        _tableHeader.AddChild(Cell(ColMenu + 8, new Control()));
    }

    /// <summary>Fixed-width table cell (keeps the columns aligned when a cell is empty).</summary>
    private static HBoxContainer Cell(int width, Control? child, bool expand = false)
    {
        var cell = Ui.HBox(0);
        cell.CustomMinimumSize = new Vector2(expand ? 120 : width, 0);
        if (expand) cell.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        if (child is not null)
        {
            child.SizeFlagsVertical = child is Label ? SizeFlags.Fill : SizeFlags.ShrinkCenter;
            if (child is Label l) l.VerticalAlignment = VerticalAlignment.Center;
            if (expand) child.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            cell.AddChild(child);
        }
        // Gap between the flexible player column and Type (frame 08: 220 + 28).
        if (expand) cell.AddChild(Ui.Gap(28));
        return cell;
    }

    /// <summary>Everything that changes the table structure; pings update in place.</summary>
    private string TableSignature()
    {
        var parts = new List<string> { $"{_settingsLocked}|{LobbyOpen}|{MyMemberId}|{HostMemberId}|{_slots.Count}" };
        foreach (var s in _slots)
        {
            var o = Occupant(s.Index);
            parts.Add($"{s.Index}:{s.Kind}:{s.Color}:{s.Team}:{s.Difficulty}:{(_settingsLocked ? s.Name : "")}:{o?.MemberId}:{o?.Name}:{o?.IsReady}");
        }
        foreach (var m in Members.Where(m => m.SlotIndex < 0)) parts.Add($"spec {m.MemberId}:{m.Name}");
        return string.Join(";", parts);
    }

    /// <summary>Rebuilds the rows when the structure changed, otherwise only refreshes pings.</summary>
    private void RefreshPlayers()
    {
        if (TableSignature() != _tableSignature) RebuildPlayers();
        else RefreshPings();
    }

    private void RebuildPlayers()
    {
        if (!_built) return;
        _tableSignature = TableSignature();
        _slotScroll.Clear();
        _pingLabels.Clear();
        var rows = 0;
        foreach (var s in _slots)
        {
            if (s.Kind == SlotKind.Closed) continue;
            _slotScroll.Content.AddChild(SlotRow(s));
            rows++;
        }
        var canEdit = !_settingsLocked && (IsHost || !IsLobbyMode);
        if (canEdit)
        {
            var label = IsLobbyMode ? "Add slot" : "Add AI opponent";
            var free = _slots.Any(s => s.Kind == SlotKind.Closed);
            var add = Ui.Btn(label, ButtonKind.Ghost, AddSlot, icon: "plus", size: ButtonSize.Compact,
                disabledReason: free ? null : $"This map has {_slots.Count} start positions.");
            add.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            add.CustomMinimumSize = new Vector2(IsLobbyMode ? 140 : 200, UiTokens.ButtonHeightCompact);
            if (_addHolder is not null)
            {
                foreach (var c in _addHolder.GetChildren()) { _addHolder.RemoveChild(c); c.QueueFree(); }
                _addHolder.AddChild(Ui.Pad(add, 0, 6, 0, 2));
            }
            else _slotScroll.Content.AddChild(Ui.Pad(add, 0, 2, 0, 2));
        }
        if (IsLobbyMode && (LobbyOpen || DemoActive)) AddSpectators();
        if (!IsLobbyMode)
        {
            var min = Math.Min(rows, MinRowsSingleplayer);
            _slotScroll.CustomMinimumSize = new Vector2(0, min * (RowHeight + 4) - 4);
            _setupColumn!.ExtraWanted = (Math.Min(rows, VisibleRowsSingleplayer) - min) * (RowHeight + 4);
        }
        else _slotScroll.CustomMinimumSize = new Vector2(0, 2 * (RowHeight + 4));
        RefreshPlayersNote();
        RefreshPings();
        RefreshMarks();
    }

    private void RefreshPlayersNote()
    {
        if (_playersNote is null) return;
        var total = _slots.Count;
        _playersNote.Text = IsLobbyMode
            ? $"{_slots.Count(s => s.Kind != SlotKind.Closed)} of {total} slots used by this map size"
            : $"{ActivePlayers} of {total} start positions";
    }

    private void RefreshPings()
    {
        var members = Members;
        var myRtt = Me?.RttMs ?? 0;
        foreach (var (memberId, label) in _pingLabels)
        {
            if (!IsInstanceValid(label)) continue;
            var m = members.FirstOrDefault(x => x.MemberId == memberId);
            // Guests see their own round trip on the host's row (the host measures everyone else).
            var ms = IsGuest && memberId == HostMemberId ? myRtt : m?.RttMs ?? 0;
            label.Text = ms > 0 ? $"{ms} ms" : "";
            Ui.Tint(label, UiTokens.Ping(ms));
        }
    }

    // ---- Rows ------------------------------------------------------------------------------------------------

    private Control SlotRow(SlotModel s)
    {
        var occupant = IsLobbyMode && s.Kind == SlotKind.Human ? Occupant(s.Index) : null;
        var mine = IsLobbyMode ? occupant is not null && occupant.MemberId == MyMemberId : s.Index == 0;
        var canEdit = !_settingsLocked && (IsHost || !IsLobbyMode);
        var free = IsLobbyMode && s.Kind == SlotKind.Human && occupant is null;

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(0, RowHeight) };
        panel.AddThemeStyleboxOverride("panel", mine ? UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusInput) : UiStyles.Empty());
        var row = Ui.HBox(0);
        panel.AddChild(row);

        // Number
        var number = Ui.Text((s.Index + 1).ToString(CultureInfo.InvariantCulture), TextStyle.Secondary, UiTokens.Text3);
        row.AddChild(Cell(ColNumber, Ui.Pad(number, 16, 0, 0, 0)));

        // Colour: the host edits every colour of a new match, a guest only its own (DD-085). Open slots show grey.
        var picker = new SwatchPicker(() => ColorChoices(s)) { Color = free ? UiTokens.Hex("3A4A52") : ColorOf(s.Color) };
        picker.Editable = !free && (IsLobbyMode ? !IsSaveLobby && (IsGuest ? mine : canEdit) : true);
        picker.Picked += c => ColorPicked(s, c);
        if (mine) _myPicker = picker;
        row.AddChild(Cell(ColColor, picker));

        // Player
        Control player;
        if (!IsLobbyMode && s.Index == 0 || s.Kind == SlotKind.Ai && canEdit)
        {
            var edit = Ui.Input(s.Name, s.Kind == SlotKind.Ai ? "Captain name" : "Your name", 24);
            edit.CustomMinimumSize = new Vector2(120, 36);
            edit.TextChanged += t => { s.Name = t; Validate(); };
            player = edit;
        }
        else if (s.Kind == SlotKind.Ai) player = Ui.Text(s.Name, TextStyle.BodyStrong, UiTokens.Text, ellipsis: true);
        else if (occupant is not null)
        {
            var box = Ui.HBox(10);
            var name = Natural(Ui.Text(occupant.Name, TextStyle.BodyStrong, UiTokens.Text, ellipsis: true), TextStyle.BodyStrong, 170);
            box.AddChild(name);
            var tag = mine ? "you" : occupant.MemberId == HostMemberId ? "host" : "";
            if (tag.Length > 0) box.AddChild(Ui.Text(tag, TextStyle.Small, UiTokens.Text3));
            player = box;
        }
        else
        {
            var text = IsSaveLobby && _configNames.TryGetValue(s.Index, out var saved) ? $"Free, was {saved}"
                : IsHost ? "Open, first to join gets it" : "Open slot";
            player = Ui.Text(text, TextStyle.BodyStrong, UiTokens.Text3, ellipsis: true);
        }
        row.AddChild(Cell(ColPlayer, player, expand: true));

        // Type
        Control type;
        if (!IsLobbyMode) type = Ui.Text(s.Index == 0 ? "You" : "AI", TextStyle.Secondary, UiTokens.Text2);
        else if (canEdit && occupant is null)
        {
            var dd = new Dropdown(["Open", "AI"], s.Kind == SlotKind.Ai ? 1 : 0) { CustomMinimumSize = new Vector2(116, 36) };
            dd.TooltipText = "Open slots are for players who join. AI slots are played by the computer.";
            dd.ItemSelected += i =>
            {
                s.Kind = i == 1 ? SlotKind.Ai : SlotKind.Human;
                SlotsChanged();
            };
            type = dd;
        }
        else type = Ui.Text(s.Kind == SlotKind.Ai ? "AI" : occupant is null ? "Open" : "Human", TextStyle.Secondary, UiTokens.Text2);
        row.AddChild(Cell(ColType, type));

        // Team
        Control team;
        if (canEdit)
        {
            var dd = new Dropdown(Enumerable.Range(1, ProceduralMaps.IslesMaxPlayers).Select(t => t.ToString(CultureInfo.InvariantCulture)),
                s.Team - 1) { CustomMinimumSize = new Vector2(76, 36) };
            dd.TooltipText = TeamTip.PlainText;
            dd.ItemSelected += i => { s.Team = i + 1; Validate(); };
            team = dd;
        }
        else team = Ui.Text(s.Team.ToString(CultureInfo.InvariantCulture), TextStyle.Secondary, UiTokens.Text2);
        row.AddChild(Cell(ColTeam, team));

        // AI level (DD-133); a level that is not implemented stays listed, disabled, "Later".
        Control? ai = null;
        if (s.Kind == SlotKind.Ai)
        {
            var level = _difficulties[Math.Clamp(s.Difficulty, 0, _difficulties.Count - 1)];
            if (canEdit)
            {
                var dd = new Dropdown(_difficulties.Select(d => new DropdownItem(ShortDifficulty(d.Name), d.Implemented ? null : "Later", !d.Implemented)),
                    s.Difficulty) { CustomMinimumSize = new Vector2(138, 36), TooltipText = DifficultyText(level) };
                dd.ItemSelected += i => { s.Difficulty = i; dd.TooltipText = DifficultyText(_difficulties[i]); Validate(); };
                ai = dd;
            }
            else
            {
                ai = Ui.Text(ShortDifficulty(level.Name), TextStyle.Secondary, UiTokens.Text2);
                ai.TooltipText = DifficultyText(level);
                ai.MouseFilter = MouseFilterEnum.Pass;
            }
        }
        row.AddChild(Cell(ColAi, ai));

        // Ping and status
        if (IsLobbyMode)
        {
            Control? ping = null;
            if (occupant is not null && !mine && (IsGuest || occupant.MemberId != HostMemberId))
            {
                var l = Ui.Text("", TextStyle.Secondary, UiTokens.Success);
                _pingLabels[occupant.MemberId] = l;
                ping = l;
            }
            row.AddChild(Cell(ColPing, ping));
            Control? status = null;
            if (occupant is not null)
            {
                status = occupant.MemberId == HostMemberId ? Ui.Status("Host", Tone.Neutral, 24)
                    : occupant.IsReady ? Ui.Status("Ready", Tone.Success, 24) : Ui.Status("Not ready", Tone.Warning, 24);
            }
            // Frame 10: open slots offer Take to spectators and to seated guests (switches the slot).
            else if (free && (LobbyOpen || DemoActive) && (Me is { SlotIndex: < 0 } || (!IsHost && Me is not null)))
            {
                var take = Ui.Btn("Take", ButtonKind.Secondary, () => SeatPressed(s.Index), size: ButtonSize.Compact,
                    tip: TooltipSpec.Label($"Play in slot {s.Index + 1}"));
                take.CustomMinimumSize = new Vector2(80, 32);
                status = take;
            }
            row.AddChild(Cell(ColStatus, status));
        }
        else row.AddChild(Cell(ColPing + ColStatus, null));

        // Row menu
        var actions = RowActions(s, occupant);
        row.AddChild(Cell(ColMenu + 8, actions is null ? null : MenuParts.RowMenu("More actions", actions)));
        return panel;
    }

    private static string DifficultyText(IslandEconomyRTS.Simulation.AiDifficultyChoice d) =>
        string.IsNullOrEmpty(d.Note ?? d.Description) ? "" : new TooltipSpec(ShortDifficulty(d.Name), d.Note ?? d.Description).PlainText;

    private TooltipSpec DifficultyTip() => new("AI difficulty",
        string.Join("\n", _difficulties.Where(d => d.Implemented && d.Description.Length > 0).Select(d => $"{ShortDifficulty(d.Name)}: {d.Description}")),
        "Default: " + ShortDifficulty(_difficulties[DefaultDifficulty].Name));

    private static string ShortDifficulty(string name)
    {
        var cut = name.IndexOf(" (", StringComparison.Ordinal);
        return cut > 0 ? name[..cut] : name;
    }

    /// <summary>Row menu entries: Move to spectators and Kick for guests (host only), Remove for AI and open slots.
    /// Spectator rows get theirs from <see cref="SpectatorActions"/>.</summary>
    private Func<IReadOnlyList<MenuParts.MenuAction>>? RowActions(SlotModel s, LobbyMemberEntry? occupant)
    {
        if (!IsLobbyMode)
        {
            if (s.Index == 0) return null;
            return () => [new MenuParts.MenuAction("Remove opponent", () => RemoveSlot(s))];
        }
        if (!IsHost) return null;
        if (occupant is not null)
        {
            if (occupant.MemberId == HostMemberId) return null;
            var id = occupant.MemberId;
            var name = occupant.Name;
            return () =>
            [
                new MenuParts.MenuAction("Move to spectators", () => { _host?.MoveToSpectators(id); RefreshLobby(); }),
                new MenuParts.MenuAction($"Kick {name}", () => { _host?.KickMember(id); RefreshLobby(); }, Danger: true),
            ];
        }
        if (_settingsLocked) return null;
        return () => [new MenuParts.MenuAction("Remove slot", () => RemoveSlot(s))];
    }

    /// <summary>Colour list for a row: colours of other slots that are not closed are taken and show who has them.</summary>
    private IReadOnlyList<SwatchPicker.Choice> ColorChoices(SlotModel slot)
    {
        var list = new List<SwatchPicker.Choice>();
        for (var c = 0; c < Colors.Length; c++)
        {
            var owner = _slots.FirstOrDefault(s => s != slot && s.Kind != SlotKind.Closed && s.Color == c);
            list.Add(new SwatchPicker.Choice(ColorName(c), ColorOf(c), owner is null ? null : SlotDisplayName(owner)));
        }
        return list;
    }

    /// <summary>Name of a slot for lists and summaries: player, AI captain or "Open slot 5".</summary>
    private string SlotDisplayName(SlotModel s)
    {
        if (s.Kind == SlotKind.Ai) return s.Name.Trim().Length > 0 ? s.Name.Trim() : AiName(s.Index);
        if (!IsLobbyMode) return s.Name.Trim().Length > 0 ? s.Name.Trim() : "You";
        return Occupant(s.Index)?.Name ?? $"Open slot {s.Index + 1}";
    }

    private SwatchPicker? _myPicker;

    private void ColorPicked(SlotModel slot, int color)
    {
        if (IsGuest)
        {
            if (_guest is not null && IsMySlot(slot.Index) && _guest.SetColor(color)) _appliedJson = null; // the next lobby state resyncs, also after a refusal
            return;
        }
        slot.Color = color;
        RebuildPlayers();
        Validate();
    }

    // ---- Spectators ----------------------------------------------------------------------------------------

    /// <summary>Spectators under the slots (frame 08): overline in the number and colour columns, one row per
    /// spectator with ping and row menu. Seated players get "Watch as spectator" on the first line.</summary>
    private void AddSpectators()
    {
        var spectators = Members.Where(m => m.SlotIndex < 0).OrderBy(m => m.MemberId).ToList();
        var box = Ui.VBox(4);
        box.AddChild(Ui.Gap(0, 2));
        box.AddChild(Ui.Divider());
        box.AddChild(Ui.Gap(0, 4));
        var count = Math.Max(1, spectators.Count);
        for (var i = 0; i < count; i++)
        {
            var m = i < spectators.Count ? spectators[i] : null;
            var row = Ui.HBox(UiTokens.S12);
            row.CustomMinimumSize = new Vector2(0, 44);
            var lead = Ui.Overline(i == 0 ? "Spectators" : "");
            lead.VerticalAlignment = VerticalAlignment.Center;
            lead.CustomMinimumSize = new Vector2(ColNumber + ColColor - 16 - UiTokens.S12, 0);
            row.AddChild(Ui.Pad(lead, 16, 0, 0, 0));
            if (m is null)
            {
                row.AddChild(Ui.Text("Nobody is watching.", TextStyle.Secondary, UiTokens.Text3));
            }
            else
            {
                row.AddChild(Natural(Ui.Text(m.Name, TextStyle.BodyStrong, UiTokens.Text, ellipsis: true), TextStyle.BodyStrong, 200));
                if (m.MemberId == MyMemberId) row.AddChild(Ui.Text("you", TextStyle.Small, UiTokens.Text3));
                else
                {
                    var ping = Ui.Text("", TextStyle.Secondary, UiTokens.Success);
                    _pingLabels[m.MemberId] = ping;
                    row.AddChild(ping);
                }
            }
            row.AddChild(Ui.Spacer());
            // Guests only: the host needs a slot to start, so the button would be a dead end for them.
            if (i == 0 && !IsHost && Me is { SlotIndex: >= 0 } seated)
            {
                var watch = Ui.Btn("Watch as spectator", ButtonKind.Secondary, () => SeatPressed(seated.SlotIndex), size: ButtonSize.Compact,
                    tip: new TooltipSpec("Watch as spectator", "Free your slot and follow the match without playing.",
                        "Take an open slot again to play."));
                watch.CustomMinimumSize = new Vector2(180, 32);
                watch.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(watch);
            }
            if (m is not null && m.MemberId == MyMemberId
                && _slots.FirstOrDefault(s => s.Kind == SlotKind.Human && Occupant(s.Index) is null) is { } open)
            {
                var take = Ui.Btn($"Take slot {open.Index + 1}", ButtonKind.Secondary, () => SeatPressed(open.Index), size: ButtonSize.Compact);
                take.CustomMinimumSize = new Vector2(140, 32);
                take.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(take);
            }
            if (m is not null && IsHost && m.MemberId != HostMemberId)
            {
                var id = m.MemberId;
                var who = m.Name;
                row.AddChild(MenuParts.RowMenu("More actions", () => SpectatorActions(id, who)));
            }
            else row.AddChild(Ui.Gap(ColMenu));
            row.AddChild(Ui.Gap(8 - UiTokens.S12 + 8));
            box.AddChild(row);
        }
        _slotScroll.Content.AddChild(box);
    }

    /// <summary>Host row menu of a spectator: "Seat in slot N" for every open player slot (read when the menu opens),
    /// then Kick.</summary>
    private IReadOnlyList<MenuParts.MenuAction> SpectatorActions(int memberId, string name)
    {
        var actions = new List<MenuParts.MenuAction>();
        foreach (var open in _slots.Where(s => s.Kind == SlotKind.Human && Occupant(s.Index) is null))
        {
            var index = open.Index;
            actions.Add(new MenuParts.MenuAction($"Seat in slot {index + 1}", () =>
            {
                if (_host?.SeatMember(memberId, index) is { } error) ShowStatus(error);
                RefreshLobby();
            }));
        }
        if (actions.Count == 0)
            actions.Add(new MenuParts.MenuAction("Seat in a slot", () => { }, DisabledReason: "Every player slot is taken. Open a slot or move a player to the spectators first."));
        actions.Add(new MenuParts.MenuAction($"Kick {name}", () => { _host?.KickMember(memberId); RefreshLobby(); }, Danger: true));
        return actions;
    }
}
