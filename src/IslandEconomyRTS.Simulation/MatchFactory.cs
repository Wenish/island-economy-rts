using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation;

/// <summary>An AI difficulty as shown in the match setup. Only implemented difficulties have their own behaviour;
/// the others are selectable but run the Medium AI (<see cref="Note"/> says so).</summary>
public sealed record AiDifficultyChoice(string Id, string Name, bool Implemented, string? Note, string Description = "");

/// <summary>Creates matches from a <see cref="MatchConfig"/> (Quick Play, singleplayer, multiplayer host, scenarios).</summary>
public static class MatchFactory
{
    /// <summary>All problems with <paramref name="config"/> (empty = valid). Used by the match setup screen.</summary>
    public static List<string> Validate(ContentDatabase content, MatchConfig config)
    {
        var errors = new List<string>();
        var map = content.FindMap(config.MapId);
        if (map is null) errors.Add($"Unknown map '{config.MapId}'.");
        var start = content.FindStartingConditions(config.StartingConditionsId);
        if (start is null) errors.Add($"Unknown starting conditions '{config.StartingConditionsId}'.");
        var victory = content.FindVictoryCondition(config.VictoryConditionId);
        if (victory is null) errors.Add($"Unknown victory condition '{config.VictoryConditionId}'.");
        else if (victory.HasTarget)
        {
            var target = config.VictoryTargetOverride ?? victory.DefaultTarget;
            if (target <= 0) errors.Add("Victory target must be positive.");
            else if (victory.HasTargetRange && (target < victory.MinTarget || target > victory.MaxTarget))
                errors.Add($"Victory target must be between {victory.MinTarget} and {victory.MaxTarget}.");
            else if (victory.Type == VictoryType.Wealth && (config.StartingTreasuryOverride ?? start?.Treasury) is { } treasury && target <= treasury)
                errors.Add($"Wealth target must be above the starting treasury ({treasury}).");
        }
        else if (victory.Type == VictoryType.Military && config.PeacefulMode) errors.Add("Military victory is not available in peaceful mode.");
        if (config.StartingTreasuryOverride is < 0) errors.Add("Starting treasury must not be negative.");
        if (!content.Balance.GameSpeeds.Contains(config.InitialSpeed)) errors.Add($"Speed {config.InitialSpeed} is not allowed.");

        var active = config.Slots.Where(s => s.Kind is SlotKind.Human or SlotKind.Ai).ToList();
        if (active.Count == 0) errors.Add("At least one human or AI slot is required.");
        else if (victory?.Type == VictoryType.Military
                 && active.Count(s => s.Team == 0) + active.Where(s => s.Team != 0).Select(s => s.Team).Distinct().Count() < 2)
            errors.Add("Military victory needs at least two opposing sides.");
        if (map is not null && active.Count > map.StartPositions.Count)
            errors.Add($"Map '{map.Id}' supports {map.StartPositions.Count} players, {active.Count} configured.");
        if (config.Slots.Select(s => s.SlotIndex).Distinct().Count() != config.Slots.Count) errors.Add("Duplicate slot indices.");
        foreach (var slot in active)
        {
            if (slot.Kind == SlotKind.Ai && content.FindAiDifficulty(slot.AiDifficultyId) is null)
                errors.Add($"Slot {slot.SlotIndex}: unknown AI difficulty '{slot.AiDifficultyId}'.");
            if (slot.StartPositionIndex >= 0 && map is not null && map.StartPositions.All(p => p.Index != slot.StartPositionIndex))
                errors.Add($"Slot {slot.SlotIndex}: unknown start position {slot.StartPositionIndex}.");
        }
        var fixedStarts = active.Where(s => s.StartPositionIndex >= 0).Select(s => s.StartPositionIndex).ToList();
        if (fixedStarts.Distinct().Count() != fixedStarts.Count) errors.Add("Two slots use the same start position.");
        if (config.IsMultiplayer && (config.HostPlayerId < 1 || config.HostPlayerId > active.Count))
            errors.Add("Multiplayer matches need a valid host player id.");
        return errors;
    }

    /// <summary>Validates and creates a new match. Throws <see cref="ArgumentException"/> listing all problems.</summary>
    public static GameSimulation Create(ContentDatabase content, MatchConfig config)
    {
        var errors = Validate(content, config);
        if (errors.Count > 0) throw new ArgumentException("Invalid match config: " + string.Join(" ", errors));
        return GameSimulation.CreateNew(content, config);
    }

    /// <summary>Difficulties for the match setup, in content order.</summary>
    public static List<AiDifficultyChoice> AiDifficulties(ContentDatabase content) =>
        content.AiDifficulties
            .Select(d => new AiDifficultyChoice(d.Id, d.Name, d.Implemented, d.Implemented ? null : "Not implemented in 0.0.1: plays as Medium.", d.Description))
            .ToList();

    /// <summary>The difficulty whose behaviour actually runs: the chosen one if implemented, else the balance
    /// default (Medium), else the first implemented one.</summary>
    public static AiDifficultyDefinition EffectiveAiDifficulty(ContentDatabase content, string? difficultyId)
    {
        var chosen = difficultyId is null ? null : content.FindAiDifficulty(difficultyId);
        if (chosen is { Implemented: true }) return chosen;
        var fallback = content.FindAiDifficulty(content.Balance.DefaultAiDifficultyId);
        if (fallback is { Implemented: true }) return fallback;
        return content.AiDifficulties.FirstOrDefault(d => d.Implemented)
               ?? throw new InvalidOperationException("No implemented AI difficulty in content.");
    }
}
