using System.Globalization;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Natives;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Player-facing texts of diplomacy, natives and pirates (D01): status words, tooltips and sentences around
/// the labels the simulation emits. Texts follow README rule 4 (no dashes, semicolons, arrows or ellipsis
/// characters).</summary>
internal static class DiplomacyText
{
    /// <summary>Name of a treaty level.</summary>
    public static string Status(DiplomaticStatus s) => s switch
    {
        DiplomaticStatus.War => "War",
        DiplomaticStatus.Peace => "Peace",
        DiplomaticStatus.TradeAgreement => "Trade agreement",
        DiplomaticStatus.Alliance => "Alliance",
        _ => s.ToString(),
    };

    /// <summary>Lower case name for sentences ("offers a trade agreement").</summary>
    public static string StatusArticle(DiplomaticStatus s) => s switch
    {
        DiplomaticStatus.Peace => "peace",
        DiplomaticStatus.TradeAgreement => "a trade agreement",
        DiplomaticStatus.Alliance => "an alliance",
        _ => "war",
    };

    /// <summary>Pill tone of a treaty level.</summary>
    public static Tone StatusTone(DiplomaticStatus s) => s switch
    {
        DiplomaticStatus.War => Tone.Danger,
        DiplomaticStatus.TradeAgreement => Tone.Info,
        DiplomaticStatus.Alliance => Tone.Success,
        _ => Tone.Neutral,
    };

    /// <summary>Colour of a relation value 0..100 (green from 60, amber from 35, red below).</summary>
    public static Godot.Color RelationColor(int value) =>
        value >= 60 ? UiTokens.Success : value >= 35 ? UiTokens.Warning : UiTokens.Danger;

    /// <summary>"Human" or "AI, Medium".</summary>
    public static string Kind(GameSimulation sim, PlayerState p)
    {
        if (!p.IsAi) return "Human";
        if (p.AiDifficultyId is null) return "AI";
        var name = sim.Content.FindAiDifficulty(p.AiDifficultyId)?.Name ?? p.AiDifficultyId;
        var cut = name.IndexOf(" (", StringComparison.Ordinal);
        return "AI, " + (cut > 0 ? name[..cut] : name);
    }

    /// <summary>Line for an opinion factor of <see cref="DiplomacyRules.GetOpinionBreakdown"/>: the sim label, the
    /// triangle factors with the third parties named (<paramref name="thirds"/>).</summary>
    public static string Factor(string label, string thirds) =>
        thirds.Length > 0 && label is DiplomacyRules.OpinionLabels.SharedEnemy or DiplomacyRules.OpinionLabels.TreatyWithEnemy
            ? $"{label}: {thirds}"
            : label;

    /// <summary>Mechanic tooltip of an opinion factor.</summary>
    public static string FactorHelp(string label) => label switch
    {
        DiplomacyRules.OpinionLabels.Base => "Every relation starts at 50.",
        DiplomacyRules.OpinionLabels.Trade => "Trading at each other's Trading Posts raises the relation by 1 for every 250 coins of goods, up to +25.",
        DiplomacyRules.OpinionLabels.Tribute => "Tribute you pay and demands you accept raise the relation, up to +25.",
        DiplomacyRules.OpinionLabels.Favors => "Delivering goods an AI asks for raises the relation, up to +30.",
        DiplomacyRules.OpinionLabels.Treaties => "New treaties raise the relation, ending treaties and declaring war lower it.",
        DiplomacyRules.OpinionLabels.Provocations => "Settling where they live, refusing demands and breaking reparations lower the relation.",
        DiplomacyRules.OpinionLabels.SharedIsland => "Two players on one island always feel some tension.",
        DiplomacyRules.OpinionLabels.SharedEnemy => "Every enemy you both fight raises the relation by 15, up to +30.",
        DiplomacyRules.OpinionLabels.TreatyWithEnemy => "An alliance with their enemy costs 20, a trade agreement 10, down to -30.",
        DiplomacyRules.OpinionLabels.SameTeam => "Team members are allied for the whole match.",
        _ => "",
    };

    /// <summary>Banner title of an incoming offer.</summary>
    public static string OfferTitle(DiplomaticOfferState offer, string from) => offer.Kind switch
    {
        DiplomaticOfferKind.CounterOffer => $"{from} asks {Coins(offer.GoldAmount)} for {StatusArticle(offer.ProposedStatus)}",
        DiplomaticOfferKind.Ultimatum => $"{from} demands {Coins(offer.GoldAmount)}",
        DiplomaticOfferKind.ReparationsPeace => $"{from} offers peace for reparations",
        _ => $"{from} offers {StatusArticle(offer.ProposedStatus)}",
    };

