using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Natives;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation;

/// <summary>Facade over the authoritative simulation. All gameplay mutations happen through
/// <see cref="Submit"/>/<see cref="ExecuteNow"/> (commands) or inside <see cref="Tick"/> (systems).
/// Timing: one <see cref="Tick"/> = 1/20 s of game time. The host driver calls <see cref="Tick"/>
/// <see cref="TicksPerRealSecond"/> times per real second; while paused it keeps calling it at 20 Hz so
/// queued commands (e.g. unpause) are processed, but game time does not advance.</summary>
public sealed class GameSimulation
{
    /// <summary>Events kept if nobody drains them (headless runs); oldest are dropped beyond this.</summary>
    public const int MaxBufferedEvents = 4096;

    private readonly List<ISimulationSystem> _systems;
    private readonly List<SimEvent> _events = [];

    public ContentDatabase Content { get; }
    public TileMap Map { get; }
    public GameState State { get; }
    public CommandProcessor Commands { get; }

    /// <summary>Derived grid caches (occupancy, roads, forest, road networks) + grid mutations.</summary>
    public GridIndex Grid { get; }
    public IReadOnlyList<ISimulationSystem> Systems => _systems;

    public SimRandom Random => State.Rng;
    public long CurrentTick => State.Tick;
    public bool IsPaused => State.Speed == 0;
    public int TicksPerRealSecond => SimConstants.TicksPerSecond * State.Speed;

    /// <summary>Events emitted since the last <see cref="DrainEvents"/>.</summary>
    public IReadOnlyList<SimEvent> PendingEvents => _events;

    private GameSimulation(ContentDatabase content, GameState state, List<ISimulationSystem>? systems)
    {
        Content = content;
        State = state;
        Map = content.GetTileMap(state.MapId);
        if (state.TerritorySettlement.Length != Map.TileCount)
            throw new InvalidOperationException($"Territory array length {state.TerritorySettlement.Length} does not match map size {Map.TileCount}.");
        // DD-049: saves before format 11 have no disaster stream; seed it from the match seed.
        if (state.DisasterRng.State == 0) state.DisasterRng = CreateDisasterRng(state.Match.Seed);
        // DD-069: new matches and saves without pirate state get their pirate stream and waiting crews here.
        if (state.PirateRng.State == 0) state.PirateRng = CreatePirateRng(state.Match.Seed);
        // DD-125: saves without the Free Trader stream get it from the match seed.
        if (state.TraderRng.State == 0) state.TraderRng = CreateTraderRng(state.Match.Seed);
        PirateRules.EnsureCrews(state, content, Math.Max(Map.Width, Map.Height));
        Commands = new CommandProcessor(this);
        NameRules.FillDefaults(this);
        Grid = new GridIndex(this);
        // DD-070: saves before natural reviers get their revier islands rebuilt from the nest island.
        PirateRevier.EnsureComputed(this);
        _systems = systems ?? SystemPipeline.CreateDefault();
        foreach (var system in _systems) system.Initialize(this);
    }

    /// <summary>DD-049: fire and plague draw from their own PCG stream so the main <see cref="GameState.Rng"/>
    /// sequence is the same with disasters on or off.</summary>
    public static SimRandom CreateDisasterRng(ulong seed) => new(seed ^ 0x5D15A57EUL, stream: 1602);

    /// <summary>DD-069: pirate decisions draw from their own stream so the main and disaster sequences are the same
    /// with pirates on or off.</summary>
    public static SimRandom CreatePirateRng(ulong seed) => new(seed ^ 0x9124A7E5UL, stream: 1603);

    /// <summary>DD-125: the roaming Free Trader ships draw from their own stream so no other sequence shifts.</summary>
    public static SimRandom CreateTraderRng(ulong seed) => new(seed ^ 0x7A0DE125UL, stream: 1604);

    /// <summary>Wraps an existing (e.g. loaded) state. Derived caches are rebuilt by the systems.</summary>
    public static GameSimulation FromState(ContentDatabase content, GameState state, List<ISimulationSystem>? systems = null)
    {
        if (content.FindMap(state.MapId) is null) throw new ArgumentException($"Unknown map '{state.MapId}'.");
        return new GameSimulation(content, state, systems);
    }

