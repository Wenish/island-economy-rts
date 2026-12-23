using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>DD-058: per-kind road rules (cost, unlock, speed). Plain roads, Kai and wooden bridges have speed 100 %.
/// DD-093: every road kind crosses rivers on its own bridge kind (<see cref="KindOn"/>).</summary>
public static class RoadTypes
{
    /// <summary>Data of a paved road or plaza, null for the other kinds. Stone bridges share name, speed and unlock of
    /// their surface; their cost is balance.stoneBridgeCost (<see cref="PlacementCheck.RoadCost"/>).</summary>
    public static RoadTypeDefinition? Definition(BalanceDefinition balance, RoadKind kind) => kind switch
    {
        RoadKind.Paved or RoadKind.PavedBridge => balance.PavedRoad,
        RoadKind.Plaza1 or RoadKind.PlazaBridge => balance.Plaza1,
        RoadKind.Plaza2 => balance.Plaza2,
        RoadKind.Plaza3 => balance.Plaza3,
        _ => null,
    };

    /// <summary>Kinds built on normal land (grass, forest): the plain road and its paved surfaces.</summary>
    public static bool IsLand(RoadKind kind) => kind is RoadKind.Road or RoadKind.Paved or RoadKind.Plaza1 or RoadKind.Plaza2 or RoadKind.Plaza3;

    /// <summary>Kinds built on river tiles only.</summary>
    public static bool IsBridge(RoadKind kind) => kind is RoadKind.Bridge or RoadKind.PavedBridge or RoadKind.PlazaBridge;

    /// <summary>Paved road or plaza, or a stone bridge of one of them.</summary>
    public static bool IsFast(RoadKind kind) => kind is RoadKind.Paved or RoadKind.Plaza1 or RoadKind.Plaza2 or RoadKind.Plaza3
        or RoadKind.PavedBridge or RoadKind.PlazaBridge;

    /// <summary>DD-093: what a road of <paramref name="kind"/> becomes on <paramref name="terrain"/>. On a river roads and
    /// Kai turn into a wooden bridge, paved roads and plazas into a stone bridge; elsewhere the kind stays.</summary>
    public static RoadKind KindOn(TerrainType terrain, RoadKind kind) => !TerrainInfo.IsRiver(terrain) ? kind : kind switch
    {
        RoadKind.Road or RoadKind.Quay => RoadKind.Bridge,
        RoadKind.Paved => RoadKind.PavedBridge,
        RoadKind.Plaza1 or RoadKind.Plaza2 or RoadKind.Plaza3 => RoadKind.PlazaBridge,
        _ => kind,
    };

    /// <summary>Movement speed on this kind in percent (100 = plain road).</summary>
    public static int SpeedPercent(BalanceDefinition balance, RoadKind kind) =>
        Definition(balance, kind) is { } d ? Math.Max(100, (int)Math.Round(d.SpeedFactor * 100)) : 100;

    public static bool IsUnlocked(GameSimulation sim, int playerId, RoadKind kind) =>
        Definition(sim.Content.Balance, kind)?.Unlock is not { } u
        || ConstructionRules.PlayerResidentsAtOrAbove(sim, playerId, u.TierId) >= u.MinResidents;
}
