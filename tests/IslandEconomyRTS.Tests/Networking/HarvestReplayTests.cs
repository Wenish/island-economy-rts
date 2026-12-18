using System.Net;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.Networking;

/// <summary>DD-011/DD-012/DD-013 in multiplayer: trees, fields, walking harvest workers, planting and clearing replay
/// identically on the guest replica (full-state checksum, no resync), guest commands are validated by the host,
/// and workers of every player are present in both states.</summary>
public class HarvestReplayTests
{
    private const int Host = 1;
    private const int Guest = 2;
    private const string Grain = "grain";

    private sealed record Setup(GameSimulation Sim, Dictionary<int, (SettlementState S, BuildingState Forester, BuildingState Farm)> Players);

    /// <summary>Two-human multiplayer match; each player founds a settlement with settlers, foresters with grown
    /// trees and a grain farm with ripe fields.</summary>
    private static Setup Build()
    {
        var sim = GameSimulation.CreateNew(TestUtil.Content, TestUtil.TwoHumans(true));
        sim.State.Match.DevMode = true; // ScenarioBuilder funds via dev commands; off again before the session
        var b = new ScenarioBuilder(sim);
        var players = new Dictionary<int, (SettlementState, BuildingState, BuildingState)>();
        foreach (var pid in new[] { Host, Guest })
        {
            var s = b.FoundNearShip(pid, b.FirstShip(pid));
            b.CompleteConstruction();
            // 13 settler houses (78 settlers) unlock the grain farm (75, DD-046); BuildEconomy places foresters with grown trees around them.
            b.BuildEconomy(pid, s, residences: 13, clothChain: false, chapel: false);
            b.UpgradeAllResidences(pid, s);
            var forester = sim.State.Buildings.Values.First(x => x.OwnerId == pid && x.DefId == AiContentIds.Forester);
            var farm = b.Place(pid, s, new SiteRequest("grain_farm", SiteFocus.Ring, RingDistance: 12))!;
            b.CompleteConstruction();
            b.PlantAround(pid, s, farm);
            b.EnsureCoins(pid, 5000);
            players[pid] = (s, forester, farm);
        }
        sim.State.Match.DevMode = false;
        return new Setup(sim, players);
    }

    private static ClientSession Join(HostSession host, InProcessTransport wire)
    {
        var guest = new ClientSession(InProcessTransport.ConnectClient(wire, 1002),
            new ClientSessionOptions { Content = TestUtil.Content, ContentHash = TestUtil.Content.ContentHash });
        guest.Poll();
        host.Poll();
        guest.Poll();
        Assert.NotNull(guest.Replica);
        return guest;
    }

    private static void Same(HostSession host, ClientSession guest) =>
        Assert.Equal(SaveGameSerializer.SerializeStateJson(host.Simulation.State),
            SaveGameSerializer.SerializeStateJson(guest.Replica!.State));

    /// <summary>Tiles in the player's own territory near <paramref name="near"/> on which <paramref name="crop"/>
    /// can be planted (validated like the host does), nearest first.</summary>
    private static List<TilePos> PlantableTiles(GameSimulation sim, int pid, SettlementState s, TilePos near, string? crop, int count)
    {
        var found = new List<(int D, TilePos P)>();
        for (var y = near.Y - 12; y <= near.Y + 12; y++)
        for (var x = near.X - 12; x <= near.X + 12; x++)
        {
            if (!sim.Map.InBounds(x, y) || sim.State.TerritorySettlement[sim.Map.Index(x, y)] != s.Id) continue;
            var p = new TilePos(x, y);
            if (new PlantCommand([p], crop).Validate(sim, pid).Success)
                found.Add((Math.Abs(x - near.X) + Math.Abs(y - near.Y), p));
        }
        return found.OrderBy(f => f.D).ThenBy(f => f.P).Take(count).Select(f => f.P).ToList();
    }

    /// <summary>A natural grown tree (forest terrain, no vegetation entry, not cleared) in the settlement's territory.</summary>
    private static TilePos NaturalTree(GameSimulation sim, int pid, SettlementState s)
    {
        for (var idx = 0; idx < sim.State.TerritorySettlement.Length; idx++)
        {
            if (sim.State.TerritorySettlement[idx] != s.Id || sim.Map.GetTerrain(idx) != TerrainType.Forest) continue;
            if (sim.State.Vegetation.ContainsKey(idx) || sim.State.ClearedForestTiles.Contains(idx)) continue;
            var p = new TilePos(idx % sim.Map.Width, idx / sim.Map.Width);
            if (new ClearVegetationCommand([p]).Validate(sim, pid).Success) return p;
        }
        throw new InvalidOperationException("no natural tree in own territory");
    }

