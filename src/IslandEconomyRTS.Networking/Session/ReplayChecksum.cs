using System.Security.Cryptography;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Networking;

internal static class ReplayChecksum
{
    public static byte[] Compute(GameState state) => SHA256.HashData(SaveGameSerializer.SerializeStateJson(state));
}
