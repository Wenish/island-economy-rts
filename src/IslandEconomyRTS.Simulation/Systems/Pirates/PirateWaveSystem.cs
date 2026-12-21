using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>DD-069 pipeline step after naval combat: pirate waves, nest founding, nest destruction and returns
/// (docs/design/PirateSystem.md, "Aktivierung", "Welle", "Nest", "Zerstörung", "Neugründung", "Mehrere Piratencrews").
/// Crews in list order (-1, -2, ...).
/// <list type="bullet">
/// <item>Arrival: the first waiting crew comes once a player has activation.minResidents residents, minSeconds have
/// passed and staggerSeconds have passed since the latest wave of any crew; a returning crew at its NextWaveTick; the
/// debug spawn (<see cref="PirateCrewState.ArrivalRequested"/>) skips all of that. The wave starts at the map edge
/// nearest to its nest site, else at the nearest open sea of its water body (<see cref="PirateNestRules.SpawnPoint"/>),
/// with the documented ships, mounted cannons, cargo (in the settler ships) and treasury. Without a site the crew keeps
/// waiting, records <see cref="PirateCrewState.NoSiteReason"/> and emits <see cref="SimEventType.PirateNoNestSite"/>
/// once per attempt (every <see cref="NoSiteRetrySeconds"/>).</item>
/// <item>Founding: without a nest, a crew ship carrying the Kontor goods (the settler ship first) sails to the site
/// and founds the nest when the founding rules pass and the treasury pays the Kontor. A failed site is replaced after
/// <see cref="SiteRetrySeconds"/>.</item>
/// <item>Destruction: a fallen nest (<see cref="PirateNestRules.IsNestDown"/>) is destroyed with its bounty. Without a
/// nest and without ships the wave is defeated: Always or fewer defeats than the limit → Returning after
/// returnDelaySeconds, else Defeated. The revier and the players' intel of the crew are reset.</item>
/// </list></summary>
public sealed class PirateWaveSystem : ISimulationSystem
{
    /// <summary>Delay before a crew looks for another site after one failed (or after no site was found).</summary>
    public const double SiteRetrySeconds = 5;
    /// <summary>Delay before the natural trigger retries when no nest site exists.</summary>
    public const double NoSiteRetrySeconds = 60;

    private readonly PlacementPreview _preview = new();

    public string Name => "PirateWaves";

    public void Update(GameSimulation sim)
    {
        if (!sim.State.Match.PiratesEnabled || sim.State.PirateCrews.Count == 0) return;
        var waitingSeen = false;
        foreach (var crew in sim.State.PirateCrews)
        {
            switch (crew.Status)
            {
                case PirateCrewStatus.Waiting:
                    if (crew.ArrivalRequested || (!waitingSeen && FirstWaveDue(sim, crew))) TryArrive(sim, crew);
                    waitingSeen = true;
                    break;
                case PirateCrewStatus.Returning:
                    if (crew.ArrivalRequested || sim.State.Tick >= crew.NextWaveTick) TryArrive(sim, crew);
                    break;
                case PirateCrewStatus.Active:
                    StepActive(sim, crew);
                    break;
            }
        }
    }

    private static bool FirstWaveDue(GameSimulation sim, PirateCrewState crew)
    {
        var state = sim.State;
        if (!SimTime.IsDue(state.Tick, SimConstants.TicksPerSecond) || state.Tick < crew.NextWaveTick) return false;
        var a = sim.Content.Pirates.Activation;
        if (state.Tick < SimTime.SecondsToTicks(a.MinSeconds)) return false;
        long lastWave = 0;
        foreach (var other in state.PirateCrews) lastWave = Math.Max(lastWave, other.LastWaveTick);
        if (lastWave > 0 && state.Tick < lastWave + SimTime.SecondsToTicks(a.StaggerSeconds)) return false;
        foreach (var player in state.Players.Values)
            if (PopulationRules.PlayerResidents(sim, player.Id) >= a.MinResidents) return true;
        return false;
    }

    private void TryArrive(GameSimulation sim, PirateCrewState crew)
    {
        var state = sim.State;
        var returning = crew.Status == PirateCrewStatus.Returning;
        TilePos spawn = default;
        var site = PirateNestRules.ChooseSite(sim, crew, s =>
        {
            if (PirateNestRules.SpawnPoint(sim, s.Water) is not { } at) return false;
            spawn = at;
            return true;
        }, out var reason);
        crew.ArrivalRequested = false;
        crew.NoSiteReason = reason;
        if (site is not { } found)
        {
            crew.NextWaveTick = state.Tick + SimTime.SecondsToTicks(NoSiteRetrySeconds);
            sim.Emit(new SimEvent(state.Tick, SimEventType.PirateNoNestSite, 0) { Value = crew.Id, Message = reason.ToString() });
            return;
        }

        MarkArrived(sim, crew, SpawnWave(sim, crew, found, spawn), returning);
    }

