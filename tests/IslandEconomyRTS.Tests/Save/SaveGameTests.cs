using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Tests.Save;

public sealed class SaveGameTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "iertstest_" + Guid.NewGuid().ToString("N"));
    private static readonly DateTime Created = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);

    public SaveGameTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static GameSimulation PopulatedSim()
    {
        var sim = TestUtil.NewQuickPlay(seed: 77);
        sim.ExecuteNow(1, new SetGameSpeedCommand(2));
        sim.RunTicks(25);
        // Populate every collection so the round trip covers them (data only; rules come in later WPs).
        var s = sim.State;
        s.Rng.Next(100);
        var settlementId = s.AllocateEntityId();
        s.Settlements[settlementId] = new SettlementState
        {
            Id = settlementId, OwnerId = 1, IslandId = "west_isle", Name = "Port", Capacity = 100,
            Inventory = { ["wood"] = 12, ["tools"] = 3 }, ReservedOut = { ["wood"] = 2 },
        };
        var buildingId = s.AllocateEntityId();
        s.Buildings[buildingId] = new BuildingState
        {
            Id = buildingId, DefId = "pioneer_residence", OwnerId = 1, SettlementId = settlementId,
            Origin = new(40, 40), Rotation = 1,
            Residence = new ResidenceState { TierId = "pioneers", Residents = 3, MaxResidents = 8, Happiness = 55, NeedSatisfaction = { ["food"] = 0.5 } },
        };
        var yardId = s.AllocateEntityId();
        s.Buildings[yardId] = new BuildingState
        {
            Id = yardId, DefId = "small_shipyard", OwnerId = 1, SettlementId = settlementId, Origin = new(50, 40),
            Shipyard = new ShipyardState { Queue = { new ShipBuildOrder { OrderId = 1, ShipDefId = "small_trading_ship", TicksRemaining = 50, TotalTicks = 1200, PaidCoins = 1200 } } },
        };
        s.Roads[40 * 160 + 42] = new RoadState { Tile = new(42, 40), OwnerId = 1, SettlementId = settlementId };
        s.TerritorySettlement[40 * 160 + 42] = settlementId;
        var routeId = s.AllocateEntityId();
        s.TradeRoutes[routeId] = new TradeRouteState
        {
            Id = routeId, OwnerId = 1, Name = "R1", ShipIds = { s.Ships.Keys.First() }, Warnings = { RouteWarning.MissingGoods },
            Stops = { new TradeRouteStop { Kind = RouteStopKind.Settlement, TargetId = settlementId, Instructions = { new CargoInstruction { Resource = "wood", Action = CargoAction.Load, Amount = 20 } } } },
        };
        var cartId = s.AllocateEntityId();
        var jobId = s.AllocateEntityId();
        s.TransportJobs[jobId] = new TransportJobState { Id = jobId, SettlementId = settlementId, Resource = "wood", Amount = 2, CartId = cartId, Status = TransportJobStatus.Delivering };
        s.Carts[cartId] = new CartState { Id = cartId, SettlementId = settlementId, JobId = jobId, X = 41.25, Y = 40.5, Path = { new(41, 40), new(42, 40) } };
        s.Ships.Values.First().Orders.Add(new ShipOrder { Kind = ShipOrderKind.Move, TargetX = 70.5, TargetY = 30.5 });
        s.AiStates[2].AddLog(0, "founded");
        s.AiStates[2].Memory["cooldown"] = 123;
        s.Players[1].Finance.CurrentWindow.Taxes = 12.5;
        s.Victory.Progress[1] = 7;
        return sim;
    }

    [Fact]
    public void RoundTrip_RestoresIdenticalState()
    {
        var sim = PopulatedSim();
        var path = Path.Combine(_dir, "slot1.save");
        SaveGameSerializer.SaveToFile(sim, path, "Slot 1", Created);

        var loaded = SaveGameSerializer.LoadFromFile(path, TestUtil.Content);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.Equal(sim.State.NextEntityId, loaded.State.NextEntityId);
        Assert.Equal(12, loaded.State.Settlements.Values.Single().Inventory["wood"]);
    }

    [Fact]
    public async Task PreparedFile_HoldsTheStateOfTheMomentItWasPrepared()
    {
        var sim = PopulatedSim();
        var expected = SaveGameSerializer.SerializeStateJson(sim.State);
        var path = Path.Combine(_dir, "prepared.save");
        var write = SaveGameSerializer.PrepareFile(sim, path, "prepared", Created);
        Assert.False(File.Exists(path));

        // The match goes on while another thread packs and writes the file.
        var writing = Task.Run(write);
        sim.RunTicks(100);
        await writing;

        var loaded = SaveGameSerializer.LoadFromFile(path, TestUtil.Content);
        Assert.Equal(expected, SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.Equal("prepared", SaveGameSerializer.ReadHeaderFile(path).SaveName);
    }

    [Fact]
    public void RoundTrip_RngAndSimulationContinueIdentically()
    {
        var sim = PopulatedSim();
        var path = Path.Combine(_dir, "rng.save");
        SaveGameSerializer.SaveToFile(sim, path, "rng", Created);
        var loaded = SaveGameSerializer.LoadFromFile(path, TestUtil.Content);

        for (var i = 0; i < 50; i++) Assert.Equal(sim.Random.NextUInt(), loaded.Random.NextUInt());
        sim.RunTicks(100);
        loaded.RunTicks(100);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void DisconnectPolicy_RoundTrips_AndOlderSavesPauseAndWait()
    {
        var sim = TestUtil.NewQuickPlay();
        sim.State.Match.DisconnectPolicy = DisconnectPolicy.KeepRunning;
        sim.State.Match.DisconnectWaitSeconds = 30;
        var loaded = SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State));
        Assert.Equal(DisconnectPolicy.KeepRunning, loaded.Match.DisconnectPolicy);
        Assert.Equal(30, loaded.Match.DisconnectWaitSeconds);

        var root = System.Text.Json.Nodes.JsonNode.Parse(SaveGameSerializer.SerializeStateJson(sim.State))!.AsObject();
        var match = root.First(p => p.Key.Equals("Match", StringComparison.OrdinalIgnoreCase)).Value!.AsObject();
        foreach (var key in match.Select(p => p.Key).Where(k => k.StartsWith("Disconnect", StringComparison.OrdinalIgnoreCase)).ToList())
            match.Remove(key);
        using var ms = new MemoryStream();
        using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            gz.Write(System.Text.Encoding.UTF8.GetBytes(root.ToJsonString()));
        var old = SaveGameSerializer.DeserializeState(ms.ToArray());
        Assert.Equal(DisconnectPolicy.PauseAndWait, old.Match.DisconnectPolicy);
        Assert.Equal(MatchConfig.DefaultDisconnectWaitSeconds, old.Match.DisconnectWaitSeconds);
    }

    [Fact]
    public void Header_ReadableWithoutState()
    {
        var sim = PopulatedSim();
        var path = Path.Combine(_dir, "h.save");
        SaveGameSerializer.SaveToFile(sim, path, "Header Test", Created);
        var h = SaveGameSerializer.ReadHeaderFile(path);
        Assert.Equal(SaveGameSerializer.CurrentFormatVersion, h.FormatVersion);
        Assert.Equal(TestUtil.Content.ContentHash, h.ContentHash);
        Assert.Equal("archipelago_01", h.MapId);
        Assert.Equal(sim.State.Tick, h.Tick);
        Assert.Equal(Created, h.CreatedUtc);
        Assert.Equal("Header Test", h.SaveName);
        Assert.Equal(2, h.Players.Count);
        Assert.True(h.Players[1].IsAi);
        Assert.False(string.IsNullOrEmpty(h.GameVersion));
    }

    [Fact]
    public void Header_CarriesPopulationSummary()
    {
        var sim = PopulatedSim();
        var path = Path.Combine(_dir, "summary.save");
        SaveGameSerializer.SaveToFile(sim, path, "Summary", Created);
        var h = SaveGameSerializer.ReadHeaderFile(path);
        var human = h.Players.Single(p => p.Id == 1);
        Assert.Equal(sim.State.Players[1].Treasury, human.Treasury);
        Assert.Equal(sim.State.Settlements.Values.Count(s => s.OwnerId == 1), human.Settlements);
        Assert.True(human.Settlements >= 1);
        var expected = sim.State.Buildings.Values
            .Where(b => b.OwnerId == 1 && b.Residence is { Residents: > 0 })
            .GroupBy(b => b.Residence!.TierId)
            .ToDictionary(g => g.Key, g => g.Sum(b => b.Residence!.Residents));
        Assert.Equal(expected, human.Population!.ToDictionary(t => t.TierId, t => t.Residents));
        Assert.Equal(human.Population!.Select(t => t.TierId).OrderBy(t => t, StringComparer.Ordinal), human.Population!.Select(t => t.TierId));
        Assert.Equal(sim.State.Players[1].Color, human.Color);
        Assert.Null(human.AiDifficultyId);
        Assert.Equal(sim.State.Players[2].AiDifficultyId, h.Players.Single(p => p.Id == 2).AiDifficultyId);
        Assert.Equal(sim.State.Match.Seed, h.Seed);
        Assert.Equal(sim.State.Match.VictoryConditionId, h.VictoryConditionId);
    }

    [Fact]
    public void Header_WithoutSummary_ReadsAsUnknown()
    {
        // Headers written before the summary fields existed: everything new is null, the save still loads.
        var sim = TestUtil.NewQuickPlay();
        var header = SaveGameSerializer.CreateHeader(sim.State, "old", Created);
        var node = System.Text.Json.Nodes.JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(header, SaveGameSerializer.JsonOptions))!.AsObject();
        node.Remove("seed");
        node.Remove("victoryConditionId");
        foreach (var p in node["players"]!.AsArray())
            foreach (var key in new[] { "color", "aiDifficultyId", "treasury", "settlements", "population" }) p!.AsObject().Remove(key);
        var old = System.Text.Json.JsonSerializer.Deserialize<SaveHeader>(node.ToJsonString(), SaveGameSerializer.JsonOptions)!;
        using var ms = new MemoryStream();
        SaveGameSerializer.Write(ms, old, sim.State);
        ms.Position = 0;
        var read = SaveGameSerializer.ReadHeader(ms);
        Assert.Null(read.Seed);
        Assert.Null(read.VictoryConditionId);
        Assert.All(read.Players, p =>
        {
            Assert.Null(p.Population);
            Assert.Null(p.Treasury);
            Assert.Null(p.Settlements);
            Assert.Null(p.Color);
        });
        ms.Position = 0;
        var (_, state) = SaveGameSerializer.Read(ms, TestUtil.Content);
        Assert.Equal(sim.State.MapId, state.MapId);
    }

    [Fact]
    public void AtomicWrite_OverwritesAndLeavesNoTempFiles()
    {
        var sim = PopulatedSim();
        var path = Path.Combine(_dir, "atomic.save");
        SaveGameSerializer.SaveToFile(sim, path, "first", Created);
        sim.RunTicks(5);
        SaveGameSerializer.SaveToFile(sim, path, "second", Created);
        Assert.Equal(["atomic.save"], Directory.GetFiles(_dir).Select(Path.GetFileName));
        Assert.Equal("second", SaveGameSerializer.ReadHeaderFile(path).SaveName);
    }

    [Fact]
    public void CorruptFile_ThrowsCorrupt()
    {
        var path = Path.Combine(_dir, "bad.save");
        File.WriteAllBytes(path, "not a save"u8.ToArray());
        var ex = Assert.Throws<SaveGameException>(() => SaveGameSerializer.LoadFromFile(path, TestUtil.Content));
        Assert.Equal(SaveErrorKind.Corrupt, ex.Kind);
    }

    [Fact]
    public void TruncatedBody_ThrowsCorrupt()
    {
        var sim = PopulatedSim();
        using var ms = new MemoryStream();
        SaveGameSerializer.Write(ms, SaveGameSerializer.CreateHeader(sim.State, "t", Created), sim.State);
        var bytes = ms.ToArray()[..(int)(ms.Length - 200)];
        var ex = Assert.ThrowsAny<Exception>(() => SaveGameSerializer.Read(new MemoryStream(bytes), TestUtil.Content));
        Assert.True(ex is SaveGameException or EndOfStreamException, ex.GetType().Name);
    }

    [Fact]
    public void NewerFormatVersion_IsIncompatible()
    {
        var sim = TestUtil.NewQuickPlay();
        var header = SaveGameSerializer.CreateHeader(sim.State, "future", Created);
        header.FormatVersion = SaveGameSerializer.CurrentFormatVersion + 1;
        using var ms = new MemoryStream();
        SaveGameSerializer.Write(ms, header, sim.State);
        ms.Position = 0;
        var ex = Assert.Throws<SaveGameException>(() => SaveGameSerializer.Read(ms, TestUtil.Content));
        Assert.Equal(SaveErrorKind.UnsupportedVersion, ex.Kind);
    }

    [Fact]
    public void ContentMismatch_RejectedUnlessAllowed()
    {
        var sim = TestUtil.NewQuickPlay();
        var header = SaveGameSerializer.CreateHeader(sim.State, "mod", Created);
        header.ContentHash = "deadbeef";
        using var ms = new MemoryStream();
        SaveGameSerializer.Write(ms, header, sim.State);
        ms.Position = 0;
        var ex = Assert.Throws<SaveGameException>(() => SaveGameSerializer.Read(ms, TestUtil.Content));
        Assert.Equal(SaveErrorKind.ContentMismatch, ex.Kind);
        ms.Position = 0;
        var (_, state) = SaveGameSerializer.Read(ms, TestUtil.Content, allowContentMismatch: true);
        Assert.Equal(sim.State.MapId, state.MapId);
    }

    [Fact]
    public void StateSnapshotBytes_RoundTrip()
    {
        var sim = PopulatedSim();
        var bytes = SaveGameSerializer.SerializeState(sim.State);
        var back = SaveGameSerializer.DeserializeState(bytes);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(back));
    }
}
