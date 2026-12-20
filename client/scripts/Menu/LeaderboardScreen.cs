using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>DD-063: the local leaderboard (best <see cref="Leaderboard.Capacity"/> final scores).</summary>
public sealed partial class LeaderboardScreen : MenuScreen
{
    private VBoxContainer _list = null!;

    public override string Title => "Leaderboard";
    public override float PreferredWidth => 680;

    protected override void Build()
    {
        Body.AddChild(Note("Your final score is recorded when a match ends or when you leave it."));
        _list = new VBoxContainer();
        _list.AddThemeConstantOverride("separation", 2);
        Body.AddChild(_list);
        Footer.AddChild(MenuButton("Clear", () =>
        {
            Leaderboard.Clear();
            Refresh();
        }, "Delete all leaderboard entries"));
        Refresh();
    }

    private void Refresh()
    {
        foreach (var c in _list.GetChildren()) c.QueueFree();
        var entries = Leaderboard.Load();
        if (entries.Count == 0)
        {
            _list.AddChild(Note("No entries yet."));
            return;
        }
        _list.AddChild(Line("#", "Player", "Score", "Map", "Game time", "Result", "Date", Palette.UiTextDim));
        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            var time = (int)e.GameSeconds;
            _list.AddChild(Line((i + 1).ToString(), e.Name, e.Score.ToString("N0"), GameText.MapName(MatchLauncher.Content, e.MapId),
                $"{time / 3600}:{time / 60 % 60:00}:{time % 60:00}", e.Won ? "Victory" : "", e.Date,
                i == 0 ? new Color(1f, 0.88f, 0.6f) : Palette.UiText));
        }
    }

    private static HBoxContainer Line(string rank, string name, string score, string map, string time, string result, string date, Color color)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        foreach (var (text, width, right) in new[] { (rank, 28f, true), (name, 150f, false), (score, 80f, true), (map, 130f, false), (time, 80f, true), (result, 70f, false), (date, 90f, false) })
        {
            var l = UiTheme.Label(text, 14, color);
            l.CustomMinimumSize = new Vector2(width, 0);
            l.ClipText = true;
            if (right) l.HorizontalAlignment = HorizontalAlignment.Right;
            row.AddChild(l);
        }
        return row;
    }
}
