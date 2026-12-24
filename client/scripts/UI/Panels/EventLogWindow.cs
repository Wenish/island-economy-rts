using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Topic tab of the Events log (O01).</summary>
public enum EventTopic
{
    Economy,
    Military,
    Diplomacy,
    Other,
}

/// <summary>One line of "How to fix it". <paramref name="Action"/> names the button when this fix is the primary
/// ("Go to Sheep Farm"), <paramref name="Run"/> performs it (jump, open a window, start building).</summary>
public sealed record EventFix(string Title, string? Detail = null, string? Action = null, Action? Run = null);

/// <summary>One label and value row in the detail pane ("In store", "4 t").</summary>
public sealed record EventFact(string Label, string Value, Color? Color = null);

/// <summary>The problems behind one report. Reports with the same title merge (three houses on fire), each building,
/// ship or settlement in it is its own problem. The report is solved when none is left.</summary>
public sealed class OpenProblems
{
    private readonly List<(int Subject, Func<bool> Solved, Vector3? Location)> _open = new();

    public int Count => _open.Count;

    /// <summary>Place of the newest problem that is still open.</summary>
    public Vector3? Location => _open.Count > 0 ? _open[^1].Location : null;

    /// <summary>Adds a problem. A new report about the same <paramref name="subject"/> replaces the old one.</summary>
    public void Add(int subject, Func<bool> solved, Vector3? location)
    {
        _open.RemoveAll(p => p.Subject == subject);
        _open.Add((subject, solved, location));
    }

    /// <summary>Drops solved problems. True if there were any.</summary>
    public bool Update() => _open.RemoveAll(p => IsSolved(p.Solved)) > 0;

    private static bool IsSolved(Func<bool> rule)
    {
        try { return rule(); }
        catch (Exception) { return true; }
    }
}

/// <summary>DD-064 and O01: messages of the match (presentation only, not saved), newest first, at most
/// <see cref="Capacity"/>. Entries with a resolve rule need attention until the rule says the problem is gone. The
/// badge counts those (<see cref="Unread"/>). Kinds can be muted: they stay in the log but raise no notification
/// and do not count.</summary>
public sealed class EventLog
{
    public const int Capacity = 100;
    private const long MergeSeconds = 60;

    public sealed class Entry
    {
        public required long GameSeconds;
        /// <summary>Title, a plain sentence ("Isla Verde runs out of Cloth").</summary>
        public required string Text;
        public required Color Color;
        public Vector3? Location;
        public int Count = 1;
        /// <summary>Second line of the row ("Isla Verde, 4 t left, about 20 min").</summary>
        public string? Detail;
        /// <summary>Mute key ("goods:cloth", "fire"). Empty = cannot be muted.</summary>
        public string Kind = "";
        /// <summary>Words for the mute button ("Cloth warnings").</summary>
        public string? KindLabel;
        public NotificationPriority Priority = NotificationPriority.Info;
        public EventTopic Topic = EventTopic.Other;
        /// <summary>UI icon of the row.</summary>
        public string Icon = "info";
        /// <summary>Goods icon shown large in the detail pane.</summary>
        public string? GoodsIcon;
        /// <summary>Why it matters, one or two sentences.</summary>
        public string? Explanation;
        public string? FactsTitle;
        /// <summary>Live facts, read again on every refresh.</summary>
        public Func<IReadOnlyList<EventFact>>? Facts;
        public IReadOnlyList<EventFix> Fixes = [];
        /// <summary>Jump text of the row button ("Go to Weaver", "Review", "Show on map").</summary>
        public string? Link;
        /// <summary>Row jump that is not a camera move (open a window). Null = jump to <see cref="Location"/>.</summary>
        public Action? LinkAction;
        /// <summary>Place for the secondary "Go to Isla Verde" button.</summary>
        public string? PlaceName;
        public Vector3? PlaceLocation;
        /// <summary>Null = information only. Otherwise the entry needs attention until this returns true, for merged
        /// entries until the rules of all <see cref="Open"/> problems did.</summary>
        public Func<bool>? ResolvedRule;
        /// <summary>Entity the rule is about (building, ship, route, player), 0 = none.</summary>
        public int Subject;
        /// <summary>Unsolved problems of this entry, filled by <see cref="EventLog.Add(Entry)"/>.</summary>
        public readonly OpenProblems Open = new();
        public bool Resolved;
        public long Sequence;

