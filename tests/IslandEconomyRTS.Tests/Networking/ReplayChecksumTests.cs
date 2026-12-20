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
}
