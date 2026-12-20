using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>DD-056: finite ore mountains and mine upgrades. Every iron mountain holds an ore reserve (small or large
/// by its rock tiles, balance.json) that all finite mines on it share; each finished cycle takes its output from the
/// reserve and at 0 those mines are <see cref="ProductionStatus.Depleted"/>. A mine upgrades in place
/// (<see cref="BuildingDefinition.UpgradesTo"/>): the large mine adds half of the original reserve once per mountain,
/// the deep mine (only on an exhausted mountain) mines without limit.</summary>
public static class MineRules
{
    public static Mountain? MountainAt(GameSimulation sim, TilePos tile) => MountainIndex.For(sim.Map).At(tile, sim.Map);

    /// <summary>Reserve a mountain starts with (tons).</summary>
    public static int OriginalReserve(GameSimulation sim, Mountain mountain)
    {
        var balance = sim.Content.Balance;
        return mountain.Tiles.Count >= balance.LargeMountainMinTiles ? balance.LargeMountainReserve : balance.SmallMountainReserve;
    }

    /// <summary>Ore left in the mountain; a mountain without saved state is still full.</summary>
    public static int Remaining(GameSimulation sim, Mountain mountain) =>
        sim.State.MineReserves.TryGetValue(mountain.Key, out var r) ? r.Remaining : OriginalReserve(sim, mountain);

    private static MineReserveState Reserve(GameSimulation sim, Mountain mountain)
    {
        if (!sim.State.MineReserves.TryGetValue(mountain.Key, out var r))
            sim.State.MineReserves[mountain.Key] = r = new MineReserveState { Remaining = OriginalReserve(sim, mountain) };
        return r;
    }

    /// <summary>Ore left under a finite mine, or null for unlimited mines and other buildings.</summary>
    public static int? RemainingFor(GameSimulation sim, BuildingDefinition def, BuildingState b) =>
        def.Mining is { Finite: true } && MountainAt(sim, b.Origin) is { } m ? Remaining(sim, m) : null;

    /// <summary>True if the mine draws from a mountain without ore.</summary>
    public static bool IsDepleted(GameSimulation sim, BuildingDefinition def, BuildingState b) => RemainingFor(sim, def, b) <= 0;

    /// <summary>Takes one cycle's output from the mountain. False (nothing taken) when it is exhausted.</summary>
    public static bool TryExtract(GameSimulation sim, BuildingDefinition def, BuildingState b, int amount)
    {
        if (def.Mining is not { Finite: true } || MountainAt(sim, b.Origin) is not { } m) return true;
        var r = Reserve(sim, m);
        if (r.Remaining <= 0) return false;
        r.Remaining = Math.Max(0, r.Remaining - amount);
        if (r.Remaining == 0) EmitDepleted(sim, m, b);
        return true;
    }

    /// <summary>DD-064: tells every player with a finite mine on the mountain (once each, lowest mine id).</summary>
    private static void EmitDepleted(GameSimulation sim, Mountain mountain, BuildingState last)
    {
        var mines = new SortedDictionary<int, int> { [last.OwnerId] = last.Id };
        foreach (var tile in mountain.Tiles)
        {
            var id = sim.Grid.BuildingAt(sim.Map.PosOf(tile));
            if (id == 0 || !sim.State.Buildings.TryGetValue(id, out var b) || b.Origin != sim.Map.PosOf(tile)) continue;
            if (sim.Content.FindBuilding(b.DefId)?.Mining is not { Finite: true }) continue;
            if (!mines.TryGetValue(b.OwnerId, out var known) || (b.OwnerId != last.OwnerId && b.Id < known)) mines[b.OwnerId] = b.Id;
        }
        foreach (var (owner, mineId) in mines)
            sim.Emit(new SimEvent(sim.State.Tick, SimEventType.MineDepleted, owner) { EntityId = mineId, Message = sim.State.Buildings.TryGetValue(mineId, out var mb) ? mb.DefId : null });
    }

    /// <summary>Mines of <paramref name="kind"/> (any player, also under construction) standing on the mountain.</summary>
    public static int CountMines(GameSimulation sim, Mountain mountain, DepositKind kind)
    {
        var n = 0;
        foreach (var tile in mountain.Tiles)
        {
            var id = sim.Grid.BuildingAt(sim.Map.PosOf(tile));
            if (id != 0 && sim.State.Buildings.TryGetValue(id, out var b) && b.Origin == sim.Map.PosOf(tile)
                && sim.Content.FindBuilding(b.DefId)?.Mining?.Deposit == kind) n++;
        }
        return n;
    }

    /// <summary>False if a new mine at <paramref name="origin"/> would stand on an exhausted mountain (finite mines)
    /// or on a mountain with its mine limit reached.</summary>
    public static bool HasRoom(GameSimulation sim, MiningRequirement mining, TilePos origin)
    {
        if (MountainAt(sim, origin) is not { } m) return true;
        if (mining.Finite && Remaining(sim, m) <= 0) return false;
        return mining.MaxPerMountain <= 0 || CountMines(sim, m, mining.Deposit) < mining.MaxPerMountain;
    }

    /// <summary>Definition the building upgrades into, or null.</summary>
    public static BuildingDefinition? UpgradeTarget(GameSimulation sim, BuildingState b) =>
        sim.Content.FindBuilding(b.DefId)?.UpgradesTo is { } id ? sim.Content.FindBuilding(id) : null;

    /// <summary>Checks an upgrade of an own mine (ownership is checked by the command). Order: state, target, unlock,
    /// exhausted reserve (deep mine), coins, goods.</summary>
    public static CommandResult CheckUpgrade(GameSimulation sim, int playerId, BuildingState b)
    {
        if (b.Construction != ConstructionState.Completed || b.IsRuin || b.FireTicks > 0)
            return CommandResult.Fail(CommandRejectReason.InvalidState, "building is not ready");
        if (UpgradeTarget(sim, b) is not { } next) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "no upgrade available");
        if (!ConstructionRules.IsUnlocked(sim, playerId, next))
            return CommandResult.Fail(CommandRejectReason.NotUnlocked, $"needs {next.Unlock!.MinResidents} {next.Unlock.TierId}");
        if (next.Mining is { RequiresDepleted: true } && MountainAt(sim, b.Origin) is { } m && Remaining(sim, m) > 0)
            return CommandResult.Fail(CommandRejectReason.InvalidState, "the mountain still holds ore");
        if (!sim.State.Players.TryGetValue(playerId, out var player) || player.Treasury < next.BuildCost.Coins)
            return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        if (!sim.State.Settlements.TryGetValue(b.SettlementId, out var s))
            return CommandResult.Fail(CommandRejectReason.InvalidState, "no settlement");
        foreach (var g in next.BuildCost.Goods)
            if (ConstructionRules.Available(s, g.Resource) < g.Amount)
                return CommandResult.Fail(CommandRejectReason.InsufficientResources, g.Resource);
        return CommandResult.Ok;
    }

    /// <summary>Pays the target's build cost and swaps the definition in place (validated before).</summary>
    public static void Upgrade(GameSimulation sim, int playerId, BuildingState b)
    {
        var next = UpgradeTarget(sim, b)!;
        ConstructionRules.PayCost(sim, playerId, sim.State.Settlements[b.SettlementId], next.BuildCost);
        b.DefId = next.Id;
        if (next.Mining is { ReserveBonus: > 0 } mining && MountainAt(sim, b.Origin) is { } m)
        {
            var r = Reserve(sim, m);
            if (!r.Expanded)
            {
                r.Remaining += (int)Math.Round(OriginalReserve(sim, m) * mining.ReserveBonus);
                r.Expanded = true;
            }
        }
    }
}
