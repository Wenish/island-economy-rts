using System.Security.Cryptography;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Tests.Networking;

public sealed class ReplayChecksumTests
{
    [Fact]
    public void Streamed_checksum_equals_hash_of_the_state_json()
    {
        var sim = MatchFactory.Create(TestUtil.Content, MatchConfigs.AiOnly(2, seed: 5));
        sim.RunTicks(600);
        Assert.Equal(SHA256.HashData(SaveGameSerializer.SerializeStateJson(sim.State)), ReplayChecksum.Compute(sim.State));
    }

    /// <summary>Equal states agree in every part, and a difference anywhere shows in at least one.</summary>
    [Fact]
    public void Parts_cover_the_whole_state()
    {
        const int parts = 10;
        var sim = MatchFactory.Create(TestUtil.Content, MatchConfigs.AiOnly(3, seed: 5));
        sim.RunTicks(4000);
        var json = SaveGameSerializer.SerializeStateJson(sim.State);
        byte[][] All(GameState s) => Enumerable.Range(0, parts).Select(p => ReplayChecksum.Compute(s, p, parts)).ToArray();
        GameState Copy() => SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State));
        var expected = All(sim.State);
        Assert.Equal(expected, All(Copy()));

        void Differs(Action<GameState> change)
        {
            var copy = Copy();
            change(copy);
            Assert.NotEqual(json, SaveGameSerializer.SerializeStateJson(copy));
            Assert.Single(All(copy).Zip(expected), p => !p.First.AsSpan().SequenceEqual(p.Second));
        }
        Differs(s => s.Players[1].Treasury++);
        Differs(s => s.Tick++);
        Differs(s => s.NextEntityId++);
        Differs(s => s.Buildings.Values.Last().OwnerId++);
        Differs(s => s.Roads.Values.First().OwnerId++);
        Differs(s => s.TerritorySettlement[^1]++);
        Differs(s => s.Ships.Values.First().X += 0.25);
        Differs(s => s.Rng.NextUInt());
    }
}
