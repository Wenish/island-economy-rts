using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>DD-049 plague (GDD §19.1–19.2, Anno 1602). Runs every balance.plagueCheckIntervalSeconds.
/// <list type="bullet">
/// <item>Candidates: completed residences that are not ruins, ascending id. A residence is protected while it is
/// covered by balance.doctorServiceId (<see cref="PopulationRules.IsCovered(GameSimulation, BuildingState, string)"/>).</item>
/// <item>Course: <see cref="ResidenceState.PlagueTicks"/> is 0 when healthy, 1 on infection and grows by the check
/// interval at every check. An infected residence that is covered by a doctor heals once it has been infected for
/// plagueHealSecondsWithDoctor; an uncovered one recovers after plagueDurationSeconds. Both emit PlagueEnded and make
/// the residence immune for plagueImmunitySeconds (<see cref="ResidenceState.PlagueImmuneTicks"/>, counted down by the
/// interval at every check; DD-050).</item>
/// <item>Susceptible (DD-050, <see cref="PlagueRules.IsSusceptible"/>): only residences whose owner has the doctor
/// building unlocked and whose tier is at or above the doctor's unlock tier (citizens) catch or spread the plague.</item>
/// <item>Spread and outbreak (only while <see cref="MatchConfig.DisastersEnabled"/>; the only plague draws from
/// <see cref="GameState.DisasterRng"/>): every residence still infected after the course step (ascending id) infects
/// each healthy, susceptible, uncovered residence (any owner, ascending id) whose footprint centre is within plagueSpreadRadius
/// with plagueSpreadChance. Then every remaining healthy, susceptible, uncovered residence breaks out with
/// plagueOutbreakChancePerResidencePerMinute scaled to the interval (DD-083: × natives curse.plagueChanceFactor for a
/// player under a native curse). New infections apply after all draws.</item>
/// <item>Effect (<see cref="PopulationSystem"/>): happiness −plagueHappinessPenalty, no growth, and each population
/// interval the residence loses ceil(residents × plagueResidentLossFraction), never below 1 resident.</item>
/// </list></summary>
public static class PlagueRules
{
    public static bool IsInfected(BuildingState b) => b.Residence is { PlagueTicks: > 0 };

    public static int IntervalTicks(GameSimulation sim) => Math.Max(1, SimTime.SecondsToTicks(sim.Content.Balance.PlagueCheckIntervalSeconds));

    /// <summary>True if the residence is healthy, not immune, completed and not a ruin (doctor coverage and
    /// <see cref="IsSusceptible"/> not checked).</summary>
    public static bool CanBeInfected(BuildingState b) =>
        b.Residence is { PlagueTicks: 0, PlagueImmuneTicks: 0 } && b.Construction == ConstructionState.Completed && !b.IsRuin;

    /// <summary>The building that provides balance.doctorServiceId (first in content order), or null.</summary>
    public static BuildingDefinition? DoctorDefinition(ContentDatabase content)
    {
        foreach (var def in content.Buildings)
            if (def.ServiceId == content.Balance.DoctorServiceId) return def;
        return null;
    }

    /// <summary>DD-050: lowest tier order that can catch the plague = order of the doctor's unlock tier (0 if the
    /// doctor has no unlock; int.MaxValue = no plague without a doctor building).</summary>
    public static int MinTierOrder(ContentDatabase content) =>
        DoctorDefinition(content) is not { } doctor ? int.MaxValue
        : doctor.Unlock is { } u ? content.FindTier(u.TierId)?.Order ?? int.MaxValue : 0;

    /// <summary>DD-050: true if the owner has the doctor unlocked.</summary>
    public static bool DoctorUnlocked(GameSimulation sim, int playerId) =>
        DoctorDefinition(sim.Content) is { } doctor && ConstructionRules.IsUnlocked(sim, playerId, doctor);

