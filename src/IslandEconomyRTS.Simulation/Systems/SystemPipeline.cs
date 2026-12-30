namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>The fixed system execution order (handoff architecture, binding):
/// commands (handled by <see cref="GameSimulation.Tick"/> before systems) → territory/roads →
/// construction → production → logistics (carts) → market carts (DD-062) → population (interval) → fire → plague (DD-049) → finance (interval) →
/// ships/navigation → cannonballs (DD-156) → naval combat → land units (DD-074) → pirate waves (DD-069) → native villages (DD-083) → exploration → docking/trade routes → shipyard → trader restock → AI (interval) → victory.
/// Insert each new system at its position in <see cref="CreateDefault"/>; never reorder silently.</summary>
public static class SystemPipeline
{
    public static List<ISimulationSystem> CreateDefault()
    {
        var systems = new List<ISimulationSystem>();
        // 1. territory / road networks
        systems.Add(new GridSystem());
        // 2. construction
        systems.Add(new ConstructionSystem());
        // 3. production
        systems.Add(new ProductionSystem());
        // 4. logistics (carts, transport jobs)
        systems.Add(new LogisticsSystem());
        // 4b. player-steered market carts (DD-062)
        systems.Add(new MarketCartSystem());
        // 4c. market cart routes (DD-083)
        systems.Add(new MarketCartRouteSystem());
        // 5. population (interval)
        systems.Add(new PopulationSystem());
        // 5b. disasters (DD-049): fire ignition, spread, burn-down and fire carts
        systems.Add(new FireSystem());
        // 5c. disasters (DD-049): plague course, spread, outbreak (interval)
        systems.Add(new PlagueSystem());
        // 6. finance (interval)
        systems.Add(new FinanceSystem());
        // 6b. diplomacy (DD-068: reparations, offer/favor expiry, opinion decay)
        systems.Add(new DiplomacySystem());
        // 7. ships / navigation (upkeep first, then path requests + movement, founding voyages (DD-109), then naval combat)
        systems.Add(new Maritime.ShipUpkeepSystem());
        systems.Add(new Maritime.ShipMovementSystem());
        systems.Add(new Maritime.FoundingVoyageSystem());
        //     cannonballs land after the ships moved and before anybody picks a target (DD-156)
        systems.Add(new CannonballSystem());
        systems.Add(new Maritime.NavalCombatSystem());
        // 7a. land units (DD-071/DD-074): combat first (marks units that stand and fight), then path requests,
        //     steering, separation
        systems.Add(new Land.LandCombatSystem());
        systems.Add(new Land.UnitMovementSystem());
        //     castle training queues and healing in doctors and castles (DD-071)
        systems.Add(new Land.TrainingSystem());
        systems.Add(new Land.HealingSystem());
        //     troop transports: passengers follow their ship, landing, boarding (DD-072)
        systems.Add(new Land.EmbarkSystem());
        //     Trading Post capture and settlement transfer (DD-073, once per second)
        systems.Add(new Land.ConquestSystem());
        // 7b. pirates (DD-069): waves, nest founding and destruction, returns; nest economy; pirate ship behaviour;
        //     player intel and expiry of tributes/contracts
        systems.Add(new Pirates.PirateWaveSystem());
        systems.Add(new Pirates.PirateNestSystem());
        systems.Add(new Pirates.PirateShipSystem());
        systems.Add(new Pirates.PirateIntelSystem());
        // 7c. native villages (DD-083): workforce, growth, build list, warriors
        systems.Add(new Natives.NativeVillageSystem());
        systems.Add(new ExplorationSystem());
        // 8. docking / trade routes
        systems.Add(new Maritime.HarbourSystem());
        systems.Add(new Maritime.TradeRouteSystem());
        systems.Add(new Maritime.FreeTraderShipSystem());
        // 9. shipyard
        systems.Add(new Maritime.ShipyardSystem());
        // 10. trader restock
        systems.Add(new Maritime.TraderRestockSystem());
        // 11. AI (interval)
        systems.Add(new Ai.AiSystem());
        // 12. victory
        systems.Add(new VictorySystem());
        return systems;
    }
}
