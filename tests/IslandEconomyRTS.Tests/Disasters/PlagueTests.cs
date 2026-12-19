using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Economy;

namespace IslandEconomyRTS.Tests.Disasters;

/// <summary>DD-049 WP-3 / DD-050: plague outbreak, spread, doctor protection and healing, immunity, susceptible tiers,
/// effects on residences. Layout from <see cref="Eco"/> (road column x=55): doctor on the chapel site (56,36),
/// residences left of the road. <see cref="Town"/> builds full citizen houses (15 each) so 4+ houses unlock the doctor.</summary>
public sealed class PlagueTests
{
    private static ContentDatabase Patched(params (string From, string To)[] replacements)
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        var balance = files["Content/Data/balance.json"];
        foreach (var (from, to) in replacements)
        {
            Assert.Contains(from, balance);
            balance = balance.Replace(from, to);
        }
        files["Content/Data/balance.json"] = balance;
        return ContentLoader.LoadFromFiles(files);
    }

    /// <summary>High outbreak chance (0.5 per residence and minute) so outbreaks happen in short runs.</summary>
    private static readonly Lazy<ContentDatabase> Epidemic = new(() => Patched(
        ("\"plagueOutbreakChancePerResidencePerMinute\": 0.0003", "\"plagueOutbreakChancePerResidencePerMinute\": 0.5")));

    /// <summary>No random outbreaks, certain spread.</summary>
    private static readonly Lazy<ContentDatabase> Contagious = new(() => Patched(
        ("\"plagueOutbreakChancePerResidencePerMinute\": 0.0003", "\"plagueOutbreakChancePerResidencePerMinute\": 0"),
        ("\"plagueSpreadChance\": 0.05", "\"plagueSpreadChance\": 1")));

    private static GameSimulation Reload(GameSimulation sim, ContentDatabase? content = null) =>
        GameSimulation.FromState(content ?? sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    private static GameSimulation Town(bool disasters, ContentDatabase content, int houses = 6, ulong seed = 42, string residence = "citizen_residence")
    {
        var sim = Eco.WithRoads(seed);
        foreach (var p in Eco.LeftResidences.Take(houses)) Full(Eco.Force(sim, residence, p));
        sim.State.Match.DisastersEnabled = disasters;
        return Reload(sim, content);
    }

    private static BuildingState Full(BuildingState house)
    {
        house.Residence!.Residents = house.Residence.MaxResidents;
        return house;
    }

    private static BuildingState At(GameSimulation sim, TilePos p) => sim.State.Buildings[sim.Grid.BuildingAt(p)];

    private static List<string> Infected(GameSimulation sim) =>
        sim.State.Buildings.Values.Where(PlagueRules.IsInfected).Select(b => $"{b.Id}:{b.Residence!.PlagueTicks}").ToList();

    private static int CheckTicks(GameSimulation sim) => PlagueRules.IntervalTicks(sim);

    [Fact]
    public void RandomOutbreak_IsDeterministicPerSeed()
    {
        var a = Town(true, Epidemic.Value);
        var b = Town(true, Epidemic.Value);
        var outbreaks = 0;
        for (var i = 0; i < 12; i++)
        {
            Eco.RunSeconds(a, 10);
            Eco.RunSeconds(b, 10);
            outbreaks += a.DrainEvents().Count(e => e.Type == SimEventType.PlagueOutbreak);
            b.DrainEvents();
            Assert.Equal(Infected(a), Infected(b));
        }
        Assert.True(outbreaks > 0, "expected outbreaks with the high outbreak chance");
        Assert.Equal(SaveGameSerializer.SerializeStateJson(a.State), SaveGameSerializer.SerializeStateJson(b.State));
    }

    [Fact]
    public void DisastersDisabled_NoOutbreak_AndDrawsNothing()
    {
        var sim = Town(false, Epidemic.Value);
        var rng = (sim.State.DisasterRng.State, sim.State.DisasterRng.Increment);
        Eco.RunSeconds(sim, 180);
        Assert.Empty(Infected(sim));
        Assert.DoesNotContain(sim.DrainEvents(), e => e.Type == SimEventType.PlagueOutbreak);
        Assert.Equal(rng, (sim.State.DisasterRng.State, sim.State.DisasterRng.Increment));
    }

    [Fact]
    public void Plague_SpreadsToUncoveredResidencesWithinRadius()
    {
        var sim = Town(true, Contagious.Value);
        var source = At(sim, Eco.LeftResidences[0]);
        var near = At(sim, Eco.LeftResidences[1]);   // 2 tiles away
        var far = At(sim, Eco.LeftResidences[5]);    // 10 tiles away, beyond plagueSpreadRadius 6
        Assert.True(PlagueRules.Infect(sim, source));
        Assert.False(PlagueRules.Infect(sim, source)); // already infected
        sim.RunTicks(CheckTicks(sim));
        Assert.True(PlagueRules.IsInfected(near));
        Assert.False(PlagueRules.IsInfected(far));
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.PlagueOutbreak && e.EntityId == near.Id);
    }

    [Fact]
    public void Doctor_ProtectsCoveredResidences_AndHealsInfected()
    {
        var sim = Town(true, Contagious.Value);
        var doctor = Eco.Force(sim, "doctor", Eco.Chapel);
        Assert.True(doctor.IsRoadConnected);
        var source = At(sim, Eco.LeftResidences[0]);
        var near = At(sim, Eco.LeftResidences[1]);
        Assert.True(PopulationRules.IsCovered(sim, source, sim.Content.Balance.DoctorServiceId));
        Assert.True(PlagueRules.Infect(sim, source)); // the helper ignores coverage
        sim.DrainEvents();

        var heal = SimTime.SecondsToTicks(sim.Content.Balance.PlagueHealSecondsWithDoctor);
        sim.RunTicks(heal + CheckTicks(sim));
        Assert.False(PlagueRules.IsInfected(source));
        Assert.False(PlagueRules.IsInfected(near)); // covered: certain spread does not reach it
        var ended = sim.DrainEvents().Single(e => e.Type == SimEventType.PlagueEnded);
        Assert.Equal(source.Id, ended.EntityId);
        Assert.Equal(1, ended.Value);
        Assert.DoesNotContain(sim.DrainEvents(), e => e.Type == SimEventType.PlagueOutbreak);
    }

    [Fact]
    public void WithoutDoctor_PlagueEndsAfterDuration()
    {
        var sim = Town(false, Contagious.Value, houses: 1);
        var house = At(sim, Eco.LeftResidences[0]);
        Assert.True(PlagueRules.Infect(sim, house));
        var duration = SimTime.SecondsToTicks(sim.Content.Balance.PlagueDurationSeconds);
        sim.RunTicks(duration - CheckTicks(sim));
        Assert.True(PlagueRules.IsInfected(house));
        sim.DrainEvents();
        sim.RunTicks(2 * CheckTicks(sim));
        Assert.False(PlagueRules.IsInfected(house));
        var ended = sim.DrainEvents().Single(e => e.Type == SimEventType.PlagueEnded);
        Assert.Equal(0, ended.Value);
    }

    [Fact]
    public void InfectedResidence_LosesResidentsAndHappiness_AndDoesNotGrow()
    {
        var sim = Eco.WithRoads();
        var healthy = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        var sick = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[1]);
        Eco.Force(sim, "marketplace", Eco.Marketplace);
        foreach (var b in new[] { healthy, sick })
        {
            b.Residence!.MaxResidents = 10;
            b.Residence.Residents = 5;
        }
        Assert.True(PlagueRules.Infect(sim, sick));
        var interval = SimTime.SecondsToTicks(sim.Content.Balance.PopulationIntervalSeconds);
        do sim.Tick(); while (sim.State.Tick % interval != 0);

        Assert.Equal(6, healthy.Residence!.Residents); // grows
        Assert.Equal(4, sick.Residence!.Residents);    // 5 − ceil(5 × 0.1)
        Assert.Equal(healthy.Residence.Happiness - sim.Content.Balance.PlagueHappinessPenalty, sick.Residence.Happiness);

        // Never below one resident.
        sick.Residence.Residents = 1;
        sim.RunTicks(interval);
        Assert.True(PlagueRules.IsInfected(sick));
        Assert.Equal(1, sick.Residence.Residents);
        Assert.Equal(0, PlagueRules.ResidentLoss(sim, 1));
    }

    [Fact]
    public void Ruin_CannotBeInfected()
    {
        var sim = Eco.WithRoads();
        var house = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        Assert.True(PlagueRules.Infect(sim, house));
        Assert.True(FireRules.Ignite(sim, house));
        sim.RunTicks(FireRules.BurnDownTicks(sim));
        Assert.True(house.IsRuin);
        Assert.False(PlagueRules.IsInfected(house));
        Assert.False(PlagueRules.Infect(sim, house));
    }

    [Fact]
    public void SaveMidPlague_ContinuesIdentically()
    {
        var sim = Town(true, Epidemic.Value);
        Eco.Force(sim, "doctor", Eco.Chapel);
        var lonely = Eco.Force(sim, "pioneer_residence", Sites.InlandGrass);
        Assert.True(PlagueRules.Infect(sim, lonely));
        Eco.RunSeconds(sim, 35);

        var loaded = Reload(sim);
        Assert.Equal(Infected(sim), Infected(loaded));
        Eco.RunSeconds(sim, 120);
        Eco.RunSeconds(loaded, 120);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Immunity_BlocksReinfection_UntilItRunsOut()
    {
        var sim = Town(true, Contagious.Value);
        var source = At(sim, Eco.LeftResidences[0]);
        var near = At(sim, Eco.LeftResidences[1]);
        Assert.True(PlagueRules.DoctorUnlocked(sim, 1));
        Assert.True(PlagueRules.Infect(sim, near));
        PlagueRules.End(sim, near, healedByDoctor: false);
        var immunity = SimTime.SecondsToTicks(sim.Content.Balance.PlagueImmunitySeconds);
        Assert.Equal(immunity, near.Residence!.PlagueImmuneTicks);
        Assert.False(PlagueRules.CanBeInfected(near));
        Assert.False(PlagueRules.Infect(sim, near));

        Assert.True(PlagueRules.Infect(sim, source));
        sim.RunTicks(CheckTicks(sim));
        Assert.True(PlagueRules.IsInfected(At(sim, Eco.LeftResidences[2]))); // certain spread reaches the healthy neighbour
        Assert.False(PlagueRules.IsInfected(near));                            // but not the immune one
        Assert.Equal(immunity - CheckTicks(sim), near.Residence.PlagueImmuneTicks);

        // A naturally ended plague makes the house immune as well; the immunity counts down to 0.
        sim.RunTicks(SimTime.SecondsToTicks(sim.Content.Balance.PlagueDurationSeconds) + CheckTicks(sim));
        Assert.False(PlagueRules.IsInfected(source));
        Assert.True(source.Residence!.PlagueImmuneTicks > 0);
        sim.RunTicks(immunity);
        Assert.Equal(0, near.Residence.PlagueImmuneTicks);
        Assert.True(PlagueRules.CanBeInfected(near));
    }

    [Fact]
    public void PioneersAndSettlers_NeverCatchOrSpreadThePlague()
    {
        var sim = Eco.WithRoads();
        var lower = new[]
        {
            Full(Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0])),
            Full(Eco.Force(sim, "settler_residence", Eco.LeftResidences[1])),
            Full(Eco.Force(sim, "settler_residence", Eco.LeftResidences[2])),
        };
        var citizens = Eco.LeftResidences.Skip(3).Concat(Eco.RightResidences.Take(1)).Select(p => Full(Eco.Force(sim, "citizen_residence", p))).ToList();
        sim.State.Match.DisastersEnabled = true;
        sim = Reload(sim, Contagious.Value);
        Assert.True(PlagueRules.DoctorUnlocked(sim, 1)); // 4 × 15 citizens
        Assert.All(lower, h => Assert.False(PlagueRules.IsSusceptible(sim, At(sim, h.Origin))));
        Assert.All(citizens, h => Assert.True(PlagueRules.IsSusceptible(sim, At(sim, h.Origin))));

        // An infected settler house (forced) does not infect the citizen house next to it ...
        var settler = At(sim, Eco.LeftResidences[2]);
        var citizen = At(sim, Eco.LeftResidences[3]);
        Assert.True(PlagueRules.Infect(sim, settler));
        sim.RunTicks(CheckTicks(sim));
        Assert.False(PlagueRules.IsInfected(citizen));

        // ... and an infected citizen house infects only citizen neighbours, never the settler and pioneer houses.
        Assert.True(PlagueRules.Infect(sim, citizen));
        sim.RunTicks(3 * CheckTicks(sim));
        Assert.True(PlagueRules.IsInfected(At(sim, Eco.LeftResidences[4])));
        Assert.False(PlagueRules.IsInfected(At(sim, Eco.LeftResidences[0])));
        Assert.False(PlagueRules.IsInfected(At(sim, Eco.LeftResidences[1])));
    }

    [Fact]
    public void NoOutbreak_BeforeDoctorUnlock()
    {
        var sim = Town(true, Epidemic.Value, houses: 3); // 45 citizens < 50
        Assert.False(PlagueRules.DoctorUnlocked(sim, 1));
        Eco.RunSeconds(sim, 120);
        Assert.Empty(Infected(sim));
        Assert.DoesNotContain(sim.DrainEvents(), e => e.Type == SimEventType.PlagueOutbreak);

        Full(Eco.Force(sim, "citizen_residence", Eco.LeftResidences[3]));
        foreach (var h in sim.State.Buildings.Values.Where(b => b.Residence is not null)) Full(h);
        Assert.True(PlagueRules.DoctorUnlocked(sim, 1));
        Eco.RunSeconds(sim, 180);
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.PlagueOutbreak);
    }
}
