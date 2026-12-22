using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using Xunit;

namespace IslandEconomyRTS.Tests.Diplomacy;

public sealed class DiplomacyTests
{
    private static GameSimulation CreateSim(bool peaceful = false, bool p2Ai = false, int team1 = 1, int team2 = 2, bool thirdPlayer = false)
    {
        var content = ContentLoader.LoadEmbedded();
        var slots = new List<PlayerSlotConfig>
        {
            new() { SlotIndex = 0, Kind = SlotKind.Human, Name = "P1", Team = team1 },
            new() { SlotIndex = 1, Kind = p2Ai ? SlotKind.Ai : SlotKind.Human, Name = p2Ai ? "AI" : "P2", Team = team2, AiDifficultyId = "medium" },
        };
        if (thirdPlayer)
            slots.Add(new PlayerSlotConfig { SlotIndex = 2, Kind = SlotKind.Human, Name = "P3", Team = 3 });

        var sim = GameSimulation.CreateNew(content, new MatchConfig
        {
            MapId = "archipelago_01",
            Seed = 77,
            DisastersEnabled = false,
            PeacefulMode = peaceful,
            Slots = slots,
        });
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        return sim;
    }

    [Fact]
    public void DefaultRelations_ForeignPlayersStartAtPeace_SameTeamLockedToAlliance()
    {
        var sim = CreateSim(team1: 1, team2: 2);
        Assert.Equal(DiplomaticStatus.Peace, DiplomacyRules.GetStatus(sim, 1, 2));
        Assert.False(DiplomacyRules.AreHostile(sim, 1, 2));
        Assert.False(DiplomacyRules.CanTrade(sim, 1, 2));

        var teamSim = CreateSim(team1: 1, team2: 1);
        Assert.Equal(DiplomaticStatus.Alliance, DiplomacyRules.GetStatus(teamSim, 1, 2));
        Assert.True(DiplomacyRules.CanTrade(teamSim, 1, 2));
        Assert.False(teamSim.ExecuteNow(1, new DeclareWarCommand(2)).Success);
        Assert.False(teamSim.ExecuteNow(1, new CancelTreatyCommand(2)).Success);
    }

    [Fact]
    public void PeacefulMode_BlocksWarDeclarations()
    {
        var sim = CreateSim(peaceful: true);
        var res = sim.ExecuteNow(1, new DeclareWarCommand(2));
        Assert.False(res.Success);
        Assert.Equal(CommandRejectReason.NotAuthorized, res.Reason);
        Assert.Equal(DiplomaticStatus.Peace, DiplomacyRules.GetStatus(sim, 1, 2));
    }

    [Fact]
    public void HumanTreatyProposal_AcceptAndCancel_UpdatesStatusAndTradePermission()
    {
        var sim = CreateSim();
        Assert.True(sim.ExecuteNow(1, new ProposeDiplomacyCommand(2, DiplomaticStatus.TradeAgreement)).Success);
        Assert.Equal(DiplomaticStatus.Peace, DiplomacyRules.GetStatus(sim, 1, 2));

        Assert.True(sim.ExecuteNow(2, new RespondDiplomacyCommand(1, true)).Success);
        Assert.Equal(DiplomaticStatus.TradeAgreement, DiplomacyRules.GetStatus(sim, 1, 2));
        Assert.True(DiplomacyRules.CanTrade(sim, 1, 2));

        Assert.True(sim.ExecuteNow(1, new CancelTreatyCommand(2)).Success);
        Assert.Equal(DiplomaticStatus.Peace, DiplomacyRules.GetStatus(sim, 1, 2));
        Assert.False(DiplomacyRules.CanTrade(sim, 1, 2));
    }

