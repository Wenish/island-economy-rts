using Godot;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Menu;

public enum MatchSetupMode
{
    Singleplayer,
    /// <summary>Direct connect host: "Human (remote)" slots wait for TCP clients.</summary>
    DirectHost,
    SteamHost,
}

/// <summary>Match configuration: map, slots (human / AI / open / closed, colour, team, AI difficulty), starting
/// conditions and treasury, speed, mode (Continuous / Economic Skirmish + target), seed. Builds a
/// <see cref="MatchConfig"/>, validates it with <see cref="MatchFactory.Validate"/> and starts the match.</summary>
public sealed partial class MatchSetupScreen : MenuScreen
{
    private static readonly (string Name, string Hex)[] Colors =
    [
        ("Blue", "#3070C0"), ("Red", "#C04030"), ("Green", "#40A050"), ("Yellow", "#D0A030"),
        ("Purple", "#8050B0"), ("Teal", "#30A0A0"), ("Orange", "#D07020"), ("White", "#D8D8D8"),
    ];

    private sealed class SlotRow
    {
        public required OptionButton Kind;
        public required LineEdit Name;
        public required OptionButton Color;
        public required SpinBox Team;
        public required OptionButton Difficulty;
        public required Label Note;
    }

    private readonly MatchSetupMode _mode;
    private readonly int _port;
    private ContentDatabase Content => MatchLauncher.Content;
    private List<MapDefinition> _maps = [];
    /// <summary>Dropdown entries after the embedded maps: generated archipelagos (DD-016, WP-3).</summary>
    private static readonly (IslesMode Mode, string Label)[] Generated =
    [
        (IslesMode.Fair, "Generated isles - fair"),
        (IslesMode.Random, "Generated isles - random"),
    ];
    private Label _mapInfo = null!;
    private TextureRect _preview = null!;
    private string? _resolvedId;
    private MapDefinition? _resolvedMap;
    private List<AiDifficultyChoice> _difficulties = [];
    private OptionButton _map = null!, _start = null!, _speed = null!, _victory = null!;
    /// <summary>Island size classes for generated maps (DD-018): smallest Small/Medium/Large, largest
    /// Medium/Large/Huge, smallest <= largest; "Shared start" only with largest = Huge.</summary>
    private static readonly IslandSizeClass[] MinClasses = [IslandSizeClass.Tiny, IslandSizeClass.Small, IslandSizeClass.Medium, IslandSizeClass.Large];
    private static readonly IslandSizeClass[] MaxClasses = [IslandSizeClass.Small, IslandSizeClass.Medium, IslandSizeClass.Large, IslandSizeClass.Huge];
    private OptionButton _minClass = null!, _maxClass = null!;
    private CheckBox _shared = null!;
    private Control _classRow = null!;
    private SpinBox _treasury = null!, _target = null!, _seed = null!;
    private CheckBox _treasuryOverride = null!;
    private VBoxContainer _slotBox = null!;
    private readonly List<SlotRow> _slots = [];
    private Label _errors = null!;
    private Button _startButton = null!;

    public MatchSetupScreen(MatchSetupMode mode, int port = 0)
    {
        _mode = mode;
        _port = port;
    }

    public override string Title => _mode == MatchSetupMode.Singleplayer ? "Singleplayer" : _mode == MatchSetupMode.SteamHost ? "Create Steam Lobby" : $"Host Direct Match (TCP port {_port})";
    public override float PreferredWidth => 820;

    private string[] KindNames => _mode == MatchSetupMode.Singleplayer
        ? ["AI", "Open", "Closed"]
        : ["Human (remote)", "AI", "Closed"];

