using System.Globalization;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Stock of one good on one island as the HUD shows it (top bar chip, stock dropdown).</summary>
/// <param name="Produced">Estimated production per minute (recipes x utilisation).</param>
/// <param name="Used">Estimated use per minute (recipes and residents).</param>
/// <param name="Net">Stock change per minute: measured over the last 2 minutes when known, else produced minus used.</param>
/// <param name="MinutesLeft">Minutes until empty at the current net loss (null when not falling).</param>
public readonly record struct GoodsStockInfo(ResourceDefinition Good, int Amount, int Capacity, double Produced, double Used,
    double Net, double? MinutesLeft, GoodsState State)
{
    /// <summary>Short state line for lists ("Empty in 20 min", "Storage full", "Not produced"), empty when normal.</summary>
    public string StateText => State switch
    {
        GoodsState.Empty => "Empty",
        GoodsState.Full => "Storage full",
        GoodsState.EmptySoon or GoodsState.Low when MinutesLeft is { } m => $"Empty in {GoodsStock.Minutes(m)} min",
        GoodsState.Low => "Running low",
        _ when Amount == 0 && Produced < 0.01 && Used < 0.01 => "Not produced",
        _ => "",
    };

    /// <summary>Colour of <see cref="StateText"/>.</summary>
    public Godot.Color StateColor => State switch
    {
        GoodsState.Empty or GoodsState.EmptySoon => UiTokens.DangerText,
        GoodsState.Low => UiTokens.Warning,
        _ => UiTokens.Text3,
    };

    /// <summary>Urgency rank for sorting (0 = most urgent).</summary>
    public int Urgency => State switch
    {
        GoodsState.Empty => 0,
        GoodsState.EmptySoon => 1,
        GoodsState.Low => 2,
        _ => 3,
    };
}

/// <summary>Goods chip thresholds (design README "Goods chip thresholds"): low under 10 minutes of use or under 20 %
/// of capacity while the stock falls, empty soon under 25 minutes with no production, empty while needed, full at
/// capacity. Rates come from
/// the client-side <see cref="EconomyHistory"/> (presentation only).</summary>
public static class GoodsStock
{
    /// <summary>Minutes of use under which a good counts as running low.</summary>
    public const double LowMinutes = 10;
    /// <summary>Share of capacity under which a used good counts as running low.</summary>
    public const double LowShare = 0.2;
    /// <summary>Minutes under which a good without production counts as empty soon.</summary>
    public const double EmptySoonMinutes = 25;

    /// <summary>Stock info of <paramref name="good"/> in <paramref name="settlement"/>.</summary>
    public static GoodsStockInfo Compute(GameSimulation sim, EconomyHistory history, SettlementState settlement, ResourceDefinition good)
    {
        var amount = settlement.GetAmount(good.Id);
        var capacity = settlement.Capacity;
        history.TryRates(settlement.Id, history.GoodIndex(good.Id), out var produced, out var used, out var measured);
        var net = measured ?? produced - used;
        return Classify(good, amount, capacity, produced, used, net);
    }

    /// <summary>Pure threshold rule (testable without a simulation).</summary>
    public static GoodsStockInfo Classify(ResourceDefinition good, int amount, int capacity, double produced, double used, double net)
    {
        var drain = net < -0.01 ? -net : 0;
        double? minutesLeft = drain > 0 ? amount / drain : null;
        var use = Math.Max(used, drain);
        // A good only counts as short while more leaves the store than arrives. Chains that pass a good straight
        // from producer to processor keep its stock near zero without a problem.
        var deficit = drain > 0 || used > produced + 0.01;
        GoodsState state;
        if (capacity > 0 && amount >= capacity) state = GoodsState.Full;
        else if (amount <= 0 && use > 0.01 && deficit) state = GoodsState.Empty;
        else if (minutesLeft < EmptySoonMinutes && produced < 0.01) state = GoodsState.EmptySoon;
        else if (deficit && use > 0.01 && (amount / use < LowMinutes || (capacity > 0 && amount < capacity * LowShare))) state = GoodsState.Low;
        else state = GoodsState.Normal;
        return new GoodsStockInfo(good, amount, capacity, produced, used, net, minutesLeft, state);
    }

    /// <summary>Whole minutes for texts, at least 1.</summary>
    public static int Minutes(double m) => Math.Max(1, (int)Math.Round(m));

    /// <summary>"+1.2 / min", "-0.4 / min", "0.0 / min".</summary>
    public static string Rate(double perMinute)
    {
        var v = Math.Abs(perMinute) < 0.05 ? 0 : perMinute;
        var s = Math.Abs(v).ToString("0.0", CultureInfo.InvariantCulture);
        return (v > 0 ? "+" : v < 0 ? "-" : "") + s + " / min";
    }

    /// <summary>Colour of a rate: green rising, red falling, text3 flat.</summary>
    public static Godot.Color RateColor(double perMinute) =>
        perMinute >= 0.05 ? UiTokens.Success : perMinute <= -0.05 ? UiTokens.DangerText : UiTokens.Text3;

    /// <summary>Tooltip of a goods chip or stock row: stock, capacity, production and use per minute.</summary>
    public static TooltipSpec Tooltip(GoodsStockInfo info, string islandName, string footer)
    {
        var body = $"{info.Amount} of {info.Capacity} in stock. Produced {Num(info.Produced)} / min, used {Num(info.Used)} / min.";
        var state = info.State switch
        {
            GoodsState.Empty => "Storage is empty and the good is needed.",
            GoodsState.EmptySoon or GoodsState.Low when info.MinutesLeft is { } m => $"Runs out in about {Minutes(m)} min at this rate.",
            GoodsState.Low => "Running low compared to its use.",
            GoodsState.Full => "Storage is full. More production is wasted until you build more storage or sell.",
            _ => null,
        };
        if (state is not null) body += "\n\n" + state;
        return new TooltipSpec($"{info.Good.Name} on {islandName}", body, footer);
    }

    /// <summary>Lets a label whose text changes at runtime cut long text with three dots (Godot overrun, ASCII dots
    /// per text rule 4) and show the full text as tooltip.</summary>
    public static T Cut<T>(T label) where T : Godot.Label
    {
        label.ClipText = true;
        label.TextOverrunBehavior = Godot.TextServer.OverrunBehavior.TrimEllipsis;
        label.EllipsisChar = "...";
        label.SizeFlagsHorizontal |= Godot.Control.SizeFlags.Expand;
        label.CustomMinimumSize = new Godot.Vector2(8, label.CustomMinimumSize.Y);
        return label;
    }

    private static string Num(double v) => Math.Abs(v).ToString("0.0", CultureInfo.InvariantCulture);
}