    /// <summary>What a treaty level changes, one or two sentences.</summary>
    public static string StatusEffect(DiplomaticStatus s, string other) => s switch
    {
        DiplomaticStatus.Peace => $"The war with {other} ends. Ships and soldiers stop fighting.",
        DiplomaticStatus.TradeAgreement => "You can buy and sell at each other's Trading Posts and use them as route stops. Trade slowly raises the relation.",
        DiplomaticStatus.Alliance => $"You defend each other. If someone declares war on {other}, you join that war, and {other} joins yours.",
        _ => "",
    };

    /// <summary>Game time as m:ss (h:mm:ss from one hour).</summary>
    public static string Clock(double seconds)
    {
        var s = Math.Max(0, (int)Math.Ceiling(seconds));
        return s >= 3600
            ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}"
            : $"{s / 60}:{s % 60:00}";
    }

    /// <summary>Seconds left until <paramref name="tick"/>.</summary>
    public static double SecondsUntil(GameSimulation sim, long tick) => SimTime.TicksToSeconds(Math.Max(0, tick - sim.State.Tick));

    /// <summary>"1,240 coins".</summary>
    public static string Coins(int coins) => $"{N(coins)} coins";

    /// <summary>Whole number with thousands separator.</summary>
    public static string N(long v) => v.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>Tons with at most one decimal ("4.5 t").</summary>
    public static string Tons(double t) => t.ToString(Math.Abs(t - Math.Round(t)) < 0.05 ? "0" : "0.0", CultureInfo.InvariantCulture) + " t";

    /// <summary>"+12" / "-6".</summary>
    public static string Signed(int v) => v > 0 ? $"+{v}" : v.ToString(CultureInfo.InvariantCulture);

    /// <summary>Joins names as "A", "A and B", "A, B and C".</summary>
    public static string Names(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "",
        1 => names[0],
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
    };

    /// <summary>Relation at which an AI accepts a proposal and from which it asks for coins instead of refusing
    /// (mirrors <see cref="DiplomacyRules.EvaluateAiProposal"/>).</summary>
    public static (int Accept, int Counter) AiThresholds(GameSimulation sim, int me, int ai, DiplomaticStatus proposed) => proposed switch
    {
        DiplomaticStatus.TradeAgreement => (55, 38),
        DiplomaticStatus.Alliance => (78, 65),
        DiplomaticStatus.Peace => (DiplomacyRules.ComputeStrength(sim, ai) <= DiplomacyRules.ComputeStrength(sim, me) * 1.15 ? 20 : 40, 15),
        _ => (101, 101),
    };

    // ---- natives ------------------------------------------------------------------------------------------------

    /// <summary>Name of friendship tier <paramref name="index"/> from natives.json.</summary>
    public static string Tier(GameSimulation sim, int index)
    {
        var tiers = NativeTradeRules.Def(sim).FriendshipTiers;
        return index >= 0 && index < tiers.Count ? tiers[index].Name : "";
    }

    /// <summary>Standing of the player with a tribe as pill text and tone.</summary>
    public static (string Text, Tone Tone) NativeStanding(GameSimulation sim, NativeTribeState tribe, int player)
    {
        var rel = tribe.FindRelation(player);
        if (tribe.Status == NativeTribeStatus.Destroyed) return ("Destroyed", Tone.Neutral);
        if (rel?.AtWar == true) return ("At war", Tone.Danger);
        if (tribe.Status == NativeTribeStatus.Relocating) return ("Moving", Tone.Warning);
        if (rel?.Discovered != true) return ("Not met", Tone.Neutral);
        var tier = NativeTradeRules.FriendshipTier(sim, rel);
        return (Tier(sim, tier), tier >= 2 ? Tone.Success : tier == 1 ? Tone.Info : Tone.Neutral);
    }

    /// <summary>Name of a good.</summary>
    public static string Good(GameSimulation sim, string id) => sim.Content.FindResource(id)?.Name ?? id;

    /// <summary>"Cloth or Alcohol".</summary>
    public static string AcceptedGoods(GameSimulation sim) =>
        string.Join(" or ", NativeTradeRules.Def(sim).AcceptedGoods.Select(g => Good(sim, g)));
}
