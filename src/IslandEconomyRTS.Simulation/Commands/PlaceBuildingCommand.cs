using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Places one building on the grid (DD-001). Rules: <see cref="PlacementCheck.CheckBuilding"/>
/// (tiles, territory, coast, fertility, natural resource, unlock, limit, costs). Costs are paid on placement
/// from the island inventory + treasury; buildings with a build time start under construction.</summary>
[GameCommand("placeBuilding")]
public sealed record PlaceBuildingCommand(string BuildingId, TilePos Origin, int Rotation = 0) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var preview = new PlacementPreview();
        return PlacementCheck.CheckBuilding(sim, playerId, BuildingId, Origin, Rotation, preview)
            ? CommandResult.Ok
            : CommandResult.Fail(preview.PrimaryReason, preview.Detail);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var preview = new PlacementPreview();
        if (!PlacementCheck.CheckBuilding(sim, playerId, BuildingId, Origin, Rotation, preview)) return;
        BuildingPlacement.Place(sim, playerId, BuildingId, preview.Items[0]);
    }
}

/// <summary>Places several footprints of the same building in one command (residence rectangle drag; origins
/// from <see cref="GridShapes.RectangleFill"/>). Items are validated in order against the live state, so
/// costs accumulate and later items see earlier ones. Partial success: valid items are built, each failed
/// item emits a CommandRejected event (Value = item index). Rejected as a whole only if no item is valid.</summary>
[GameCommand("placeBuildings")]
public sealed record PlaceBuildingsCommand(string BuildingId, IReadOnlyList<TilePos> Origins, int Rotation = 0) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (Origins is null || Origins.Count == 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "no items");
        if (Origins.Count > PlacementCheck.MaxItems) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "too many items");
        var preview = new PlacementPreview();
        return PlacementCheck.CheckBuildings(sim, playerId, BuildingId, Origins, Rotation, preview)
            ? CommandResult.Ok
            : CommandResult.Fail(preview.PrimaryReason, preview.Detail);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var preview = new PlacementPreview();
        PlacementCheck.CheckBuildings(sim, playerId, BuildingId, Origins, Rotation, preview);
        var placed = 0;
        for (var i = 0; i < preview.Items.Count; i++)
        {
            var item = preview.Items[i];
            if (item.IsValid)
            {
                // The batch check already accounted for earlier items' tiles and costs.
                BuildingPlacement.Place(sim, playerId, BuildingId, item);
                placed++;
            }
            else
            {
                sim.Emit(new SimEvent(sim.State.Tick, SimEventType.CommandRejected, playerId)
                {
                    Reason = item.Reason,
                    CommandType = nameof(PlaceBuildingsCommand),
                    Message = $"item {i} at {item.Origin}",
                    Value = i,
                });
            }
        }
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.Notification, playerId)
        {
            CommandType = nameof(PlaceBuildingsCommand),
            Message = $"placed {placed}/{preview.Items.Count}",
            Value = placed,
        });
    }
}

internal static class BuildingPlacement
{
    public static void Place(GameSimulation sim, int playerId, string buildingId, PlacementItem item)
    {
        var def = sim.Content.GetBuilding(buildingId);
        var settlement = sim.State.Settlements[item.SettlementId];
        ConstructionRules.PayCost(sim, playerId, settlement, def.BuildCost);
        ConstructionRules.CreateBuilding(sim, def, playerId, settlement.Id, item.Origin, item.Rotation);
    }
}
