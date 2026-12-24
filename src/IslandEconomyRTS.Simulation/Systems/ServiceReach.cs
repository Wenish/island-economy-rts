using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>A building in the reach of a service building. <see cref="SharesRoad"/> false: it is not served because no
/// road network connects the two.</summary>
public readonly record struct ReachedBuilding(int BuildingId, bool SharesRoad);

/// <summary>DD-099: reach of service buildings (Marketplace, chapel, fire station, doctor and so on). The reach is a circle around
/// the footprint centre and contains every tile whose centre lies within serviceRadius. A building is in reach as
/// soon as one of its tiles is. All distances are squared, in doubled integer coordinates (exact).</summary>
public static class ServiceReach
{
    /// <summary>Squared service radius, to compare with <see cref="DistanceSquared"/>.</summary>
    public static long RadiusSquared(BuildingDefinition def) => 4L * def.ServiceRadius * def.ServiceRadius;

    /// <summary>Squared distance from a doubled point to the nearest tile centre of a footprint.</summary>
    public static long DistanceSquared(int x2, int y2, TilePos origin, int width, int height)
    {
        var dx = Axis(x2, origin.X, width);
        var dy = Axis(y2, origin.Y, height);
        return dx * dx + dy * dy;
    }

    // Tile centres have odd doubled coordinates: an even point inside the footprint lies between two of them.
    private static long Axis(int point, int origin, int size)
    {
        var first = 2 * origin + 1;
        var last = 2 * (origin + size) - 1;
        return point < first ? first - point : point > last ? point - last : (point & 1) == 0 ? 1 : 0;
    }

    /// <summary>True if one tile of <paramref name="target"/> lies in the reach of the service footprint.</summary>
    public static bool Touches(BuildingDefinition service, TilePos origin, int rotation, BuildingDefinition targetDef, TilePos target, int targetRotation)
    {
        var (w, h) = Footprint.RotatedSize(service.Footprint.Width, service.Footprint.Height, rotation);
        var (tw, th) = Footprint.RotatedSize(targetDef.Footprint.Width, targetDef.Footprint.Height, targetRotation);
        return DistanceSquared(2 * origin.X + w, 2 * origin.Y + h, target, tw, th) <= RadiusSquared(service);
    }

    /// <summary>True if the service building affects this kind of building: residences, for the fire station everything that burns.</summary>
    public static bool Affects(GameSimulation sim, BuildingDefinition service, BuildingDefinition target) =>
        target.IsResidence || (service.ServiceId == sim.Content.Balance.FireStationServiceId && FireRules.IsFlammable(target));

    /// <summary>Buildings of the settlement that <paramref name="service"/> (placed, planned or only previewed) reaches,
    /// in ascending id. Houses under construction count, ruins do not. Read only, for the client.</summary>
    public static void Collect(GameSimulation sim, BuildingDefinition def, BuildingState service, List<ReachedBuilding> into)
    {
        into.Clear();
        if (def.ServiceId is null || def.ServiceRadius <= 0 || service.SettlementId == 0) return;
        var networks = new List<int>();
        var others = new List<int>();
        EconomyUtil.CollectNetworks(sim, def, service, networks);
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.SettlementId != service.SettlementId || b.IsRuin || b.Id == service.Id) continue;
            var target = sim.Content.FindBuilding(b.DefId);
            if (target is null || !Affects(sim, def, target)) continue;
            if (!Touches(def, service.Origin, service.Rotation, target, b.Origin, b.Rotation)) continue;
            EconomyUtil.CollectNetworks(sim, target, b, others);
            into.Add(new ReachedBuilding(b.Id, networks.Exists(others.Contains)));
        }
    }
}
