using System.Globalization;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.Core;

/// <summary>DD-134: player-facing names, units and descriptions of the victory conditions, shared by the match setup,
/// the menus, the goal card and the result screen.</summary>
public static class VictoryText
{
    /// <summary>Stepper range of a condition without a range in content (economic_skirmish).</summary>
    public const int FallbackMin = 10, FallbackMax = 5000, FallbackStep = 10;

    /// <summary>Shares of the target at which the HUD warns about an opponent.</summary>
    public static readonly int[] WarningPercents = [75, 90];

    private static readonly CultureInfo En = CultureInfo.InvariantCulture;

    /// <summary>"Continuous", "Economic skirmish", "Wealth".</summary>
    public static string Name(VictoryConditionDefinition v) =>
        v.Type == VictoryType.None ? "Continuous" : v.Name.Length > 1 ? v.Name[..1] + v.Name[1..].ToLowerInvariant() : v.Name;

    /// <summary>Short name for lists: "Skirmish", "Wealth".</summary>
    public static string ShortName(VictoryConditionDefinition v) =>
        v.Type == VictoryType.None ? "Continuous" : v.Name.Replace("Economic ", "", StringComparison.Ordinal);

    /// <summary>What the progress counts: "coins", "Aristocrats". The Continuous Game counts Settlers.</summary>
    public static string Unit(ContentDatabase content, VictoryConditionDefinition? v)
    {
        if (v is null || v.Type == VictoryType.None) return content.FindTier("settlers")?.Name ?? "Settlers";
        if (v.Unit.Length > 0) return v.Unit;
        return v.Type switch
        {
            VictoryType.Population => "residents",
            VictoryType.Wealth => "coins",
            VictoryType.Score => "points",
            VictoryType.Military => "conquests",
            _ => v.TierId is { } t ? content.FindTier(t)?.Name ?? t : "residents",
        };
    }

    /// <summary>Label of the progress value on the result screen: "Coins", "Conquests", "Settlers".</summary>
    public static string StatLabel(ContentDatabase content, VictoryConditionDefinition? v)
    {
        if (v?.Type == VictoryType.Score) return "Score";
        var unit = Unit(content, v);
        return unit.Length == 0 ? unit : char.ToUpperInvariant(unit[0]) + unit[1..];
    }

    /// <summary>The condition's description from content.</summary>
    public static string Description(VictoryConditionDefinition v) => v.Description;

    /// <summary>A few words for the dropdown list: "coins in the treasury".</summary>
    public static string Note(ContentDatabase content, VictoryConditionDefinition v) => v.Type switch
    {
        VictoryType.None => "endless, no winner",
        VictoryType.Population => "residents of any tier",
        VictoryType.Wealth => "coins in the treasury",
        VictoryType.Score => "score points",
        VictoryType.Military => "last side standing",
        _ => HasHigherTier(content, v) ? $"{Unit(content, v)} or higher" : $"{Unit(content, v)} in your cities",
    };

    /// <summary>A tier above the condition's tier exists, so higher residents count too.</summary>
    public static bool HasHigherTier(ContentDatabase content, VictoryConditionDefinition v) =>
        v.TierId is { } id && content.FindTier(id) is { } tier && content.Tiers.Any(t => t.Order > tier.Order);

    /// <summary>"100,000".</summary>
    public static string Number(long value) => value.ToString("N0", En);

    /// <summary>"100,000 coins".</summary>
    public static string Amount(ContentDatabase content, VictoryConditionDefinition? v, long value) => $"{Number(value)} {Unit(content, v)}";

    /// <summary>"Wealth, 100,000 coins", "Military", "Continuous".</summary>
    public static string Summary(ContentDatabase content, VictoryConditionDefinition v, int? targetOverride = null)
    {
        var target = targetOverride ?? v.DefaultTarget;
        return v.HasTarget && target > 0 ? $"{ShortName(v)}, {Amount(content, v, target)}" : ShortName(v);
    }

    /// <summary>Range and step of the target stepper in the match setup.</summary>
    public static (int Min, int Max, int Step) TargetRange(VictoryConditionDefinition v)
    {
        var step = v.TargetStep > 0 ? v.TargetStep : FallbackStep;
        return v.HasTargetRange ? (Math.Max(1, v.MinTarget), Math.Max(v.MinTarget, v.MaxTarget), step) : (FallbackMin, FallbackMax, step);
    }

    /// <summary>Same player or same lobby team.</summary>
    public static bool SameSide(PlayerState a, PlayerState b) => a.Id == b.Id || (a.Team != 0 && a.Team == b.Team);

    /// <summary>Players outside the side of <paramref name="playerId"/>, in id order.</summary>
    public static List<PlayerState> Opponents(GameSimulation sim, int playerId)
    {
        sim.State.Players.TryGetValue(playerId, out var me);
        return sim.State.Players.Values.Where(p => me is null || !SameSide(me, p)).OrderBy(p => p.Id).ToList();
    }

    /// <summary>Highest warning share <paramref name="progress"/> has reached of <paramref name="target"/>, or 0.</summary>
    public static int WarningLevel(int progress, int target)
    {
        if (target <= 0) return 0;
        var level = 0;
        foreach (var percent in WarningPercents)
            if ((long)progress * 100 >= (long)target * percent) level = percent;
        return level;
    }

    /// <summary>How <paramref name="who"/> won: "You reached 100,000 coins first".</summary>
    public static string Achievement(ContentDatabase content, VictoryConditionDefinition? v, string who, int target, bool byGoal) =>
        byGoal ? $"{who} reached {Amount(content, v, target)} first" : $"{who} outlasted every rival";
}