    /// <summary>Creates a fresh match: players from Human/AI slots, each with a starting ship (cargo from
    /// the starting conditions) at its start position and a treasury; neutral traders; victory state; DD-083 native villages.</summary>
    public static GameSimulation CreateNew(ContentDatabase content, MatchConfig config, List<ISimulationSystem>? systems = null)
    {
        var mapDef = content.FindMap(config.MapId) ?? throw new ArgumentException($"Unknown map '{config.MapId}'.");
        var start = content.FindStartingConditions(config.StartingConditionsId)
                    ?? throw new ArgumentException($"Unknown starting conditions '{config.StartingConditionsId}'.");
        var victory = content.FindVictoryCondition(config.VictoryConditionId)
                      ?? throw new ArgumentException($"Unknown victory condition '{config.VictoryConditionId}'.");
        var balance = content.Balance;
        var map = content.GetTileMap(mapDef.Id);
        if (config.PirateReturnLimit is < MatchConfig.MinPirateReturnLimit or > MatchConfig.MaxPirateReturnLimit)
            throw new ArgumentException($"PirateReturnLimit must be {MatchConfig.MinPirateReturnLimit}-{MatchConfig.MaxPirateReturnLimit}.");

        var state = new GameState
        {
            MapId = mapDef.Id,
            ContentHash = content.ContentHash,
            Match = config,
            Rng = new SimRandom(config.Seed),
            DisasterRng = CreateDisasterRng(config.Seed),
            PirateRng = CreatePirateRng(config.Seed),
            TraderRng = CreateTraderRng(config.Seed),
            Speed = balance.GameSpeeds.Contains(config.InitialSpeed) && config.InitialSpeed > 0 ? config.InitialSpeed : balance.DefaultGameSpeed,
            TerritorySettlement = new int[map.TileCount],
            Victory = new VictoryState
            {
                ConditionId = victory.Id,
                Target = config.VictoryTargetOverride ?? victory.DefaultTarget,
            },
        };

        // Players: ids 1..N in slot order (separate from entity ids).
        var activeSlots = config.Slots.Where(s => s.Kind is SlotKind.Human or SlotKind.Ai).OrderBy(s => s.SlotIndex).ToList();
        if (activeSlots.Count == 0) throw new ArgumentException("Match needs at least one human or AI slot.");
        if (activeSlots.Count > mapDef.StartPositions.Count)
            throw new ArgumentException($"Map '{mapDef.Id}' has {mapDef.StartPositions.Count} start positions, {activeSlots.Count} players.");

        var usedStarts = new HashSet<int>();
        foreach (var slot in activeSlots.Where(s => s.StartPositionIndex >= 0))
        {
            if (mapDef.StartPositions.All(p => p.Index != slot.StartPositionIndex) || !usedStarts.Add(slot.StartPositionIndex))
                throw new ArgumentException($"Invalid or duplicate start position {slot.StartPositionIndex}.");
        }

        var shipDef = content.GetShip(start.ShipId);
        var playerId = 0;
        foreach (var slot in activeSlots)
        {
            playerId++;
            var startIndex = slot.StartPositionIndex;
            if (startIndex < 0)
            {
                startIndex = mapDef.StartPositions.OrderBy(p => p.Index).First(p => !usedStarts.Contains(p.Index)).Index;
                usedStarts.Add(startIndex);
            }
            var startPos = mapDef.StartPositions.First(p => p.Index == startIndex);

            string? aiDifficulty = null;
            if (slot.Kind == SlotKind.Ai)
            {
                aiDifficulty = content.FindAiDifficulty(slot.AiDifficultyId)?.Id
                               ?? throw new ArgumentException($"Unknown AI difficulty '{slot.AiDifficultyId}'.");
            }

            var player = new PlayerState
            {
                Id = playerId,
                SlotIndex = slot.SlotIndex,
                Name = string.IsNullOrWhiteSpace(slot.Name) ? $"Player {playerId}" : slot.Name,
                Kind = slot.Kind == SlotKind.Ai ? PlayerKind.Ai : PlayerKind.Human,
                Color = slot.Color,
                Team = slot.Team,
                SteamId = slot.SteamId,
                AiDifficultyId = aiDifficulty,
                StartPositionIndex = startIndex,
                Treasury = config.StartingTreasuryOverride ?? start.Treasury,
            };
            foreach (var tier in content.Tiers) player.TaxRates[tier.Id] = balance.TaxRate.DefaultPercent;
            player.Finance.WindowStartTick = 0;
            state.Players[player.Id] = player;

            var ship = CreateShip(state, shipDef, player.Id, startPos.ShipSpawn.X + 0.5, startPos.ShipSpawn.Y + 0.5,
                startPos.ShipRotationDegrees * Math.PI / 180.0);
            for (var i = 0; i < start.ShipCargo.Count; i++)
            {
                ship.Cargo[i].Resource = start.ShipCargo[i].Resource;
                ship.Cargo[i].Amount = start.ShipCargo[i].Amount;
            }

            if (player.IsAi)
            {
                state.AiStates[player.Id] = new AiState
                {
                    PlayerId = player.Id,
                    DifficultyId = aiDifficulty!,
                    EffectiveDifficultyId = MatchFactory.EffectiveAiDifficulty(content, aiDifficulty).Id,
                    // Spread AI decisions of several players over different ticks.
                    NextDecisionTick = 1 + 7 * (player.Id - 1),
                };
            }

            state.Victory.Progress[player.Id] = 0;
        }

        foreach (var placement in mapDef.Traders)
        {
            var def = content.FindTrader(placement.TraderId)!;
            var trader = new TraderState { Id = state.AllocateEntityId(), DefId = def.Id, Dock = placement.Dock };
            foreach (var g in def.Goods)
            {
                trader.Stock[g.Resource] = g.InitialStock;
                trader.RestockRemainder[g.Resource] = 0;
            }
            state.Traders[trader.Id] = trader;
        }

        var simulation = new GameSimulation(content, state, systems);
        NativePlacementRules.PlaceVillages(simulation);
        foreach (var ship in state.Ships.Values)
            ExplorationRules.Survey(simulation, ship.OwnerId, WaterNavigation.TileAt(ship.X, ship.Y));
        return simulation;
    }

