using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>DD-011: plants trees (<see cref="Crop"/> null) or crop fields on tiles (single tile, drag, any list).
/// Each tile costs balance.treePlantCost or the crop's plantCost (coins from the treasury, goods from the tile's
/// settlement) and starts growing: grown/ripe after balance.treeGrowthSeconds / the crop's growthSeconds (DD-057:
/// longer on brown soil, <see cref="SoilRules.GrowthSeconds(GameSimulation, int, string?)"/>). Invalid
/// or unaffordable tiles are skipped and reported as CommandRejected events (Value = tile list index). Rejected as
/// a whole only if no tile can be planted. Rules: <see cref="PlacementCheck.CheckPlanting"/>.</summary>
[GameCommand("plant")]
public sealed record PlantCommand(IReadOnlyList<TilePos> Tiles, string? Crop) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (Tiles is null || Tiles.Count == 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "no tiles");
        if (Tiles.Count > PlacementCheck.MaxItems) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "too many tiles");
        var preview = new PlacementPreview();
        return PlacementCheck.CheckPlanting(sim, playerId, Tiles, Crop, preview)
            ? CommandResult.Ok
            : CommandResult.Fail(preview.PrimaryReason, preview.Detail);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var preview = new PlacementPreview();
        PlacementCheck.CheckPlanting(sim, playerId, Tiles, Crop, preview);
        var cost = PlacementCheck.PlantCost(sim.Content, Crop);
        for (var i = 0; i < preview.Items.Count; i++)
        {
            var item = preview.Items[i];
            if (!item.IsValid)
            {
                sim.Emit(new SimEvent(sim.State.Tick, SimEventType.CommandRejected, playerId)
                {
                    Reason = item.Reason,
                    CommandType = nameof(PlantCommand),
                    Message = $"tile {item.Origin}",
                    Value = i,
                });
                continue;
            }
            ConstructionRules.PayCost(sim, playerId, sim.State.Settlements[item.SettlementId], cost);
            var growthSeconds = SoilRules.GrowthSeconds(sim, sim.Map.Index(item.Origin), Crop);
            sim.Grid.Plant(item.Origin, Crop, playerId, sim.State.Tick + SimTime.SecondsToTicks(growthSeconds));
        }
    }
}

/// <summary>DD-011/DD-012: removes own planted trees and fields and natural trees in own territory (no refund).
/// Other tiles are ignored. Rejected only if no tile can be cleared. A cleared forest tile stays cleared until a
/// tree is planted there. Rules: <see cref="PlacementCheck.CanClearVegetation"/>.</summary>
[GameCommand("clearVegetation")]
public sealed record ClearVegetationCommand(IReadOnlyList<TilePos> Tiles) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (Tiles is null || Tiles.Count == 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "no tiles");
        if (Tiles.Count > PlacementCheck.MaxItems) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "too many tiles");
        var preview = new PlacementPreview();
        return PlacementCheck.CheckClearVegetation(sim, playerId, Tiles, preview)
            ? CommandResult.Ok
            : CommandResult.Fail(preview.PrimaryReason, preview.Detail);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var preview = new PlacementPreview();
        PlacementCheck.CheckClearVegetation(sim, playerId, Tiles, preview);
        foreach (var item in preview.Items)
            if (item.IsValid) sim.Grid.RemoveVegetation(sim.Map.Index(item.Origin));
    }
}