    /// <summary>Dev scenario shortcut: the crew's wave arrives now, about <paramref name="approachTiles"/> from its nest
    /// site on the way from the map edge (instead of at the edge), so the nest forms within a minute or two. Returns the
    /// founder, or null without a site.</summary>
    internal static ShipState? ArriveNear(GameSimulation sim, PirateCrewState crew, int approachTiles)
    {
        TilePos edge = default;
        var site = PirateNestRules.ChooseSite(sim, crew, s =>
        {
            if (PirateNestRules.SpawnPoint(sim, s.Water) is not { } e) return false;
            edge = e;
            return true;
        });
        if (site is not { } found) return null;
        var nav = WaterNavigation.For(sim);
        var dx = edge.X - found.Water.X;
        var dy = edge.Y - found.Water.Y;
        var len = Math.Max(1.0, Math.Sqrt(dx * dx + dy * dy));
        var t = Math.Min(1.0, approachTiles / len);
        var near = new TilePos(found.Water.X + (int)Math.Round(dx * t), found.Water.Y + (int)Math.Round(dy * t));
        var spawn = nav.NearestNavigable(near, 8, nav.ComponentOf(found.Water)) ?? edge;
        var settler = SpawnWave(sim, crew, found, spawn);
        crew.ArrivalRequested = false;
        MarkArrived(sim, crew, settler, returning: false);
        return settler;
    }

    private static void MarkArrived(GameSimulation sim, PirateCrewState crew, ShipState settler, bool returning)
    {
        var state = sim.State;
        crew.Status = PirateCrewStatus.Active;
        crew.LastWaveTick = state.Tick;
        crew.NextWaveTick = 0;
        sim.Emit(new SimEvent(state.Tick, SimEventType.PirateWaveArrived, 0)
        {
            EntityId = settler.Id,
            Value = crew.Id,
            Message = returning ? "return" : null,
        });
    }

    /// <summary>Creates the wave's ships at <paramref name="spawn"/> (settler ships first, then pirate ships, in formation),
    /// mounts the cannons, loads the start cargo into the settler ships, pays the treasury and sends everyone to the site.
    /// Returns the first settler ship (the founder).</summary>
    internal static ShipState SpawnWave(GameSimulation sim, PirateCrewState crew, PirateNestSite site, TilePos spawn)
    {
        var state = sim.State;
        var wave = sim.Content.Pirates.Wave;
        var settlerDef = sim.Content.GetShip(wave.SettlerShipId);
        var pirateDef = sim.Content.GetShip(wave.PirateShipId);
        var nav = WaterNavigation.For(sim);
        var component = nav.ComponentOf(site.Water);
        var rotation = Math.Atan2(site.Water.Y - spawn.Y, site.Water.X - spawn.X);

        var ships = new List<ShipState>();
        var used = new HashSet<TilePos>();
        var slot = 0;
        for (var k = 0; k < wave.SettlerShips + wave.PirateShips; k++)
        {
            var def = k < wave.SettlerShips ? settlerDef : pirateDef;
            var at = FormationTile(sim, nav, spawn, slot++, component);
            for (var tries = 0; used.Contains(at) && tries < 16; tries++) at = FormationTile(sim, nav, spawn, slot++, component);
            used.Add(at);
            var ship = GameSimulation.CreateShip(state, def, crew.Id, at.X + 0.5, at.Y + 0.5, rotation);
            if (k >= wave.SettlerShips) ship.MountedCannons = wave.MountedCannonsPerShip;
            ships.Add(ship);
        }

        var mounted = wave.PirateShips * wave.MountedCannonsPerShip;
        foreach (var c in wave.Cargo)
        {
            var left = c.Resource == NavalCombatSystem.CannonResourceId ? c.Amount - mounted : c.Amount;
            foreach (var ship in ships)
            {
                if (left <= 0) break;
                left -= MaritimeRules.AddCargo(ship, sim.Content.GetShip(ship.DefId), c.Resource, left);
            }
        }
        crew.Treasury += wave.Treasury;

        crew.HasSite = true;
        crew.SiteX = site.Origin.X;
        crew.SiteY = site.Origin.Y;
        crew.SiteRotation = site.Rotation;
        crew.FounderShipId = ships[0].Id;
        crew.NextSiteSearchTick = 0;
        (crew.RevierX, crew.RevierY) = PirateNestRules.SiteCentre(sim, site);
        crew.HasRevier = true;
        PirateRevier.Recompute(sim, crew, site.IslandIndex, announce: false);
        for (var k = 0; k < ships.Count; k++)
        {
            var target = FormationTile(sim, nav, site.Water, k, component);
            MaritimeRules.IssueOrder(sim, ships[k], new ShipOrder { Kind = ShipOrderKind.Move, TargetX = target.X + 0.5, TargetY = target.Y + 0.5 }, append: false);
        }
        return ships[0];
    }