    /// <summary>Settlement stock plus output buffers of the settlement's buildings.</summary>
    private static int Amount(GameSimulation sim, SettlementState s, string resource) =>
        (s.Inventory.TryGetValue(resource, out var n) ? n : 0)
        + sim.State.Buildings.Values.Where(b => b.SettlementId == s.Id)
            .Sum(b => b.OutputStorage.TryGetValue(resource, out var o) ? o : 0);

    /// <summary>A grown tree (planted or natural forest) or a ripe field on the tile.</summary>
    private static bool Grown(GameSimulation sim, int idx) =>
        sim.State.Vegetation.TryGetValue(idx, out var v)
            ? v.IsReady(sim.State.Tick)
            : sim.Map.GetTerrain(idx) == TerrainType.Forest && !sim.State.ClearedForestTiles.Contains(idx);

    private static int Index(GameSimulation sim, TilePos p) => sim.Map.Index(p);

    private static bool HasWorker(GameState state, int ownerId) =>
        state.Buildings.Values.Any(b => b.OwnerId == ownerId && b.HarvestPath is { Count: > 0 });

    [Fact]
    public void Guest_planting_clearing_and_harvest_workers_replay_identically_for_several_cycles()
    {
        var setup = Build();
        var sim = setup.Sim;
        var (guestSettlement, guestForester, guestFarm) = setup.Players[Guest];
        var hostSettlement = setup.Players[Host].S;
        var start = setup.Players.ToDictionary(p => p.Key, p => (Grain: Amount(sim, p.Value.S, Grain), Wood: Amount(sim, p.Value.S, "wood")));

        using var wire = new InProcessTransport();
        using var host = new HostSession(sim, wire, new() { UseReplay = true });
        using var guest = Join(host, wire);

        var treeTiles = PlantableTiles(sim, Guest, guestSettlement, guestForester.Origin, null, 2);
        var fieldTiles = PlantableTiles(sim, Guest, guestSettlement, guestFarm.Origin, Grain, 2);
        var natural = NaturalTree(sim, Guest, guestSettlement);
        var hostTile = PlantableTiles(sim, Host, hostSettlement, setup.Players[Host].Farm.Origin, null, 1);
        Assert.Equal(2, treeTiles.Count);
        Assert.Equal(2, fieldTiles.Count);
        Assert.Single(hostTile);
        var hostVegetation = sim.State.Vegetation.Count;
        var guestCoins = sim.State.Players[Guest].Treasury;

        // Rejected: the guest may not plant on the host's territory.
        guest.SubmitCommand(new PlantCommand(hostTile, null));
        host.Poll();
        host.TickOnce();
        guest.Poll();
        Assert.Equal(new[] { false }, guest.DrainCommandAcks().Select(a => a.Success));
        Assert.Equal(hostVegetation, sim.State.Vegetation.Count);
        Assert.False(sim.State.Vegetation.ContainsKey(Index(sim, hostTile[0])));
        Assert.Equal(guestCoins, sim.State.Players[Guest].Treasury);

        // Accepted: trees, grain fields, then clearing one own field and a natural tree in own territory.
        guest.SubmitCommand(new PlantCommand(treeTiles, null));
        guest.SubmitCommand(new PlantCommand(fieldTiles, Grain));
        host.Poll();
        host.TickOnce();
        guest.Poll();
        guest.SubmitCommand(new ClearVegetationCommand([fieldTiles[1], natural]));
        host.Poll();
        host.TickOnce();
        guest.Poll();
        Assert.Equal(new[] { true, true, true }, guest.DrainCommandAcks().Select(a => a.Success));
        foreach (var t in treeTiles)
            Assert.Equal(Guest, sim.State.Vegetation[Index(sim, t)].OwnerId);
        Assert.Equal(Grain, sim.State.Vegetation[Index(sim, fieldTiles[0])].Crop);
        Assert.False(sim.State.Vegetation.ContainsKey(Index(sim, fieldTiles[1])));
        Assert.Contains(Index(sim, natural), sim.State.ClearedForestTiles);
        Assert.True(sim.State.Players[Guest].Treasury < guestCoins);
        Same(host, guest);

        // Run past grain regrowth (200 s) and tree regrowth (240 s): several fell/harvest/regrow cycles.
        var bothWorkersSeen = false;
        // Every tree/field tile in either player's territory that is grown/ripe now (planted or natural forest).
        var settlementOwner = sim.State.Settlements.Values.ToDictionary(x => x.Id, x => x.OwnerId);
        var plants = new Dictionary<int, (int Owner, string? Crop)>();
        for (var idx = 0; idx < sim.State.TerritorySettlement.Length; idx++)
            if (settlementOwner.TryGetValue(sim.State.TerritorySettlement[idx], out var owner) && Grown(sim, idx))
                plants[idx] = (owner, sim.State.Vegetation.GetValueOrDefault(idx)?.Crop);
        var felledAndRegrown = plants.Keys.ToDictionary(idx => idx, _ => (Gone: false, Back: false));
        for (var i = 0; i < 10_000; i++)
        {
            host.TickOnce();
            guest.Poll();
            if (i % 50 != 0) continue;
            if (!bothWorkersSeen && guest.Replica!.CurrentTick == sim.CurrentTick)
                bothWorkersSeen = HasWorker(sim.State, Guest) && HasWorker(guest.Replica.State, Host);
            foreach (var idx in plants.Keys)
            {
                var (gone, back) = felledAndRegrown[idx];
                if (!Grown(sim, idx)) gone = true;
                else if (gone) back = true;
                felledAndRegrown[idx] = (gone, back);
            }
        }
        guest.Poll();

        Assert.True(bothWorkersSeen, "host and guest replica must both carry the other player's harvest workers");
        foreach (var pid in new[] { Host, Guest })
        foreach (var crop in new[] { null, Grain })
            Assert.True(felledAndRegrown.Any(f => f.Value.Back && plants.GetValueOrDefault(f.Key) == (pid, crop)),
                $"player {pid}: a {crop ?? "tree"} must be harvested and regrow");
        Assert.False(Grown(sim, Index(sim, natural)), "a cleared natural tree stays cleared");
        foreach (var pid in new[] { Host, Guest })
        {
            Assert.True(Amount(sim, setup.Players[pid].S, Grain) > start[pid].Grain, $"player {pid} harvested no grain");
            Assert.True(Amount(sim, setup.Players[pid].S, "wood") > start[pid].Wood, $"player {pid} felled no tree");
        }
        Assert.Equal(sim.CurrentTick, guest.Replica!.CurrentTick);
        Assert.Equal(0, guest.ResyncRequests);
        Same(host, guest);
    }