        public bool Actionable => ResolvedRule is not null;
        public bool NeedsAttention => ResolvedRule is not null && !Resolved;
        public bool HasJump => LinkAction is not null || Location is not null;
    }

    private readonly List<Entry> _entries = new();
    private readonly HashSet<string> _muted = new(StringComparer.Ordinal);
    private long _sequence;

    /// <summary>Newest first.</summary>
    public IReadOnlyList<Entry> Entries => _entries;

    /// <summary>Changes whenever an entry is added, merged, resolved or a kind is muted.</summary>
    public int Version { get; private set; }

    /// <summary>Events badge: entries that still need attention and are not muted.</summary>
    public int Unread
    {
        get
        {
            Update();
            var n = 0;
            foreach (var e in _entries)
                if (e.NeedsAttention && !IsMuted(e.Kind)) n++;
            return n;
        }
    }

    /// <summary>Legacy simple entry (information only).</summary>
    public void Add(long gameSeconds, string text, Color color, Vector3? location) =>
        Add(new Entry { GameSeconds = gameSeconds, Text = text, Color = color, Location = location });

    /// <summary>Adds <paramref name="entry"/>. A repeat of the newest entry (same title and kind) within a minute
    /// merges into it and counts up.</summary>
    public Entry Add(Entry entry)
    {
        Version++;
        if (_entries.Count > 0 && _entries[0] is { } top && top.Text == entry.Text && top.Kind == entry.Kind
            && entry.GameSeconds - top.GameSeconds <= MergeSeconds)
        {
            top.Count++;
            top.GameSeconds = entry.GameSeconds;
            top.Location = entry.Location ?? top.Location;
            top.Detail = entry.Detail ?? top.Detail;
            if (entry.ResolvedRule is not null)
            {
                top.ResolvedRule = entry.ResolvedRule;
                top.Open.Add(entry.Subject, entry.ResolvedRule, entry.Location);
                top.Resolved = false;
            }
            return top;
        }
        if (entry.ResolvedRule is not null) entry.Open.Add(entry.Subject, entry.ResolvedRule, entry.Location);
        entry.Sequence = ++_sequence;
        _entries.Insert(0, entry);
        if (_entries.Count > Capacity) _entries.RemoveAt(_entries.Count - 1);
        return entry;
    }

    /// <summary>Checks the resolve rules. A resolved entry stays resolved.</summary>
    public void Update()
    {
        foreach (var e in _entries)
        {
            if (e.ResolvedRule is null || e.Resolved) continue;
            if (!e.Open.Update()) continue;
            if (e.Open.Count == 0) e.Resolved = true;
            else e.Location = e.Open.Location ?? e.Location; // jump to a building that still needs help
            Version++;
        }
    }

    public bool IsMuted(string kind) => kind.Length > 0 && _muted.Contains(kind);

    public void SetMuted(string kind, bool muted)
    {
        if (kind.Length == 0) return;
        if (muted ? _muted.Add(kind) : _muted.Remove(kind)) Version++;
    }

    /// <summary>Kept for older callers. The badge counts unresolved entries, so opening the log clears nothing.</summary>
    public void MarkRead() { }
}

/// <summary>O01 Events log: 1440 x 800 window. Left: priority chips, Show resolved, the rows that need attention
/// first, then earlier events. Right: detail of the selected event with live facts, a fix list, the fix as brass
/// primary, a jump to the place and Mute for its kind. Topic tabs in the header. Every row with a place has a jump.
/// Enter runs the primary, arrow keys move the selection.</summary>
public sealed partial class EventLogWindow : UiWindow
{
    public EventLog Log { get; set; } = null!;