    /// <summary>Creates a ship entity with empty cargo slots (used by match setup, shipyards, scenarios).</summary>
    public static ShipState CreateShip(GameState state, ShipDefinition def, int ownerId, double x, double y, double rotation)
    {
        var ship = new ShipState
        {
            Id = state.AllocateEntityId(),
            DefId = def.Id,
            OwnerId = ownerId,
            X = x,
            Y = y,
            Rotation = rotation,
            Health = def.MaxHealth,
        };
        ship.Name = ShipNames.Generate(state, ship);
        for (var i = 0; i < def.CargoSlots; i++) ship.Cargo.Add(new CargoSlot());
        state.Ships[ship.Id] = ship;
        return ship;
    }

    /// <summary>DD-071: creates an idle land unit at full health (training, scenarios, dev spawns).</summary>
    public static UnitState CreateUnit(GameState state, UnitDefinition def, int ownerId, double x, double y, double rotationDegrees)
    {
        var unit = new UnitState
        {
            Id = state.AllocateEntityId(),
            DefId = def.Id,
            OwnerId = ownerId,
            X = x,
            Y = y,
            Rotation = rotationDegrees,
            Health = def.MaxHealth,
        };
        state.Units[unit.Id] = unit;
        return unit;
    }

    /// <summary>Queues a command from a session player for the next tick. Returns its sequence number.</summary>
    public long Submit(int sessionPlayerId, IGameCommand command) => Commands.Enqueue(sessionPlayerId, command);

    /// <summary>Validates and executes immediately (scenario setup, tests, AI within its system).</summary>
    public CommandResult ExecuteNow(int playerId, IGameCommand command) => Commands.Execute(playerId, command);

    /// <summary>Dry-run validation for UI previews. Never mutates state.</summary>
    public CommandResult Validate(int playerId, IGameCommand command) => Commands.Validate(playerId, command);

    /// <summary>Processes queued commands, then (unless paused) advances one tick and runs all systems in
    /// pipeline order. Returns true if game time advanced.</summary>
    public bool Tick() => Tick(null);

    private bool _initialUnlocksRecorded;

    // Seed scenarios and older saves before the first system can remove residents.
    private void RecordInitialBuildingUnlocks()
    {
        if (_initialUnlocksRecorded) return;
        foreach (var player in State.Players.Values)
            if (player.BuildingUnlockPeaks is null) ConstructionRules.RecordBuildingUnlocks(this, player);
        _initialUnlocksRecorded = true;
    }

    /// <summary>Observe accepted external inputs in execution order. AI still runs inside the tick.</summary>
    public bool Tick(Action<int, IGameCommand>? accepted)
    {
        Commands.ProcessQueued(accepted);
        if (IsPaused || State.Victory.IsEnded) return false;
        RecordInitialBuildingUnlocks();
        State.Tick++;
        foreach (var system in _systems) system.Update(this);
        return true;
    }

    /// <summary>Runs <paramref name="count"/> ticks (tests, headless benchmarks).</summary>
    public void RunTicks(int count)
    {
        for (var i = 0; i < count; i++) Tick();
    }

    public T? GetSystem<T>() where T : class, ISimulationSystem => _systems.OfType<T>().FirstOrDefault();

    public void Emit(SimEvent e)
    {
        if (_events.Count >= MaxBufferedEvents) _events.RemoveAt(0);
        _events.Add(e);
    }

    /// <summary>Returns and clears all pending events.</summary>
    public List<SimEvent> DrainEvents()
    {
        var copy = new List<SimEvent>(_events);
        _events.Clear();
        return copy;
    }
}