    [Fact]
    public void Guest_joining_while_workers_are_mid_trip_continues_without_resync()
    {
        var setup = Build();
        var sim = setup.Sim;
        using var wire = new InProcessTransport();
        using var host = new HostSession(sim, wire, new() { UseReplay = true });
        var guard = 0;
        while (!(HasWorker(sim.State, Host) && HasWorker(sim.State, Guest)
                 && sim.State.Buildings.Values.Any(b => b.HarvestPath is { Count: > 0 } && b.ProductionTicks > 0)))
        {
            host.TickOnce();
            Assert.True(++guard < 2000, "workers never left");
        }
        host.TickOnce();
        using var guest = Join(host, wire);
        Same(host, guest);
        Assert.True(HasWorker(guest.Replica!.State, Host));
        for (var i = 0; i < 3000; i++)
        {
            host.TickOnce();
            guest.Poll();
        }
        guest.Poll();
        Assert.Equal(sim.CurrentTick, guest.Replica!.CurrentTick);
        Assert.Equal(0, guest.ResyncRequests);
        Same(host, guest);
    }

    /// <summary>Shorter variant over the TCP (localhost) transport: guest plants and clears, workers run, no resync.</summary>
    [Fact]
    public void Tcp_guest_planting_and_harvest_workers_replay_identically()
    {
        var setup = Build();
        var sim = setup.Sim;
        var (guestSettlement, _, guestFarm) = setup.Players[Guest];
        using var listener = TcpTransport.Listen(0, IPAddress.Loopback);
        using var host = new HostSession(sim, listener, new() { UseReplay = true });
        using var guest = new ClientSession(TcpTransport.Connect("127.0.0.1", listener.LocalPort),
            new ClientSessionOptions { Content = TestUtil.Content, ContentHash = TestUtil.Content.ContentHash });
        PumpUntil(() => guest.Replica is not null, host.Poll, guest.Poll);

        var fields = PlantableTiles(sim, Guest, guestSettlement, guestFarm.Origin, Grain, 2);
        var natural = NaturalTree(sim, Guest, guestSettlement);
        guest.SubmitCommand(new PlantCommand(fields, Grain));
        guest.SubmitCommand(new ClearVegetationCommand([natural]));
        var acks = new List<CommandAck>();
        PumpUntil(() =>
        {
            host.TickOnce();
            acks.AddRange(guest.DrainCommandAcks());
            return acks.Count == 2;
        }, host.Poll, guest.Poll);
        Assert.All(acks, a => Assert.True(a.Success));

        for (var i = 0; i < 2000; i++)
        {
            host.TickOnce();
            if (i % 10 == 0) { host.Poll(); guest.Poll(); }
        }
        PumpUntil(() => guest.Replica!.CurrentTick == sim.CurrentTick, host.Poll, guest.Poll);
        Assert.Equal(Grain, guest.Replica!.State.Vegetation[Index(sim, fields[0])].Crop);
        Assert.Contains(Index(sim, natural), guest.Replica.State.ClearedForestTiles);
        Assert.Equal(0, guest.ResyncRequests);
        Same(host, guest);
    }

    private static void PumpUntil(Func<bool> done, params Action[] pumps)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!done())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("condition not reached");
            foreach (var pump in pumps) pump();
            Thread.Sleep(1);
        }
    }
}