    private WindowFrame _frame = null!;

    protected override string? Hotkey => "N";

    protected override KitButton? EnterButton => _primary;
    private ScrollRegion _list = null!;
    private readonly Dictionary<NotificationPriority, KitButton> _chips = new();
    private CheckBox _showResolved = null!;
    private VBoxContainer _detail = null!;
    private VBoxContainer _facts = null!;
    private KitLabel _factsTitle = null!;
    private Control _detailBody = null!;
    private KitLabel _detailEmpty = null!;
    private EventLog.Entry? _selected;
    private readonly List<(EventLog.Entry Entry, PanelContainer Row)> _rows = new();
    private int _shownVersion = -1;
    private int _detailVersion = -1;
    private EventLog.Entry? _detailEntry;
    private KitButton? _primary;
    private KitButton? _placeButton;
    private EventTopic? _topic;

    protected override void Build()
    {
        _frame = Frame;
        _frame.AddTabs("All", "Economy", "Military", "Diplomacy");
        _frame.Tabs.TabChanged += i =>
        {
            _topic = i switch { 1 => EventTopic.Economy, 2 => EventTopic.Military, 3 => EventTopic.Diplomacy, _ => null };
            _shownVersion = -1;
            Refresh();
        };
        // The list and the detail meet at a full-height divider and bring their own padding.
        _frame.FlushBody = true;

        var split = Ui.HBox(0);
        split.SizeFlagsVertical = SizeFlags.ExpandFill;
        _frame.SetContent(split);

        var left = Ui.VBox(UiTokens.S16);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        left.SizeFlagsStretchRatio = 1.75f;
        split.AddChild(Ui.Pad(left, UiTokens.WindowPadding, 18, 24, 20));
        ((Control)left.GetParent()).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        ((Control)left.GetParent()).SizeFlagsStretchRatio = 1.75f;

        var filters = Ui.HBox(UiTokens.S8);
        filters.CustomMinimumSize = new Vector2(0, 36);
        var show = Ui.Text("Show", TextStyle.Secondary, UiTokens.Text3);
        show.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        filters.AddChild(show);
        filters.AddChild(Ui.Gap(4));
        foreach (var (p, text, color) in new[]
                 {
                     (NotificationPriority.Urgent, "Urgent", UiTokens.Danger),
                     (NotificationPriority.Warning, "Warnings", UiTokens.Warning),
                     (NotificationPriority.Info, "Info", UiTokens.Focus),
                 })
        {
            var chip = Ui.Chip(text, true);
            chip.CustomMinimumSize = new Vector2(0, 36);
            chip.Icon = Dot(color);
            chip.Tip = TooltipSpec.Label($"Show {text.ToLowerInvariant()}");
            chip.Toggled += _ => { _shownVersion = -1; Refresh(); };
            _chips[p] = chip;
            filters.AddChild(chip);
        }
        filters.AddChild(Ui.Spacer());
        _showResolved = new CheckBox { Text = "Show resolved", FocusMode = FocusModeEnum.None, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _showResolved.AddThemeFontOverride("font", UiFonts.Regular);
        _showResolved.AddThemeFontSizeOverride("font_size", 14);
        _showResolved.AddThemeColorOverride("font_color", UiTokens.Text2);
        _showResolved.TooltipText = "Also list problems that are already solved";
        _showResolved.Toggled += _ => { _shownVersion = -1; Refresh(); };
        filters.AddChild(_showResolved);
        left.AddChild(filters);

        _list = new ScrollRegion(UiTokens.S8);
        left.AddChild(_list);

        var divider = new ColorRect { Color = UiTokens.Line, CustomMinimumSize = new Vector2(1, 0), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        split.AddChild(divider);

        _detail = Ui.VBox(0);
        _detail.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _detail.SizeFlagsVertical = SizeFlags.ExpandFill;
        var detailPad = Ui.Pad(_detail, UiTokens.WindowPadding, 22, UiTokens.WindowPadding, 18);
        detailPad.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        detailPad.SizeFlagsStretchRatio = 1f;
        split.AddChild(detailPad);
        _detailEmpty = Ui.Text("Select an event to see what happened and how to fix it.", TextStyle.Body, UiTokens.Text3);
        _detailEmpty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _facts = Ui.VBox(UiTokens.S8);
        _factsTitle = Ui.Overline("");
        _detailBody = new Control();
    }

    private static ImageTexture Dot(Color color)
    {
        const int size = 8;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var d = new Vector2(x + 0.5f - size / 2f, y + 0.5f - size / 2f).Length();
            var a = Math.Clamp(size / 2f - d + 0.5f, 0, 1);
            image.SetPixel(x, y, new Color(color, a));
        }
        return ImageTexture.CreateFromImage(image);
    }

    public override void Refresh()
    {
        if (Log is null) return;
        Log.Update();
        if (Log.Version != _shownVersion)
        {
            _shownVersion = Log.Version;
            RebuildList();
        }
        if (_selected != _detailEntry || Log.Version != _detailVersion) RebuildDetail();
        else RefreshFacts();
    }

    private bool Passes(EventLog.Entry e) =>
        (_topic is null || e.Topic == _topic) && (!_chips.TryGetValue(e.Priority, out var chip) || chip.ButtonPressed);

    private void RebuildList()
    {
        _list.Clear();
        _rows.Clear();
        var attention = Log.Entries.Where(e => e.NeedsAttention && Passes(e))
            .OrderBy(e => (int)e.Priority).ThenByDescending(e => e.Sequence).ToList();
        var earlier = Log.Entries.Where(e => !e.NeedsAttention && Passes(e) && (!e.Resolved || _showResolved.ButtonPressed)).ToList();

        _list.Content.AddChild(Ui.Overline(attention.Count > 0 ? $"Needs your attention  {attention.Count}" : "Needs your attention"));
        if (attention.Count == 0) _list.Content.AddChild(Empty("Nothing needs your attention right now."));
        foreach (var e in attention) AddRow(e);
        _list.Content.AddChild(Ui.Gap(0, 8));
        _list.Content.AddChild(Ui.Overline("Earlier"));
        if (earlier.Count == 0)
            _list.Content.AddChild(Empty(Log.Entries.Count == 0 ? "No events yet. News from your islands shows up here." : "No events match these filters."));
        foreach (var e in earlier) AddRow(e);

        if (_selected is null || !_rows.Any(r => r.Entry == _selected)) _selected = _rows.Count > 0 ? _rows[0].Entry : null;
        HighlightRows();
    }

    private static Control Empty(string text)
    {
        var l = Ui.Text(text, TextStyle.Secondary, UiTokens.Text3);
        return Ui.Pad(l, 16, 10, 16, 10);
    }

    private void AddRow(EventLog.Entry e)
    {
        var row = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand, CustomMinimumSize = new Vector2(0, UiTokens.RowHeight) };
        var box = Ui.HBox(UiTokens.S16);
        box.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(box);
        var muted = Log.IsMuted(e.Kind);
        var icon = Ui.Icon(e.Resolved ? "check" : e.Icon, 24, e.Resolved || muted ? UiTokens.Text3 : IconColor(e));
        icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        box.AddChild(icon);
        var text = Ui.VBox(1);
        text.MouseFilter = MouseFilterEnum.Ignore;
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        text.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var title = Ui.Text(e.Count > 1 ? $"{e.Text} ({e.Count}x)" : e.Text, TextStyle.Body, e.Resolved || muted ? UiTokens.Text2 : UiTokens.Text, ellipsis: true);
        title.AddThemeFontOverride("font", e.NeedsAttention ? UiFonts.Bold : UiFonts.SemiBold);
        title.MouseFilter = MouseFilterEnum.Pass;
        text.AddChild(title);
        var sub = Ui.Text(SubLine(e), TextStyle.Small, UiTokens.Text3, ellipsis: true);
        sub.MouseFilter = MouseFilterEnum.Pass;
        text.AddChild(sub);
        box.AddChild(text);
        var time = Ui.Text(Clock(e.GameSeconds), TextStyle.Small, UiTokens.Text3);
        time.AddThemeFontOverride("font", UiFonts.RegularTabular);
        time.HorizontalAlignment = HorizontalAlignment.Right;
        time.CustomMinimumSize = new Vector2(70, 0);
        time.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        box.AddChild(time);
        // Wide enough for "Go to Settler Residence", so the button stays clear of the time.
        var jumpSlot = new Control { CustomMinimumSize = new Vector2(210, 0), MouseFilter = MouseFilterEnum.Ignore };
        if (e.HasJump)
        {
            var jump = Ui.Ghost(e.Link ?? "Show on map", () => Jump(e));
            jump.FocusMode = FocusModeEnum.None;
            jump.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterRight, LayoutPresetMode.KeepSize);
            jump.GrowHorizontal = GrowDirection.Begin;
            jumpSlot.AddChild(jump);
            jump.Resized += () => jump.Position = new Vector2(jumpSlot.Size.X - jump.Size.X, (jumpSlot.Size.Y - jump.Size.Y) / 2);
            jumpSlot.Resized += () => jump.Position = new Vector2(jumpSlot.Size.X - jump.Size.X, (jumpSlot.Size.Y - jump.Size.Y) / 2);
        }
        box.AddChild(jumpSlot);
        row.GuiInput += ev =>
        {
            if (ev is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb) return;
            row.AcceptEvent();
            _selected = e;
            HighlightRows();
            if (mb.DoubleClick && e.HasJump) Jump(e);
            Refresh();
        };
        row.MouseEntered += () => { if (_selected != e) row.AddThemeStyleboxOverride("panel", RowStyle(false, true)); };
        row.MouseExited += () => { if (_selected != e) row.AddThemeStyleboxOverride("panel", RowStyle(false, false)); };
        _rows.Add((e, row));
        _list.Content.AddChild(row);
    }

    private static string SubLine(EventLog.Entry e)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(e.Detail)) parts.Add(e.Detail);
        else parts.Add(e.Topic switch { EventTopic.Economy => "Economy", EventTopic.Military => "Military", EventTopic.Diplomacy => "Diplomacy", _ => "Match" });
        if (e.Resolved) parts.Add("solved");
        return string.Join(", ", parts);
    }

    private static Color IconColor(EventLog.Entry e) => e.Priority switch
    {
        NotificationPriority.Urgent => UiTokens.DangerText,
        NotificationPriority.Warning => UiTokens.Warning,
        _ => UiTokens.Focus,
    };

    private static StyleBoxFlat RowStyle(bool selected, bool hover) => selected
        ? UiStyles.Box(UiTokens.Raised, UiTokens.LineStrong, 1, UiTokens.RadiusCard, 16, 0)
        : UiStyles.Box(hover ? UiTokens.Raised : UiTokens.Surface2, null, 0, UiTokens.RadiusCard, 16, 0);

    private void HighlightRows()
    {
        foreach (var (entry, row) in _rows) row.AddThemeStyleboxOverride("panel", RowStyle(entry == _selected, false));
    }

    private void Jump(EventLog.Entry e)
    {
        if (e.LinkAction is { } action) action();
        else if (e.Location is { } at) JumpTo(at);
    }

    // ---------------------------------------------------------------- detail

    private void RebuildDetail()
    {
        _detailEntry = _selected;
        _detailVersion = Log.Version;
        foreach (var c in _detail.GetChildren())
        {
            _detail.RemoveChild(c);
            if (c != _facts && c != _factsTitle && c != _detailEmpty) c.QueueFree();
        }
        foreach (var c in _facts.GetChildren()) { _facts.RemoveChild(c); c.QueueFree(); }
        _primary = null;
        _placeButton = null;
        var e = _selected;
        if (e is null)
        {
            _detail.AddChild(_detailEmpty);
            return;
        }
        var muted = Log.IsMuted(e.Kind);

        var head = Ui.HBox(UiTokens.S16);
        var (pill, tone) = e.Resolved ? ("Solved", Tone.Success)
            : muted ? ("Muted", Tone.Neutral)
            : e.Priority switch { NotificationPriority.Urgent => ("Urgent", Tone.Danger), NotificationPriority.Warning => ("Warning", Tone.Warning), _ => ("Info", Tone.Info) };
        var p = Ui.Status(pill, tone);
        p.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        head.AddChild(p);
        var time = Ui.Text(Clock(e.GameSeconds), TextStyle.Small, UiTokens.Text3);
        time.AddThemeFontOverride("font", UiFonts.RegularTabular);
        time.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        head.AddChild(time);
        head.AddChild(Ui.Spacer());
        Control big = e.GoodsIcon is { } g ? Ui.Goods(g, 40) : Ui.Icon(e.Icon, 32, IconColor(e));
        big.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        head.AddChild(big);
        _detail.AddChild(head);
        _detail.AddChild(Ui.Gap(0, 8));

        var title = Ui.Text(e.Text, TextStyle.DetailHeading);
        title.AddThemeFontOverride("font", UiFonts.SpectralSemiBold);
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        title.CustomMinimumSize = new Vector2(200, 0);
        _detail.AddChild(title);
        if (!string.IsNullOrEmpty(e.Explanation))
        {
            _detail.AddChild(Ui.Gap(0, 6));
            var why = Ui.Paragraph(e.Explanation, TextStyle.Body, UiTokens.Text2);
            _detail.AddChild(why);
        }

        var scroll = new ScrollRegion(0);
        _detail.AddChild(scroll);
        var col = scroll.Content;
        if (e.Facts is not null)
        {
            col.AddChild(Ui.Gap(0, 28));
            _factsTitle.Text = (e.FactsTitle ?? "Details").ToUpperInvariant();
            col.AddChild(_factsTitle);
            col.AddChild(Ui.Gap(0, 10));
            col.AddChild(_facts);
            RefreshFacts();
        }
        if (e.Fixes.Count > 0)
        {
            col.AddChild(Ui.Gap(0, 18));
            col.AddChild(Ui.Divider());
            col.AddChild(Ui.Gap(0, 18));
            col.AddChild(Ui.Overline(e.Resolved ? "What helped" : "How to fix it"));
            col.AddChild(Ui.Gap(0, 10));
            foreach (var fix in e.Fixes)
            {
                var item = Ui.VBox(0);
                item.AddChild(Ui.Text(fix.Title, TextStyle.BodyStrong));
                if (!string.IsNullOrEmpty(fix.Detail)) item.AddChild(Ui.Paragraph(fix.Detail, TextStyle.Small, UiTokens.Text3));
                col.AddChild(item);
                col.AddChild(Ui.Gap(0, 12));
            }
        }
        else if (!e.Actionable && e.Facts is null)
        {
            col.AddChild(Ui.Gap(0, 24));
            col.AddChild(Ui.Paragraph(e.HasJump ? "Nothing to do here. Jump to the place to have a look." : "Nothing to do here. This is for your information.", TextStyle.Secondary, UiTokens.Text3));
        }

        // Footer: the fix as brass primary, then the place and Mute.
        var fixAction = e.Resolved ? null : e.Fixes.FirstOrDefault(f => f.Run is not null);
        Action? primaryRun = fixAction?.Run;
        var primaryText = fixAction?.Action ?? fixAction?.Title;
        if (primaryRun is null && e.HasJump)
        {
            primaryRun = () => Jump(e);
            primaryText = e.Link ?? "Show on map";
        }
        if (primaryRun is not null && primaryText is not null)
        {
            var run = primaryRun;
            _primary = Ui.Primary(primaryText, () => run(), "Enter", "goto", ButtonSize.Regular);
            _primary.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _detail.AddChild(_primary);
            _detail.AddChild(Ui.Gap(0, 8));
        }
        var foot = Ui.HBox(UiTokens.S16);
        if (e.PlaceLocation is { } place && e.PlaceName is { } placeName && (primaryText is null || !primaryText.EndsWith(placeName, StringComparison.Ordinal)))
        {
            // O01: the place as secondary with the camera focus key (F).
            var go = Ui.Secondary($"Go to {placeName}", () => JumpTo(place), Sel.KeyOf("cam_focus", "F"), null, ButtonSize.Compact);
            go.ContentAlignment = HorizontalAlignment.Center;
            _placeButton = go;
            go.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            foot.AddChild(go);
        }
        if (e.Kind.Length > 0 && e.KindLabel is { } label)
        {
            var mute = Ui.Ghost(muted ? $"Unmute {label}" : $"Mute {label}", () =>
            {
                Log.SetMuted(e.Kind, !Log.IsMuted(e.Kind));
                Refresh();
            }, null, null, ButtonSize.Compact);
            mute.Tip = new TooltipSpec(muted ? $"Unmute {label}" : $"Mute {label}",
                muted ? "Cards for this kind show again." : "No more cards for this kind. They stay listed here and do not count on the Events button.",
                null);
            mute.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            foot.AddChild(mute);
        }
        if (foot.GetChildCount() > 0) _detail.AddChild(foot);
    }

    private void RefreshFacts()
    {
        if (_detailEntry?.Facts is not { } source || !_facts.IsInsideTree()) return;
        IReadOnlyList<EventFact> facts;
        try { facts = source(); }
        catch (Exception) { facts = []; }
        while (_facts.GetChildCount() > facts.Count) { var c = _facts.GetChild(_facts.GetChildCount() - 1); _facts.RemoveChild(c); c.QueueFree(); }
        for (var i = 0; i < facts.Count; i++)
        {
            HBoxContainer row;
            if (i < _facts.GetChildCount()) row = (HBoxContainer)_facts.GetChild(i);
            else
            {
                row = Ui.HBox(UiTokens.S8);
                var l = Ui.Text("", TextStyle.Body, UiTokens.Text2);
                l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                row.AddChild(l);
                var v = Ui.Text("", TextStyle.Number);
                v.HorizontalAlignment = HorizontalAlignment.Right;
                row.AddChild(v);
                _facts.AddChild(row);
            }
            var f = facts[i];
            ((Label)row.GetChild(0)).Text = f.Label;
            var value = (Label)row.GetChild(1);
            value.Text = f.Value;
            value.AddThemeColorOverride("font_color", f.Color ?? UiTokens.Text);
        }
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        base._UnhandledKeyInput(e);
        // F (camera focus) jumps to the place of the selected event while the log is in front.
        if (!Visible || !e.IsActionPressed("cam_focus") || e.IsEcho() || !IsFrontWindow()) return;
        if (_placeButton is not { Disabled: false } go || !go.IsVisibleInTree()) return;
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        GetViewport().SetInputAsHandled();
        go.EmitSignal(BaseButton.SignalName.Pressed);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        // Enter runs the primary through the base (EnterButton).
        if (!Visible || e is not InputEventKey { Pressed: true } key || !IsFrontWindow()) return;
        if (key.Keycode is Key.Down or Key.Up && _rows.Count > 0)
        {
            var i = _rows.FindIndex(r => r.Entry == _selected);
            i = Math.Clamp(i + (key.Keycode == Key.Down ? 1 : -1), 0, _rows.Count - 1);
            _selected = _rows[i].Entry;
            HighlightRows();
            _list.EnsureControlVisible(_rows[i].Row);
            Refresh();
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>Selects the newest entry with <paramref name="title"/> (screenshots, tests).</summary>
    public void Select(string title)
    {
        _selected = Log.Entries.FirstOrDefault(e => e.Text == title) ?? _selected;
        _shownVersion = -1;
        Refresh();
    }

    private static string Clock(long s) => $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}";
}
