using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>DD-058: per-kind road rules (cost, unlock, speed). Plain roads, Kai and bridges have speed 100 %.</summary>
public static class RoadTypes
{
    /// <summary>Data of a paved road or plaza, null for the other kinds.</summary>
    public static RoadTypeDefinition? Definition(BalanceDefinition balance, RoadKind kind) => kind switch
    {
        RoadKind.Paved => balance.PavedRoad,
        RoadKind.Plaza1 => balance.Plaza1,
        RoadKind.Plaza2 => balance.Plaza2,
        RoadKind.Plaza3 => balance.Plaza3,
        _ => null,
    };

    /// <summary>Kinds built on normal land (grass, forest): the plain road and its paved surfaces.</summary>
    public static bool IsLand(RoadKind kind) => kind is RoadKind.Road or RoadKind.Paved or RoadKind.Plaza1 or RoadKind.Plaza2 or RoadKind.Plaza3;

    /// <summary>Paved road or plaza.</summary>
    public static bool IsFast(RoadKind kind) => kind is RoadKind.Paved or RoadKind.Plaza1 or RoadKind.Plaza2 or RoadKind.Plaza3;

    /// <summary>Movement speed on this kind in percent (100 = plain road).</summary>
    public static int SpeedPercent(BalanceDefinition balance, RoadKind kind) =>
        Definition(balance, kind) is { } d ? Math.Max(100, (int)Math.Round(d.SpeedFactor * 100)) : 100;

    public static bool IsUnlocked(GameSimulation sim, int playerId, RoadKind kind) =>
        Definition(sim.Content.Balance, kind)?.Unlock is not { } u
        || ConstructionRules.PlayerResidentsAtOrAbove(sim, playerId, u.TierId) >= u.MinResidents;
}
