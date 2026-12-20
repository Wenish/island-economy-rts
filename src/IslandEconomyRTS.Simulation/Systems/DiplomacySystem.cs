using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>DD-068: periodic diplomacy upkeep — bills war reparations, expires pending offers/ultimatums/favors,
/// and slowly decays temporary opinion modifiers.</summary>
public sealed class DiplomacySystem : ISimulationSystem
{
    public string Name => "Diplomacy";

    private const int UpdateIntervalTicks = SimConstants.TicksPerSecond; // 1 s
    private const int DecayIntervalTicks = SimConstants.TicksPerSecond * 300; // 5 min

    public void Initialize(GameSimulation sim) => DiplomacyRules.EnsureInitialized(sim);

    public void Update(GameSimulation sim)
    {
        var tick = sim.State.Tick;
        if (tick <= 0 || tick % UpdateIntervalTicks != 0) return;

        var decay = tick % DecayIntervalTicks == 0;
        foreach (var rel in sim.State.Diplomacy.Values)
        {
            // 1. Bill ongoing war reparations
            if (rel.Reparations is { } rep)
            {
                var step = Math.Min(UpdateIntervalTicks, rep.RemainingTicks);
                if (step > 0 && rep.GoldPerMinute > 0)
                {
                    var coins = rep.GoldPerMinute * (step / (double)(SimConstants.TicksPerSecond * 60));
                    FinanceRules.Book(sim, rep.PayerId, FinanceCategory.TradeExpense, coins);
                    FinanceRules.Book(sim, rep.ReceiverId, FinanceCategory.TradeIncome, coins);
                }
                rep.RemainingTicks -= step;
                if (rep.RemainingTicks <= 0)
                    rel.Reparations = null;
            }

            // 2. Expire pending offer / ultimatum
            if (rel.PendingOffer is { } offer && tick >= offer.ExpiresTick)
            {
                if (offer.Kind == DiplomaticOfferKind.Ultimatum)
                    DiplomacyRules.ApplyUltimatumFailure(sim, rel, offer);
                else
                    rel.PendingOffer = null;
            }

            // 3. Expire active goods favor
            if (rel.ActiveFavor is { } favor && tick >= favor.ExpiresTick)
                rel.ActiveFavor = null;

            // 4. Slow decay of temporary modifiers toward 0
            if (decay)
            {
                if (rel.TributeModifier > 0) rel.TributeModifier--;
                if (rel.ProvocationModifier < 0) rel.ProvocationModifier++;
                if (rel.FavorModifier > 0) rel.FavorModifier--;
            }
        }
    }
}
