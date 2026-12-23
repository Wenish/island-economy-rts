using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Builds road tiles (single tile = list of one; drag = <see cref="GridShapes.LPath"/>). Each new
/// tile costs balance.roadCost (coins from the treasury, goods from the tile's settlement). With
/// <see cref="Kind"/> = <see cref="RoadKind.Quay"/> it builds Kai tiles instead: beach only, balance.quayCost
/// (DD-015); normal roads are rejected on beach. DD-093: on river tiles every kind builds its bridge at the
/// bridge's cost (<see cref="RoadTypes.KindOn"/>); the bridge kinds themselves are rejected off rivers. A missing kind
/// in JSON means Road.
/// DD-058: <see cref="RoadKind.Paved"/> and the plazas go on normal land like roads, need their unlock and replace an own
/// land road of another kind at their full cost. Other own existing roads are skipped for free; invalid or unaffordable tiles are skipped and reported as CommandRejected
/// events (Value = tile index). Rejected as a whole only if no new tile can be built.</summary>
[GameCommand("placeRoad")]
public sealed record PlaceRoadCommand(IReadOnlyList<TilePos> Tiles, RoadKind Kind = RoadKind.Road) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (Tiles is null || Tiles.Count == 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "no tiles");
        if (Tiles.Count > PlacementCheck.MaxItems) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "too many tiles");
        if (!Enum.IsDefined(Kind)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "unknown road kind");
        var preview = new PlacementPreview();
        if (PlacementCheck.CheckRoads(sim, playerId, Tiles, preview, Kind)) return CommandResult.Ok;
        return preview.PrimaryReason == CommandRejectReason.None
            ? CommandResult.Fail(CommandRejectReason.InvalidPlacement, "road already exists")
            : CommandResult.Fail(preview.PrimaryReason, preview.Detail);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var preview = new PlacementPreview();
        PlacementCheck.CheckRoads(sim, playerId, Tiles, preview, Kind);
        for (var i = 0; i < preview.Items.Count; i++)
        {
            var item = preview.Items[i];
            if (!item.IsValid)
            {
                sim.Emit(new SimEvent(sim.State.Tick, SimEventType.CommandRejected, playerId)
                {
                    Reason = item.Reason,
                    CommandType = nameof(PlaceRoadCommand),
                    Message = $"tile {item.Origin}",
                    Value = i,
                });
                continue;
            }
            if (preview.Tiles[i].Status == PlacementTileStatus.ExistingRoad) continue;
            var kind = RoadTypes.KindOn(sim.Map.GetTerrain(item.Origin), Kind);
            ConstructionRules.PayCost(sim, playerId, sim.State.Settlements[item.SettlementId], PlacementCheck.RoadCost(sim.Content, kind));
            sim.Grid.AddRoad(item.Origin, playerId, item.SettlementId, kind);
        }
    }
}

/// <summary>Removes own road and Kai tiles (refund: balance.roadRemoveRefundFraction of the tile's own cost,
/// see <see cref="PlacementCheck.RoadCost"/>). Tiles without
/// an own road are ignored. Rejected only if none of the tiles is an own road.</summary>
[GameCommand("removeRoad")]
public sealed record RemoveRoadCommand(IReadOnlyList<TilePos> Tiles) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (Tiles is null || Tiles.Count == 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "no tiles");
        if (Tiles.Count > PlacementCheck.MaxItems) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "too many tiles");
        var preview = new PlacementPreview();
        return PlacementCheck.CheckRemoveRoads(sim, playerId, Tiles, preview)
            ? CommandResult.Ok
            : CommandResult.Fail(preview.PrimaryReason, preview.Detail);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var preview = new PlacementPreview();
        PlacementCheck.CheckRemoveRoads(sim, playerId, Tiles, preview);
        var balance = sim.Content.Balance;
        foreach (var item in preview.Items)
        {
            if (!item.IsValid) continue;
            var road = sim.State.Roads[sim.Map.Index(item.Origin)];
            sim.State.Settlements.TryGetValue(road.SettlementId, out var settlement);
            ConstructionRules.Refund(sim, playerId, settlement, PlacementCheck.RoadCost(sim.Content, road.Kind), balance.RoadRemoveRefundFraction);
            sim.Grid.RemoveRoad(item.Origin);
        }
    }
}