    protected override void Build()
    {
        _maps = Content.Maps.ToList();
        _difficulties = MatchFactory.AiDifficulties(Content);

        Body.AddChild(Section("Map"));
        _map = Options(_maps.Select(m => $"{m.Name}  ({m.Width}x{m.Height}, {m.StartPositions.Count} start positions)")
            .Concat(Generated.Select(g => $"{g.Label}  (seed and player count below)")));
        _map.ItemSelected += _ => RebuildSlots();
        Body.AddChild(Row("Map", _map));
        var seedRow = new HBoxContainer();
        seedRow.AddThemeConstantOverride("separation", 6);
        _seed = Spin(ProceduralMaps.IslesMinSeed, ProceduralMaps.IslesMaxSeed, 1);
        _seed.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _seed.ValueChanged += _ => Validate();
        seedRow.AddChild(_seed);
        seedRow.AddChild(MenuButton("Random seed",
            () => _seed.Value = (int)GD.RandRange(ProceduralMaps.IslesMinSeed, ProceduralMaps.IslesMaxSeed),
            "Pick a random map seed"));
        Body.AddChild(Row("Map seed", seedRow));
        var classRow = new HBoxContainer();
        classRow.AddThemeConstantOverride("separation", 6);
        classRow.AddChild(UiTheme.Label("Smallest", 14));
        _minClass = Options(MinClasses.Select(ClassName), Array.IndexOf(MinClasses, ProceduralMaps.IslesDefaultMinClass));
        _minClass.TooltipText = "Smallest island size class on the generated map";
        classRow.AddChild(_minClass);
        classRow.AddChild(UiTheme.Label("Largest", 14));
        _maxClass = Options(MaxClasses.Select(ClassName), Array.IndexOf(MaxClasses, ProceduralMaps.IslesDefaultMaxClass));
        _maxClass.TooltipText = "Largest island size class; Huge adds a large continent in the centre";
        classRow.AddChild(_maxClass);
        _shared = new CheckBox { Text = "Shared start", TooltipText = "All players start on the same huge continent (harbours far apart)" };
        classRow.AddChild(_shared);
        _minClass.ItemSelected += _ => SyncClasses(minChanged: true);
        _maxClass.ItemSelected += _ => SyncClasses(minChanged: false);
        _shared.Toggled += _ => Validate();
        _classRow = Row("Island sizes", classRow);
        Body.AddChild(_classRow);
        var previewRow = new HBoxContainer();
        previewRow.AddThemeConstantOverride("separation", 10);
        _preview = new TextureRect
        {
            CustomMinimumSize = new Vector2(140, 140),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
        };
        previewRow.AddChild(_preview);
        _mapInfo = Note("");
        _mapInfo.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _mapInfo.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        previewRow.AddChild(_mapInfo);
        Body.AddChild(previewRow);

        Body.AddChild(Section("Players"));
        var header = new HBoxContainer();
        foreach (var (text, w) in new[] { ("Slot", 60f), ("Type", 150f), ("Name", 150f), ("Colour", 100f), ("Team", 80f), ("AI difficulty", 150f) })
        {
            var l = Note(text);
            l.AutowrapMode = TextServer.AutowrapMode.Off;
            l.CustomMinimumSize = new Vector2(w, 0);
            header.AddChild(l);
        }
        Body.AddChild(header);
        _slotBox = new VBoxContainer();
        Body.AddChild(_slotBox);

        Body.AddChild(Section("Rules"));
        var conditions = Content.StartingConditions.ToList();
        _start = Options(conditions.Select(c => $"{c.Name} ({c.Treasury:N0} coins, {c.ShipCargo.Count} cargo goods)"));
        _start.ItemSelected += _ => SyncTreasury();
        Body.AddChild(Row("Starting resources", _start));
        var treasuryRow = new HBoxContainer();
        _treasuryOverride = new CheckBox { Text = "Override" };
        _treasury = Spin(0, 1_000_000, conditions.FirstOrDefault()?.Treasury ?? 0, 500);
        _treasury.Editable = false;
        _treasuryOverride.Toggled += on => _treasury.Editable = on;
        treasuryRow.AddChild(_treasuryOverride);
        _treasury.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        treasuryRow.AddChild(_treasury);
        Body.AddChild(Row("Starting treasury", treasuryRow));

        var speeds = Content.Balance.GameSpeeds.Where(s => s > 0).ToList();
        _speed = Options(speeds.Select(s => $"{s}x"), Math.Max(0, speeds.IndexOf(Content.Balance.DefaultGameSpeed)));
        Body.AddChild(Row("Game speed", _speed));

        var victories = Content.VictoryConditions.ToList();
        _victory = Options(victories.Select(v => v.Name));
        _victory.ItemSelected += _ => SyncVictory();
        Body.AddChild(Row("Mode", _victory));
        _target = Spin(1, 100_000, 350, 1);
        Body.AddChild(Row("Victory target", _target));
        var victoryNote = Note("");
        Body.AddChild(victoryNote);
        _victory.ItemSelected += _ => victoryNote.Text = victories[_victory.Selected].Description;
        victoryNote.Text = victories.FirstOrDefault()?.Description ?? "";

        _errors = Note("", new Color(1f, 0.6f, 0.5f));
        Body.AddChild(_errors);

        _startButton = MenuButton(_mode == MatchSetupMode.Singleplayer ? "Start Match" : "Host Match", StartMatch,
            _mode == MatchSetupMode.Singleplayer ? "Create the match" : "Create the match and wait for remote players");
        Footer.AddChild(_startButton);

        SyncClasses(minChanged: true);
        RebuildSlots();
        SyncTreasury();
        SyncVictory();
    }

