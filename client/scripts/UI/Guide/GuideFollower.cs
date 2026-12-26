using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI.Guide;

/// <summary>DD-130: does exactly what the beginner guide points to, on its suggestions, with ordinary commands. For the tests and the dev
/// pictures of the guide only, a match never uses it. Free of Godot.</summary>
public sealed class GuideFollower(Func<GameSimulation> sim, Func<GuideProgress> guide, int player, Action<string> trouble)
{
    private readonly Action<string> _trouble = trouble;
    private GameSimulation Sim => sim();
    private GuideProgress Guide => guide();

    /// <summary>One step towards <paramref name="target"/>. Called once a second it gets there.</summary>
    public void Do(GuideTarget target)
    {
        var home = Sim.State.Settlements.Values.FirstOrDefault(s => s.OwnerId == player);
        var there = target.Settlement == 0 ? home : Sim.State.Settlements[target.Settlement];
        switch (target.Kind)
        {
            case GuideTargetKind.Found:
                Found(Sim.State.Ships[target.Entity]);
                break;
            case GuideTargetKind.Build:
                var sites = Guide.Sites.Suggest(target.DefId, there!, target.Count);
                if (sites.Count == 0) _trouble($"no suggestion for {target.DefId}");
                foreach (var site in sites)
                {
                    Roads(site.Roads, site.Quays, site.Bridges);
                    Try(new PlaceBuildingCommand(target.DefId, site.Origin, site.Rotation));
                }
                break;
            case GuideTargetKind.Road:
                var building = Sim.State.Buildings[target.Entity];
                if (Guide.Sites.RoadTo(there!, building) is { } road) Roads(road.Roads, road.Quays, road.Bridges);
                break;
            case GuideTargetKind.Unload:
                var ship = Sim.State.Ships[target.Entity];
                if (!Docked(ship, there!)) break;
                foreach (var good in ship.Cargo.Where(c => c.Amount > 0).Select(c => c.Resource!).Distinct().ToList())
                    if (Math.Min(ship.CargoAmount(good), ConstructionRules.FreeCapacity(there!, good)) is > 0 and var amount) Try(new UnloadCargoCommand(ship.Id, good, amount));
                break;
            case GuideTargetKind.LoadShip:
                var trader = Sim.State.Ships[target.Entity];
                if (!Docked(trader, home!)) break;
                var cargo = Guide.Cargo.First(c => c.Good == target.DefId);
                if (Math.Min(cargo.Need - cargo.Have, ConstructionRules.Available(home!, cargo.Good)) is > 0 and var load) Try(new LoadCargoCommand(trader.Id, cargo.Good, load));
                break;
            case GuideTargetKind.Finance:
                Guide.FinanceSeen = true;
                break;
            case GuideTargetKind.BuyOffer:
                Try(new SetTradeOfferCommand(target.Entity, target.DefId, TradeOfferMode.Buy, home!.Capacity, TradeOfferRules.DefaultPrice(Sim.Content, target.DefId, TradeOfferMode.Buy)));
                break;
            case GuideTargetKind.Upgrade:
                Sim.ExecuteNow(player, new UpgradeResidenceCommand(target.Entity)); // rejected until the house is ready
                break;
            case GuideTargetKind.House:
                Guide.Skip(); // Continue
                break;
            case GuideTargetKind.Demolish:
                Try(new DemolishBuildingCommand(target.Entity));
                break;
            case GuideTargetKind.Explore:
                var water = Guide.NextWater!.Value;
                Try(new MoveShipCommand([target.Entity], water.X + 0.5, water.Y + 0.5));
                break;
            case GuideTargetKind.Plant:
                Try(new PlantCommand(Guide.PlantTiles(Sim.State.Buildings[target.Entity]), target.DefId));
                break;
            case GuideTargetKind.Route:
                RouteStopSpec Stop(int settlement, IEnumerable<string> goods, CargoAction action) =>
                    new(RouteStopKind.Settlement, settlement, goods.Select(g => new CargoInstructionSpec(g, action)).ToList());
                var loads = Guide.RouteLoads;
                Try(new CreateTradeRouteCommand("Supplies", loads.GroupBy(l => l.Settlement).Select(l => Stop(l.Key, l.Select(x => x.Good), CargoAction.Load))
                    .Append(Stop(home!.Id, loads.Select(l => l.Good), CargoAction.Unload)).ToList()));
                Try(new AssignShipToRouteCommand(Sim.State.TradeRoutes.Keys.Max(), target.Entity));
                break;
        }
    }

    private void Found(ShipState ship)
    {
        var site = Guide.Sites.Founding(ship);
        if (site is null) _trouble("no place to settle");
        else Try(new FoundSettlementCommand(ship.Id, site.Origin, site.Rotation));
    }

    private bool Docked(ShipState ship, SettlementState s)
    {
        if (MaritimeRules.DockedOwnSettlement(Sim, ship, player)?.Id == s.Id) return true;
        if (ship.Orders.Count == 0) Try(new MoveShipCommand([ship.Id], ship.X, ship.Y, s.Id));
        return false;
    }

    private void Roads(IReadOnlyList<TilePos> roads, IReadOnlyList<TilePos> quays, IReadOnlyList<TilePos> bridges)
    {
        if (roads.Count > 0) Try(new PlaceRoadCommand(roads));
        if (quays.Count > 0) Try(new PlaceRoadCommand(quays, RoadKind.Quay));
        if (bridges.Count > 0) Try(new PlaceRoadCommand(bridges, RoadKind.Bridge));
    }

    private void Try(IGameCommand command)
    {
        var result = Sim.ExecuteNow(player, command);
        if (!result.Success) _trouble($"{command.GetType().Name} {result.Reason} {result.Detail}");
    }
}
