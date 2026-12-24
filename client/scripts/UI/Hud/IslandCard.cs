using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Card beside the pointer while it is over an island on the large map (DD-115, DD-116): name, towns, crops and
/// ore mountains, or how to survey an uncharted island.</summary>
public sealed partial class IslandCard : PanelContainer
{
    private const int IconSize = 20;
    private const float PointerGap = 18f, ScreenGap = 8f;

    private readonly SimDriver _driver;
    private readonly LargeMapOverlay _largeMap;
    private readonly VBoxContainer _content;
    private (string Island, bool Explored, string Towns)? _shown;

    public IslandCard(SimDriver driver, LargeMapOverlay largeMap)
    {
        _driver = driver;
        _largeMap = largeMap;
        Name = "IslandCard";
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = largeMap.ZIndex + 1;
        Visible = false;
        AddThemeStyleboxOverride("panel", UiStyles.Popup(14, 10));
        _content = Ui.VBox(4);
        _content.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_content);
    }

    /// <summary>Test and screenshot hook: shows the card for this island at this HUD point instead of the pointer.</summary>
    internal (IslandDefinition Island, Vector2 At)? Forced { get; set; }

    /// <summary>Texts of the visible card (smoke test).</summary>
    internal string PlainText => !Visible ? "" : string.Join("\n", _content.FindChildren("*", "Label", true, false).Cast<Label>().Select(l => l.Text));

    public override void _Process(double delta)
    {
        if (_driver.Sim is null) return;
        // The map turns under a resting pointer, so this asks every frame instead of on mouse motion.
        var island = Forced?.Island ?? _largeMap.HoveredIsland();
        if (island is null)
        {
            Visible = false;
            _shown = null;
            return;
        }
        // A town can be renamed while the card is open.
        var state = (island.Id, _driver.IsExplored(island.Id), string.Join("\n", IslandSurvey.TownsOn(_driver.Sim, island.Id)));
        if (_shown != state)
        {
            _shown = state;
            Fill(IslandSurvey.For(_driver.Sim, _driver.LocalPlayerId, island));
        }
        Visible = true;
        Place(Forced?.At ?? GetParent<Control>().GetLocalMousePosition());
    }

    private void Fill(IslandSurvey survey)
    {
        foreach (var c in _content.GetChildren())
        {
            _content.RemoveChild(c);
            c.QueueFree();
        }
        _content.AddChild(Ui.Text(survey.Name, TextStyle.CardTitle));
        if (!survey.Explored)
        {
            _content.AddChild(Ui.Text("Uncharted", TextStyle.Small, UiTokens.Text2));
            _content.AddChild(Ui.Text(IslandSurvey.Hint, TextStyle.Small, UiTokens.Text2));
            return;
        }
        foreach (var town in survey.Towns) _content.AddChild(Ui.Text(town, TextStyle.Small, UiTokens.Text2));
        Section("Grows");
        if (survey.Crops.Count == 0) _content.AddChild(Ui.Text("No crops", TextStyle.Small, UiTokens.Text2));
        else
        {
            var grid = new GridContainer { Columns = survey.Crops.Count > 3 ? 2 : 1, MouseFilter = MouseFilterEnum.Ignore };
            grid.AddThemeConstantOverride("h_separation", 16);
            grid.AddThemeConstantOverride("v_separation", 4);
            foreach (var (name, resource) in survey.Crops) grid.AddChild(Entry(resource, name));
            _content.AddChild(grid);
        }
        Section("Deposits");
        if (survey.Iron + survey.Gold == 0) _content.AddChild(Ui.Text("No iron or gold", TextStyle.Small, UiTokens.Text2));
        if (survey.Iron > 0) _content.AddChild(Deposit("iron_ore", survey.Iron));
        if (survey.Gold > 0) _content.AddChild(Deposit("gold", survey.Gold));
    }

    private void Section(string title)
    {
        _content.AddChild(Ui.Gap(0, 2));
        _content.AddChild(Ui.Overline(title, true));
    }

    private HBoxContainer Deposit(string resource, int mountains) =>
        Entry(resource, $"{GameText.ResourceName(_driver.Sim, resource)}, {mountains} {(mountains == 1 ? "mountain" : "mountains")}");

    private static HBoxContainer Entry(string resource, string text)
    {
        var row = Ui.HBox(6, Ui.Goods(resource, IconSize), Ui.Text(text, TextStyle.Small));
        row.MouseFilter = MouseFilterEnum.Ignore;
        return row;
    }

    /// <summary>Right below the pointer, on its other side where the screen ends.</summary>
    private void Place(Vector2 pointer)
    {
        var size = GetCombinedMinimumSize();
        var screen = GetParent<Control>().Size;
        Size = size;
        Position = new Vector2(Axis(pointer.X, size.X, screen.X), Axis(pointer.Y, size.Y, screen.Y));

        static float Axis(float at, float length, float screen)
        {
            var after = at + PointerGap;
            var start = after + length + ScreenGap <= screen ? after : at - PointerGap - length;
            return Math.Max(ScreenGap, Math.Min(start, screen - length - ScreenGap));
        }
    }
}