    private static string ClassName(IslandSizeClass c) => c switch
    {
        IslandSizeClass.Tiny => "Tiny",
        IslandSizeClass.Small => "Small",
        IslandSizeClass.Medium => "Medium",
        IslandSizeClass.Large => "Large",
        _ => "Huge",
    };

    private IslandSizeClass MinClass => MinClasses[Math.Clamp(_minClass.Selected, 0, MinClasses.Length - 1)];
    private IslandSizeClass MaxClass => MaxClasses[Math.Clamp(_maxClass.Selected, 0, MaxClasses.Length - 1)];
    private bool SharedStart => MaxClass == IslandSizeClass.Huge && _shared.ButtonPressed;

    /// <summary>Keeps smallest <= largest by moving the other selector and shows "Shared start" only for Huge.</summary>
    private void SyncClasses(bool minChanged)
    {
        if (MinClass > MaxClass)
        {
            if (minChanged) _maxClass.Select(Array.IndexOf(MaxClasses, MinClass));
            else _minClass.Select(Array.IndexOf(MinClasses, MaxClass));
        }
        var huge = MaxClass == IslandSizeClass.Huge;
        _shared.Visible = huge;
        _shared.Disabled = !huge;
        if (!huge) _shared.SetPressedNoSignal(false);
        Validate();
    }

    /// <summary>Selected generated mode, or null for an embedded map.</summary>
    private IslesMode? GeneratedMode
    {
        get
        {
            var i = _map.Selected - _maps.Count;
            return i >= 0 && i < Generated.Length ? Generated[i].Mode : null;
        }
    }

    private MapDefinition EmbeddedMap => _maps[Math.Clamp(_map.Selected, 0, _maps.Count - 1)];

    /// <summary>Map id for the config. Generated maps encode mode, active player count (clamped to the
    /// generator range) and seed, so the id changes whenever slots or seed change.</summary>
    private string MapId
    {
        get
        {
            if (GeneratedMode is not { } mode) return EmbeddedMap.Id;
            var active = 0;
            for (var i = 0; i < _slots.Count; i++)
                if (KindOf(i) is SlotKind.Human or SlotKind.Ai) active++;
            // Fair maps need 2+ players (DD-019: solo maps are random; the lobby UI follows in WP-5).
            var players = Math.Clamp(active, mode == IslesMode.Fair ? 2 : ProceduralMaps.IslesMinPlayers, ProceduralMaps.IslesMaxPlayers);
            var seed = Math.Clamp((int)_seed.Value, ProceduralMaps.IslesMinSeed, ProceduralMaps.IslesMaxSeed);
            return ProceduralMaps.IslesMapId(mode, players, seed, MinClass, MaxClass, SharedStart);
        }
    }

