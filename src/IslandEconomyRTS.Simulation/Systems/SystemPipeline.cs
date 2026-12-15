namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>The fixed system execution order (handoff architecture, binding):
/// commands (handled by <see cref="GameSimulation.Tick"/> before systems) → territory/roads →
/// construction → production → logistics (carts) → population (interval) → finance (interval) →
/// ships/navigation → docking/trade routes → shipyard → trader restock → AI (interval) → victory.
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
        // 4. logistics (carts, transport jobs)
        // 5. population (interval)
        // 6. finance (interval)
        // 7. ships / navigation
        // 8. docking / trade routes
        // 9. shipyard
        // 10. trader restock
        // 11. AI (interval)
        // 12. victory
        return systems;
    }
}
