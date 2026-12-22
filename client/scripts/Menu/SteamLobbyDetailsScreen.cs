using System.Text.Json;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Steam;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>DD-085 details of a Steam lobby from the browser: map preview (from the published match config), rules,
/// occupied slots and Join. Data is the browser's snapshot of the lobby metadata.</summary>
public sealed partial class SteamLobbyDetailsScreen : MenuScreen
{
    private readonly SteamLobbyInfo _info;
    private TextureRect _preview = null!;
    private Label _mapInfo = null!;
    private string _mapName = "";
    private Task<MapPreview.Result>? _previewTask;

    public SteamLobbyDetailsScreen(SteamLobbyInfo info) => _info = info;

    public override string Title => _info.Name.Length > 0 ? _info.Name : "Steam Lobby";
    public override float PreferredWidth => 640;

    private static ContentDatabase Content => MatchLauncher.Content;

    protected override void Build()
    {
        var config = ParseConfig(_info.ConfigJson);
        var ping = _info.PingMs < 0 ? "unknown" : $"{_info.PingMs} ms";
        Body.AddChild(Note($"{(_info.IsSave ? "Saved match" : "New match")}, {_info.Members} / {_info.MaxMembers} connections, ping {ping}.",
            Palette.UiText));

        Body.AddChild(Card("Map", out var mapCard));
        var mapName = _mapName = config is not null ? GameText.MapName(Content, config.MapId) : _info.Map.Length > 0 ? _info.Map : "Unknown map";
        var previewRow = new HBoxContainer();
        previewRow.AddThemeConstantOverride("separation", 10);
        _preview = new TextureRect
        {
            CustomMinimumSize = new Vector2(200, 200),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            Modulate = new Color(1, 1, 1, 0.35f),
            Visible = config is not null,
        };
        previewRow.AddChild(_preview);
        _mapInfo = Note(config is not null ? $"{mapName}\nGenerating map..." : $"{mapName}\nNo map preview for this lobby.");
        _mapInfo.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _mapInfo.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        previewRow.AddChild(_mapInfo);
        mapCard.AddChild(previewRow);
        if (config is not null)
        {
            var content = Content;
            var id = config.MapId;
            _previewTask = Task.Run(() => MapPreview.Build(content, id));
        }

        Body.AddChild(Card("Rules", out var rules));
        foreach (var line in RuleLines(config)) rules.AddChild(Note(line, Palette.UiText));

        Body.AddChild(Card(_info.PlayerSlots > 0 ? $"Players ({_info.Seated} / {_info.PlayerSlots} seated)" : "Players", out var seats));
        var seatLines = SeatLines(_info.Seats);
        if (seatLines.Count == 0) seats.AddChild(Note("No slot information."));
        foreach (var (slot, name) in seatLines)
            seats.AddChild(Note($"Slot {slot}: {name}", name == "(free)" ? Palette.UiTextDim : Palette.UiText));

        var join = MenuButton("Join", () => Push?.Invoke(new SteamLobbyScreen(joinId: _info.LobbyId)),
            _info.IsFull ? "The lobby is full" : "Join this lobby");
        join.Disabled = _info.IsFull || !_info.IsCompatible;
        join.CustomMinimumSize = new Vector2(140, 34);
        Footer.AddChild(join);
        if (!_info.IsCompatible) ShowStatus($"Not joinable: {_info.IncompatibleReason}.");
        else if (_info.IsFull) ShowStatus("The lobby is full.");
    }

    public override void Tick(double delta)
    {
        if (_previewTask is not { IsCompleted: true } task) return;
        _previewTask = null;
        var result = task.IsCompletedSuccessfully ? task.Result : null;
        if (result?.Map is not { } m)
        {
            if (task.Exception is { } e) GD.PushWarning($"Lobby map preview failed: {e.GetBaseException().Message}");
            _preview.Visible = false;
            _mapInfo.Text = $"{_mapName}\nNo map preview for this lobby.";
            return;
        }
        _preview.Texture = MapPreview.ToTexture(result);
        _preview.Modulate = Godot.Colors.White;
        _mapInfo.Text = $"{_mapName}\n{m.Width}x{m.Height} tiles, {m.Islands.Count} islands, "
            + $"{m.StartPositions.Count} start position{(m.StartPositions.Count == 1 ? "" : "s")}. White marks are the starting ships.";
    }

    private static MatchConfig? ParseConfig(string json)
    {
        if (json.Length == 0) return null;
        try
        {
            return JsonSerializer.Deserialize<MatchConfig>(json, SaveGameSerializer.JsonOptions);
        }
        catch (JsonException e)
        {
            GD.PushWarning("Lobby details: bad match config: " + e.Message);
            return null;
        }
    }

    private List<string> RuleLines(MatchConfig? c)
    {
        if (c is null)
            return [$"Victory: {(_info.Victory.Length > 0 ? _info.Victory : "unknown")}", "The host has not published the detailed rules."];
        var lines = new List<string>();
        var victory = Content.VictoryConditions.FirstOrDefault(v => v.Id == c.VictoryConditionId);
        var target = c.VictoryTargetOverride ?? victory?.DefaultTarget ?? 0;
        lines.Add("Victory: " + (victory?.Name ?? c.VictoryConditionId)
            + (victory?.Type == VictoryType.SettlerResidents && target > 0 ? $", first to {target:N0} Settler residents" : ""));
        var start = Content.StartingConditions.FirstOrDefault(s => s.Id == c.StartingConditionsId);
        var treasury = c.StartingTreasuryOverride ?? start?.Treasury;
        lines.Add("Start: " + (start?.Name ?? c.StartingConditionsId) + (treasury is { } t ? $", {t:N0} coins" : ""));
        lines.Add($"Game speed: {c.InitialSpeed}x");
        lines.Add("Disasters: " + (c.DisastersEnabled ? "on" : "off"));
        lines.Add("Peaceful mode: " + (c.PeacefulMode ? "on" : "off"));
        lines.Add("Pirates: " + (!c.PiratesEnabled ? "off" : c.PirateMode == PirateMode.Plague ? "plague" : "normal"));
        lines.Add("Natives: " + c.NativeMode.ToString().ToLowerInvariant());
        return lines;
    }

    /// <summary>Parses "1:Ann;2:(free)" into (slot number, name) pairs; malformed entries are skipped.</summary>
    private static List<(string Slot, string Name)> SeatLines(string seats)
    {
        var list = new List<(string, string)>();
        foreach (var entry in seats.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = entry.IndexOf(':');
            if (colon <= 0 || colon == entry.Length - 1) continue;
            list.Add((entry[..colon], entry[(colon + 1)..]));
        }
        return list;
    }
}