    /// <summary>Resolves the selected map once per id (generation takes 10-80 ms) and refreshes the preview.</summary>
    private void RefreshMap(string id)
    {
        if (id == _resolvedId) return;
        _resolvedId = id;
        _resolvedMap = Content.FindMap(id);
        var name = GameText.MapName(Content, id);
        if (_resolvedMap is null)
        {
            _preview.Texture = null;
            _mapInfo.Text = $"{name}\nThis seed produced no valid map. Pick another seed.";
            return;
        }
        var m = _resolvedMap;
        var tiles = Content.GetTileMap(m.Id);
        var img = Image.CreateEmpty(m.Width, m.Height, false, Image.Format.Rgba8);
        for (var y = 0; y < m.Height; y++)
        for (var x = 0; x < m.Width; x++)
            img.SetPixel(x, y, Minimap.TerrainColor(tiles.GetTerrain(x, y), x, y));
        foreach (var start in m.StartPositions)
            for (var dy = -2; dy <= 2; dy++)
            for (var dx = -2; dx <= 2; dx++)
            {
                var (px, py) = (start.ShipSpawn.X + dx, start.ShipSpawn.Y + dy);
                if (px >= 0 && py >= 0 && px < m.Width && py < m.Height) img.SetPixel(px, py, Godot.Colors.White);
            }
        _preview.Texture = ImageTexture.CreateFromImage(img);
        var rivers = 0;
        for (var i = 0; i < tiles.TileCount; i++)
            if (tiles.GetTerrain(i) == TerrainType.River) rivers++;
        _mapInfo.Text = $"{name}\n{m.Width}x{m.Height} tiles, {m.Islands.Count} islands, {m.StartPositions.Count} start positions, "
            + $"{rivers} river tiles. White marks are the starting ships."
            + (GeneratedMode is null ? "" : GeneratedInfo(m));
    }

    /// <summary>Extra map info for generated maps: island size range, shared start and trader count.</summary>
    private string GeneratedInfo(MapDefinition m) =>
        $"\nIslands {ClassName(MinClass).ToLowerInvariant()} to {ClassName(MaxClass).ToLowerInvariant()}"
        + (SharedStart ? ", all players start on one huge continent (harbours far apart)" : "")
        + (m.Traders.Count > 1 ? $", {m.Traders.Count} free traders" : "")
        + ".\nThe player count follows the active slots, the seed picks the layout.";

    private void RebuildSlots()
    {
        _classRow.Visible = GeneratedMode is not null;
        foreach (var c in _slotBox.GetChildren()) c.QueueFree();
        _slots.Clear();
        var count = GeneratedMode is null ? Math.Max(2, EmbeddedMap.StartPositions.Count) : ProceduralMaps.IslesMaxPlayers;
        for (var i = 0; i < count; i++) AddSlot(i);
        Validate();
    }

    private void AddSlot(int index)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        var label = UiTheme.Label($"{index + 1}", 14);
        label.CustomMinimumSize = new Vector2(54, 0);
        row.AddChild(label);

        OptionButton kind;
        if (index == 0)
        {
            kind = Options([_mode == MatchSetupMode.Singleplayer ? "You" : "You (host)"]);
            kind.Disabled = true;
        }
        else
        {
            // Default: one opponent (AI in singleplayer, a remote human when hosting), remaining slots closed.
            var def = index == 1 ? 0 : 2;
            kind = Options(KindNames, def);
        }
        kind.CustomMinimumSize = new Vector2(150, 0);
        row.AddChild(kind);

