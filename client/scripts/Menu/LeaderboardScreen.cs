using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Records (DD-063): the best <see cref="Leaderboard.Capacity"/> final scores on this computer. A score is
/// recorded when a match ends or when you leave it. Clearing asks first because it cannot be undone.</summary>
public sealed partial class LeaderboardScreen : MenuScreen
{
    private DataTable _table = null!;
    private Control _empty = null!;
    private KitButton _clear = null!;

    public override string Title => "Records";

    protected override void Build()
    {
        Body.AddThemeConstantOverride("separation", UiTokens.S16);
        Body.AddChild(Ui.Paragraph("Your final score is recorded when a match ends or when you leave it. Only the best "
            + $"{Leaderboard.Capacity} are kept.", TextStyle.BodyMenu, UiTokens.Text2));
        var box = Ui.VBox(0);
        box.SizeFlagsVertical = SizeFlags.ExpandFill;
        _table = new DataTable(new[]
        {
            new DataColumn("#", 48, HorizontalAlignment.Right), new DataColumn("Player", 280), new DataColumn("Score", 140, HorizontalAlignment.Right),
            new DataColumn("Map"), new DataColumn("Game time", 144, HorizontalAlignment.Right), new DataColumn("Result", 120),
            new DataColumn("Date", 164),
        }, 48);
        _table.SizeFlagsVertical = SizeFlags.ExpandFill;
        box.AddChild(_table);
        _empty = MenuParts.EmptyState("score", "No records yet", "Finish or leave a match and your score shows up here.");
        _empty.SizeFlagsVertical = SizeFlags.ExpandFill;
        box.AddChild(_empty);
        Body.AddChild(DetailsPanel(box, 0));
        Body.GetChild<Control>(Body.GetChildCount() - 1).SizeFlagsVertical = SizeFlags.ExpandFill;
        _clear = AddFooterButton("Clear records", ConfirmClear, kind: ButtonKind.Danger);
        Refresh();
    }

    private void ConfirmClear()
    {
        var dialog = new ModalDialog("Clear all records?", 520);
        dialog.Body.AddChild(Ui.Paragraph("Every score on this computer is deleted. This cannot be undone.", TextStyle.BodyMenu, UiTokens.Text2));
        dialog.SetCancel("Keep them");
        dialog.SetPrimary("Clear records", () =>
        {
            dialog.Close();
            Leaderboard.Clear();
            Refresh();
        });
        dialog.Open();
    }

    private void Refresh()
    {
        var entries = MenuDemo.Active ? MenuDemo.Records() : Leaderboard.Load();
        _table.Visible = entries.Count > 0;
        _empty.Visible = entries.Count == 0;
        _clear.DisabledReason = entries.Count == 0 ? "There are no records to clear." : null;
        _table.SetRows(entries.Select((e, i) => new DataRow(i, new object[]
        {
            (i + 1).ToString(), Cell(e.Name, TextStyle.BodyStrong), Score(e.Score), Cell(MenuText.MapShort(MatchLauncher.Content, e.MapId), TextStyle.Secondary),
            MenuText.GameTime(e.GameSeconds), e.Won ? "Victory" : "Left", e.Date,
        })));
    }

    private static KitLabel Cell(string text, TextStyle style) => Ui.Text(text, style, ellipsis: true);

    private static KitLabel Score(long score)
    {
        var l = Ui.Text(score.ToString("N0"), TextStyle.BodyStrong);
        l.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        l.HorizontalAlignment = HorizontalAlignment.Right;
        return l;
    }
}