    [Fact]
    public void TributeAndCounterOffer_WorkWithAiEvaluation()
    {
        var sim = CreateSim(p2Ai: true);
        // At base opinion 50 (< 55), AI sends a gold CounterOffer for TradeAgreement
        Assert.True(sim.ExecuteNow(1, new ProposeDiplomacyCommand(2, DiplomaticStatus.TradeAgreement)).Success);
        var rel = DiplomacyRules.GetRelation(sim, 1, 2)!;
        Assert.NotNull(rel.PendingOffer);
        Assert.Equal(DiplomaticOfferKind.CounterOffer, rel.PendingOffer!.Kind);
        Assert.True(rel.PendingOffer.GoldAmount > 0);

        // Accepting pays gold and establishes TradeAgreement
        var before = sim.State.Players[1].Treasury;
        Assert.True(sim.ExecuteNow(1, new RespondDiplomacyCommand(2, true)).Success);
        Assert.Equal(DiplomaticStatus.TradeAgreement, DiplomacyRules.GetStatus(sim, 1, 2));
        Assert.True(sim.State.Players[1].Treasury < before);

        // Tribute raises opinion and shows in breakdown
        Assert.True(sim.ExecuteNow(1, new SendTributeCommand(2, 600)).Success);
        var breakdown = DiplomacyRules.GetOpinionBreakdown(sim, 1, 2);
        Assert.Contains(breakdown.Factors, f => f.Label == DiplomacyRules.OpinionLabels.Tribute && f.Delta > 0);
    }

    [Fact]
    public void AiFlatRejection_NotifiesTheProposerInPlainEnglish()
    {
        var sim = CreateSim(p2Ai: true);
        DiplomacyRules.SetStatus(sim, 1, 2, DiplomaticStatus.TradeAgreement, 1);
        DiplomacyRules.GetRelation(sim, 1, 2)!.ProvocationModifier = -40;
        Assert.True(sim.ExecuteNow(1, new ProposeDiplomacyCommand(2, DiplomaticStatus.Alliance)).Success);

        Assert.Null(DiplomacyRules.GetRelation(sim, 1, 2)!.PendingOffer);
        var note = Assert.Single(sim.PendingEvents, e => e.Type == SimEventType.Notification && e.PlayerId == 1);
        Assert.Equal($"{sim.State.Players[2].Name} declined your offer of an alliance.", note.Message);
    }

    [Fact]
    public void AllianceCallToArms_AndTriangleDiplomacy_WorkDeterministically()
    {
        var sim = CreateSim(thirdPlayer: true);
        DiplomacyRules.SetStatus(sim, 2, 3, DiplomaticStatus.Alliance, 2);

        // P1 declares war on P2 -> P3 (ally of P2) automatically joins war against P1
        Assert.True(sim.ExecuteNow(1, new DeclareWarCommand(2)).Success);
        Assert.Equal(DiplomaticStatus.War, DiplomacyRules.GetStatus(sim, 1, 2));
        Assert.Equal(DiplomaticStatus.War, DiplomacyRules.GetStatus(sim, 1, 3));

        // Common enemy bonus between P2 and P3
        var breakdown = DiplomacyRules.GetOpinionBreakdown(sim, 2, 3);
        Assert.Contains(breakdown.Factors, f => f.Label == DiplomacyRules.OpinionLabels.SharedEnemy && f.Delta > 0);
    }

    [Fact]
    public void ReparationsPeace_BillsOverTime_AndSurvivesSaveLoad()
    {
        var sim = CreateSim(p2Ai: true);
        Assert.True(sim.ExecuteNow(1, new DeclareWarCommand(2)).Success);
        var rel = DiplomacyRules.GetRelation(sim, 1, 2)!;
        rel.PendingOffer = new DiplomaticOfferState
        {
            ProposerId = 2,
            TargetId = 1,
            Kind = DiplomaticOfferKind.ReparationsPeace,
            ProposedStatus = DiplomaticStatus.Peace,
            ReparationsGoldPerMinute = 120,
            ReparationsDurationTicks = SimTime.SecondsToTicks(120),
            CreatedTick = sim.State.Tick,
            ExpiresTick = sim.State.Tick + SimTime.SecondsToTicks(180),
        };

        Assert.True(sim.ExecuteNow(1, new RespondDiplomacyCommand(2, true)).Success);
        Assert.Equal(DiplomaticStatus.Peace, DiplomacyRules.GetStatus(sim, 1, 2));
        Assert.NotNull(rel.Reparations);

        // Save/load preserves reparations and diplomacy state
        var bytes = SaveGameSerializer.SerializeState(sim.State);
        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(bytes));
        var loadedRel = DiplomacyRules.GetRelation(loaded, 1, 2)!;
        Assert.NotNull(loadedRel.Reparations);
        var p1Before = loaded.State.Players[1].Treasury;
        var p2Before = loaded.State.Players[2].Treasury;
        for (var i = 0; i < SimConstants.TicksPerSecond * 10; i++) loaded.Tick();
        Assert.True(loaded.State.Players[1].Treasury < p1Before);
        Assert.True(loaded.State.Players[2].Treasury > p2Before);
    }
}