        var defaultName = index == 0 ? AppSettings.EffectivePlayerName(SteamManager.PersonaName) : $"Player {index + 1}";
        var name = new LineEdit { Text = defaultName, CustomMinimumSize = new Vector2(150, 0), MaxLength = 24 };
        row.AddChild(name);
        var color = Options(Colors.Select(c => c.Name), index % Colors.Length);
        color.CustomMinimumSize = new Vector2(100, 0);
        for (var c = 0; c < Colors.Length; c++) color.SetItemIcon(c, Swatch(Colors[c].Hex));
        row.AddChild(color);
        var team = Spin(1, 8, index + 1);
        team.CustomMinimumSize = new Vector2(80, 0);
        row.AddChild(team);
        var diff = Options(_difficulties.Select(d => d.Implemented ? d.Name : $"{d.Name} *"),
            Math.Max(0, _difficulties.FindIndex(d => d.Id == Content.Balance.DefaultAiDifficultyId)));
        diff.CustomMinimumSize = new Vector2(150, 0);
        row.AddChild(diff);
        _slotBox.AddChild(row);
        var note = Note("");
        note.CustomMinimumSize = new Vector2(PreferredWidth, 0);
        _slotBox.AddChild(note);

        var slot = new SlotRow { Kind = kind, Name = name, Color = color, Team = team, Difficulty = diff, Note = note };
        _slots.Add(slot);
        kind.ItemSelected += _ => SyncSlot(slot, index);
        diff.ItemSelected += _ => SyncSlot(slot, index);
        name.TextChanged += _ => Validate();
        SyncSlot(slot, index);
    }

    private SlotKind KindOf(int index)
    {
        if (index == 0) return SlotKind.Human;
        var text = KindNames[Math.Clamp(_slots[index].Kind.Selected, 0, KindNames.Length - 1)];
        return text switch
        {
            "AI" => SlotKind.Ai,
            "Open" => SlotKind.Open,
            "Human (remote)" => SlotKind.Human,
            _ => SlotKind.Closed,
        };
    }

    private void SyncSlot(SlotRow slot, int index)
    {
        var kind = KindOf(index);
        var active = kind is SlotKind.Human or SlotKind.Ai;
        slot.Difficulty.Visible = kind == SlotKind.Ai;
        slot.Name.Editable = index == 0 || kind == SlotKind.Ai;
        slot.Name.Modulate = active ? Godot.Colors.White : new Color(1, 1, 1, 0.4f);
        slot.Color.Disabled = !active;
        slot.Team.Editable = active;
        if (index > 0 && kind == SlotKind.Ai && slot.Name.Text.StartsWith("Player", StringComparison.Ordinal))
            slot.Name.Text = $"AI {index}";
        if (index > 0 && kind == SlotKind.Human && _mode != MatchSetupMode.Singleplayer)
            slot.Name.Text = "(remote player)";
        var choice = _difficulties[Math.Clamp(slot.Difficulty.Selected, 0, _difficulties.Count - 1)];
        slot.Note.Text = kind switch
        {
            SlotKind.Ai when choice.Note is not null => $"Slot {index + 1}: {choice.Name} - {choice.Note}",
            SlotKind.Open => $"Slot {index + 1}: open (no player in singleplayer)",
            SlotKind.Human when index > 0 => $"Slot {index + 1}: waiting for a remote player",
            _ => "",
        };
        slot.Note.Visible = slot.Note.Text.Length > 0;
        Validate();
    }

    private void SyncTreasury()
    {
        var c = Content.StartingConditions[Math.Clamp(_start.Selected, 0, Content.StartingConditions.Count - 1)];
        if (!_treasuryOverride.ButtonPressed) _treasury.Value = c.Treasury;
        Validate();
    }

    private void SyncVictory()
    {
        var v = Content.VictoryConditions[Math.Clamp(_victory.Selected, 0, Content.VictoryConditions.Count - 1)];
        var hasTarget = v.Type != VictoryType.None;
        _target.Editable = hasTarget;
        _target.GetParent<Control>().Visible = hasTarget;
        if (hasTarget && v.DefaultTarget > 0) _target.Value = v.DefaultTarget;
        Validate();
    }

    public MatchConfig BuildConfig()
    {
        var victory = Content.VictoryConditions[Math.Clamp(_victory.Selected, 0, Content.VictoryConditions.Count - 1)];
        var start = Content.StartingConditions[Math.Clamp(_start.Selected, 0, Content.StartingConditions.Count - 1)];
        var speeds = Content.Balance.GameSpeeds.Where(s => s > 0).ToList();
        var config = new MatchConfig
        {
            MapId = MapId,
            Seed = (ulong)_seed.Value,
            StartingConditionsId = start.Id,
            StartingTreasuryOverride = _treasuryOverride.ButtonPressed ? (int)_treasury.Value : null,
            InitialSpeed = speeds[Math.Clamp(_speed.Selected, 0, speeds.Count - 1)],
            VictoryConditionId = victory.Id,
            VictoryTargetOverride = victory.Type != VictoryType.None && (int)_target.Value != victory.DefaultTarget ? (int)_target.Value : null,
            DevMode = MatchLauncher.DevBuild,
            IsMultiplayer = _mode != MatchSetupMode.Singleplayer,
            HostPlayerId = _mode != MatchSetupMode.Singleplayer ? 1 : 0,
        };
        for (var i = 0; i < _slots.Count; i++)
        {
            var s = _slots[i];
            var kind = KindOf(i);
            config.Slots.Add(new PlayerSlotConfig
            {
                SlotIndex = i,
                Kind = kind,
                Name = kind == SlotKind.Human && i > 0 ? $"Player {i + 1}" : s.Name.Text.Trim().Length > 0 ? s.Name.Text.Trim() : $"Player {i + 1}",
                Color = Colors[Math.Clamp(s.Color.Selected, 0, Colors.Length - 1)].Hex,
                Team = (int)s.Team.Value,
                AiDifficultyId = _difficulties[Math.Clamp(s.Difficulty.Selected, 0, _difficulties.Count - 1)].Id,
            });
        }
        return config;
    }

    private void Validate()
    {
        if (_errors is null || _slots.Count == 0 || _victory is null) return;
        RefreshMap(MapId);
        var errors = _resolvedMap is null ? ["No valid map for this seed. Pick another seed."] : MatchFactory.Validate(Content, BuildConfig());
        if (_mode != MatchSetupMode.Singleplayer && !BuildConfig().Slots.Any(s => s.SlotIndex > 0 && s.Kind == SlotKind.Human))
            errors.Add("Add at least one \"Human (remote)\" slot for the connecting player.");
        _errors.Text = string.Join("\n", errors);
        _errors.Visible = errors.Count > 0;
        _startButton.Disabled = errors.Count > 0;
    }

    private void StartMatch()
    {
        var config = BuildConfig();
        var errors = MatchFactory.Validate(Content, config);
        if (errors.Count > 0)
        {
            ShowStatus(string.Join(" ", errors));
            return;
        }
        if (_mode == MatchSetupMode.Singleplayer)
        {
            MatchLauncher.StartLocal(GetTree(), MatchFactory.Create(Content, config));
            return;
        }
        if (_mode == MatchSetupMode.SteamHost)
        {
            Push?.Invoke(new SteamLobbyScreen(config: config));
            return;
        }
        var error = DirectConnect.Host(GetTree(), MatchFactory.Create(Content, config), _port);
        if (error is not null) ShowStatus(error);
    }

    private static ImageTexture Swatch(string hex)
    {
        var img = Image.CreateEmpty(14, 14, false, Image.Format.Rgba8);
        img.Fill(Color.FromHtml(hex));
        return ImageTexture.CreateFromImage(img);
    }
}