    /// <summary>DD-050: true if the residence's tier is at or above the doctor's unlock tier and its owner has the
    /// doctor unlocked (only such residences catch and spread the plague).</summary>
    public static bool IsSusceptible(GameSimulation sim, BuildingState b) =>
        !SimConstants.IsPirate(b.OwnerId) && b.Residence is { } r && TierOrder(sim.Content, r) >= MinTierOrder(sim.Content) && DoctorUnlocked(sim, b.OwnerId);

    internal static int TierOrder(ContentDatabase content, ResidenceState r) => content.FindTier(r.TierId)?.Order ?? -1;

    /// <summary>Infects a healthy residence. Gameplay only infects through the seeded check and spread; tests and dev
    /// scenarios may call this directly (doctor coverage and <see cref="IsSusceptible"/> are not checked, immunity is). Returns false if it cannot be infected.</summary>
    internal static bool Infect(GameSimulation sim, BuildingState b)
    {
        if (!CanBeInfected(b)) return false;
        b.Residence!.PlagueTicks = 1;
        sim.Grid.BuildingConditionChanged();
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.PlagueOutbreak, b.OwnerId) { EntityId = b.Id, Message = b.DefId });
        return true;
    }

    internal static void End(GameSimulation sim, BuildingState b, bool healedByDoctor)
    {
        b.Residence!.PlagueTicks = 0;
        b.Residence.PlagueImmuneTicks = SimTime.SecondsToTicks(sim.Content.Balance.PlagueImmunitySeconds);
        sim.Grid.BuildingConditionChanged();
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.PlagueEnded, b.OwnerId) { EntityId = b.Id, Value = healedByDoctor ? 1 : 0, Message = b.DefId });
    }

    /// <summary>Residents lost per population interval by an infected residence with <paramref name="residents"/>.</summary>
    public static int ResidentLoss(GameSimulation sim, int residents)
    {
        var fraction = sim.Content.Balance.PlagueResidentLossFraction;
        if (fraction <= 0 || residents <= 1) return 0;
        return Math.Min(residents - 1, (int)Math.Ceiling(residents * fraction));
    }
}

/// <summary>Pipeline step: plague (after fire, before finance). See <see cref="PlagueRules"/>.</summary>
public sealed class PlagueSystem : ISimulationSystem
{
    private readonly List<BuildingState> _residences = [];
    private readonly List<bool> _covered = [];
    private readonly List<bool> _susceptible = [];
    private readonly Dictionary<int, bool> _doctorUnlocked = [];
    private readonly List<BuildingState> _doctors = [];
    private readonly List<int> _infected = [];
    private readonly List<int> _newInfections = [];
    private readonly HashSet<int> _cursed = [];

    public string Name => "Plague";