    private static TilePos FormationTile(GameSimulation sim, WaterNavigation nav, TilePos centre, int k, int component)
    {
        var (ox, oy) = MaritimeRules.FormationOffset(k);
        var t = new TilePos(
            Mirror(centre.X, (int)Math.Round(ox), sim.Map.Width),
            Mirror(centre.Y, (int)Math.Round(oy), sim.Map.Height));
        return nav.NearestNavigable(t, 3, component) ?? centre;
    }

    /// <summary>Applies a formation offset, flipping it back into the map at the edge so spawned ships don't stack.</summary>
    private static int Mirror(int centre, int offset, int size)
    {
        var v = centre + offset;
        if (v < 0 || v >= size) v = centre - offset;
        return Math.Clamp(v, 0, size - 1);
    }

    private void StepActive(GameSimulation sim, PirateCrewState crew)
    {
        if (crew.NestBuildingId != 0)
        {
            if (PirateNestRules.IsNestDown(sim, crew)) PirateNestRules.DestroyNest(sim, crew);
            else return;
        }
        if (!HasShips(sim, crew))
        {
            DefeatWave(sim, crew);
            return;
        }
        StepFounding(sim, crew);
    }

    private static bool HasShips(GameSimulation sim, PirateCrewState crew)
    {
        foreach (var s in sim.State.Ships.Values)
            if (s.OwnerId == crew.Id) return true;
        return false;
    }

    private void StepFounding(GameSimulation sim, PirateCrewState crew)
    {
        var state = sim.State;
        if (!state.Ships.TryGetValue(crew.FounderShipId, out var founder) || founder.OwnerId != crew.Id
            || !PirateNestRules.CarriesKontorMaterial(sim.Content, founder))
        {
            founder = PickFounder(sim, crew);
            crew.FounderShipId = founder?.Id ?? 0;
            crew.HasSite = false;
            if (founder is null) return;
        }
        if (crew.Treasury < PirateNestRules.NestDefinition(sim.Content).BuildCost.Coins) return;

        if (crew.HasSite && PirateNestRules.CanFound(sim, crew, founder, _preview))
        {
            PirateNestRules.Found(sim, crew, founder);
            return;
        }
        if (crew.HasSite && founder.Orders.Count > 0) return;
        if (state.Tick < crew.NextSiteSearchTick) return;

        crew.NextSiteSearchTick = state.Tick + SimTime.SecondsToTicks(SiteRetrySeconds);
        var nav = WaterNavigation.For(sim);
        var component = nav.NearestNavigable(WaterNavigation.TileAt(founder.X, founder.Y), 3) is { } at ? nav.ComponentOf(at) : 0;
        var site = PirateNestRules.ChooseSite(sim, crew, s => component != 0 && nav.ComponentOf(s.Water) == component);
        crew.HasSite = site is not null;
        if (site is not { } found) return;
        crew.SiteX = found.Origin.X;
        crew.SiteY = found.Origin.Y;
        crew.SiteRotation = found.Rotation;
        (crew.RevierX, crew.RevierY) = PirateNestRules.SiteCentre(sim, found);
        crew.HasRevier = true;
        PirateRevier.Recompute(sim, crew, found.IslandIndex, announce: false);
        MaritimeRules.IssueOrder(sim, founder, new ShipOrder { Kind = ShipOrderKind.Move, TargetX = found.Water.X + 0.5, TargetY = found.Water.Y + 0.5 }, append: false);
    }

    /// <summary>Crew ship carrying the Kontor goods: settler ships first, then by id.</summary>
    private static ShipState? PickFounder(GameSimulation sim, PirateCrewState crew)
    {
        var settlerId = sim.Content.Pirates.Wave.SettlerShipId;
        ShipState? best = null;
        foreach (var s in sim.State.Ships.Values)
        {
            if (s.OwnerId != crew.Id || !PirateNestRules.CarriesKontorMaterial(sim.Content, s)) continue;
            if (s.DefId == settlerId) return s;
            best ??= s;
        }
        return best;
    }

    private static void DefeatWave(GameSimulation sim, PirateCrewState crew)
    {
        var state = sim.State;
        var match = state.Match;
        crew.DefeatCount++;
        crew.HasRevier = false;
        crew.RevierIslands = null;
        crew.HasSite = false;
        crew.FounderShipId = 0;
        crew.DamageByPlayer.Clear();
        var returns = match.PirateReturns == PirateReturns.Always || crew.DefeatCount < match.PirateReturnLimit;
        if (returns)
        {
            crew.Status = PirateCrewStatus.Returning;
            crew.NextWaveTick = state.Tick + SimTime.SecondsToTicks(sim.Content.Pirates.Activation.ReturnDelaySeconds);
        }
        else
        {
            crew.Status = PirateCrewStatus.Defeated;
            crew.NextWaveTick = 0;
        }
        PirateIntelRules.ResetCrew(sim, crew);
        sim.Emit(new SimEvent(state.Tick, SimEventType.PirateWaveDefeated, 0) { Value = crew.Id, Message = returns ? "returns" : "final" });
    }
}
