using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-064: messages of the match (presentation only, not saved): the sim events the HUD reports, newest
/// first, at most <see cref="Capacity"/>. Repeats of the newest message within a minute are merged.</summary>
public sealed class EventLog
{
    public const int Capacity = 100;
    private const long MergeSeconds = 60;

    public sealed class Entry
    {
        public required long GameSeconds;
        public required string Text;
        public required Color Color;
        public Vector3? Location;
        public int Count = 1;
    }

    private readonly List<Entry> _entries = new();

    /// <summary>Newest first.</summary>
    public IReadOnlyList<Entry> Entries => _entries;
    public int Unread { get; private set; }
    /// <summary>Changes whenever an entry is added or merged.</summary>
    public int Version { get; private set; }

    public void Add(long gameSeconds, string text, Color color, Vector3? location)
    {
        Version++;
        Unread++;
        if (_entries.Count > 0 && _entries[0] is { } top && top.Text == text && gameSeconds - top.GameSeconds <= MergeSeconds)
        {
            top.Count++;
            top.GameSeconds = gameSeconds;
            top.Location = location ?? top.Location;
            return;
        }
        _entries.Insert(0, new Entry { GameSeconds = gameSeconds, Text = text, Color = color, Location = location });
        if (_entries.Count > Capacity) _entries.RemoveAt(_entries.Count - 1);
    }

    public void MarkRead() => Unread = 0;
}

/// <summary>DD-064: scrollable event list with game time and a "Go" button for events with a location.</summary>
public sealed partial class EventLogWindow : UiWindow
{
    public EventLog Log { get; set; } = null!;

    private VBoxContainer _list = null!;
    private Label _empty = null!;
    private int _shownVersion = -1;

    protected override void Build()
    {
        _empty = Small("No events yet.", Palette.UiTextDim);
        Body.AddChild(_empty);
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(440, 300), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", 2);
        scroll.AddChild(_list);
        Body.AddChild(scroll);
    }

    public override void Refresh()
    {
        Log.MarkRead();
        if (Log.Version == _shownVersion) return;
        _shownVersion = Log.Version;
        ClearChildren(_list);
        _empty.Visible = Log.Entries.Count == 0;
        foreach (var e in Log.Entries)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            var time = Small($"{e.GameSeconds / 3600:0}:{e.GameSeconds / 60 % 60:00}:{e.GameSeconds % 60:00}", Palette.UiTextDim);
            time.CustomMinimumSize = new Vector2(58, 0);
            row.AddChild(time);
            var text = Small(e.Count > 1 ? $"{e.Text}  (x{e.Count})" : e.Text, e.Color);
            text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            text.CustomMinimumSize = new Vector2(300, 0);
            row.AddChild(text);
            if (e.Location is { } at) row.AddChild(SmallButton("Go", () => JumpTo(at), "Move the camera to where it happened", 40));
            _list.AddChild(row);
        }
    }
}