    public void Update(GameSimulation sim)
    {
        var state = sim.State;
        var balance = sim.Content.Balance;
        var interval = PlagueRules.IntervalTicks(sim);
        if (!SimTime.IsDue(state.Tick, interval)) return;
        var enabled = state.Match.DisastersEnabled;

        _residences.Clear();
        _doctors.Clear();
        var anyInfected = false;
        foreach (var b in state.Buildings.Values)
        {
            if (b.Residence is { } r)
            {
                if (b.Construction != ConstructionState.Completed || b.IsRuin) continue;
                _residences.Add(b);
                if (r.PlagueTicks > 0) anyInfected = true;
            }
            else if (!b.IsRuin && sim.Content.FindBuilding(b.DefId)?.ServiceId == balance.DoctorServiceId) _doctors.Add(b);
        }
        if (_residences.Count == 0 || !enabled && !anyInfected) return;

        _covered.Clear();
        foreach (var b in _residences)
            _covered.Add(_doctors.Count > 0 && PopulationRules.IsCovered(sim, b, balance.DoctorServiceId, _doctors));

        // 1. Course of existing infections.
        var healTicks = SimTime.SecondsToTicks(balance.PlagueHealSecondsWithDoctor);
        var durationTicks = SimTime.SecondsToTicks(balance.PlagueDurationSeconds);
        _infected.Clear();
        for (var i = 0; i < _residences.Count; i++)
        {
            var b = _residences[i];
            var r = b.Residence!;
            if (r.PlagueTicks <= 0)
            {
                if (r.PlagueImmuneTicks > 0) r.PlagueImmuneTicks = Math.Max(0, r.PlagueImmuneTicks - interval);
                continue;
            }
            r.PlagueTicks += interval;
            var age = r.PlagueTicks - 1;
            if (_covered[i] && age >= healTicks) PlagueRules.End(sim, b, healedByDoctor: true);
            else if (age >= durationTicks) PlagueRules.End(sim, b, healedByDoctor: false);
            else _infected.Add(i);
        }

        if (!enabled) return;

        // DD-050: only residences at or above the doctor's unlock tier whose owner has the doctor unlocked.
        _susceptible.Clear();
        _doctorUnlocked.Clear();
        var minOrder = PlagueRules.MinTierOrder(sim.Content);
        var anySusceptible = false;
        foreach (var b in _residences)
        {
            var susceptible = PlagueRules.TierOrder(sim.Content, b.Residence!) >= minOrder;
            if (susceptible)
            {
                if (!_doctorUnlocked.TryGetValue(b.OwnerId, out var unlocked))
                    _doctorUnlocked[b.OwnerId] = unlocked = PlagueRules.DoctorUnlocked(sim, b.OwnerId);
                susceptible = unlocked;
            }
            _susceptible.Add(susceptible);
            anySusceptible |= susceptible;
        }
        if (!anySusceptible) return;

        // 2. Spread from infected residences, then 3. random outbreaks (all draws before any new infection applies).
        _newInfections.Clear();
        var radius2 = 4L * balance.PlagueSpreadRadius * balance.PlagueSpreadRadius;
        if (balance.PlagueSpreadChance > 0)
        {
            foreach (var si in _infected)
            {
                if (!_susceptible[si]) continue;
                var source = _residences[si];
                for (var i = 0; i < _residences.Count; i++)
                {
                    if (i == si || _covered[i] || !_susceptible[i] || _newInfections.Contains(i)) continue;
                    var b = _residences[i];
                    if (!PlagueRules.CanBeInfected(b)) continue;
                    if (DistanceSquared2(sim, source, b) > radius2) continue;
                    if (state.DisasterRng.Chance(balance.PlagueSpreadChance)) _newInfections.Add(i);
                }
            }
        }
        var chance = balance.PlagueOutbreakChancePerResidencePerMinute * interval / SimConstants.TicksPerMinute;
        if (chance > 0)
        {
            Natives.NativeConflictRules.CollectCursedPlayers(sim, _cursed);
            var cursedChance = chance * sim.Content.Natives.Curse.PlagueChanceFactor;
            for (var i = 0; i < _residences.Count; i++)
            {
                if (_covered[i] || !_susceptible[i] || _newInfections.Contains(i) || !PlagueRules.CanBeInfected(_residences[i])) continue;
                if (state.DisasterRng.Chance(_cursed.Contains(_residences[i].OwnerId) ? cursedChance : chance)) _newInfections.Add(i);
            }
        }
        _newInfections.Sort();
        foreach (var i in _newInfections) PlagueRules.Infect(sim, _residences[i]);
    }

    /// <summary>Squared footprint centre distance in doubled integer coordinates (exact).</summary>
    private static long DistanceSquared2(GameSimulation sim, BuildingState a, BuildingState b)
    {
        var (aw, ah) = EconomyUtil.Size(sim.Content.GetBuilding(a.DefId), a);
        var (bw, bh) = EconomyUtil.Size(sim.Content.GetBuilding(b.DefId), b);
        long dx = 2 * a.Origin.X + aw - (2 * b.Origin.X + bw);
        long dy = 2 * a.Origin.Y + ah - (2 * b.Origin.Y + bh);
        return dx * dx + dy * dy;
    }
}
