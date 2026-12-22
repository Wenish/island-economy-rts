using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-068: Diplomacy overview and actions — treaties, transparent opinion breakdown tooltip,
/// tribute, counteroffers/ultimatums/reparations peace, and goods relief favors.</summary>
public sealed partial class DiplomacyWindow : UiWindow
{
    private VBoxContainer _list = null!;
    private Label _header = null!;

    protected override void Build()
    {
        _header = Small();
        _header.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _header.CustomMinimumSize = new Vector2(500, 0);
        Body.AddChild(_header);

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(520, 320), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _list = new VBoxContainer();
        _list.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_list);
        Body.AddChild(scroll);
    }

    public override void Refresh()
    {
        _header.Text = Sim.State.Match.PeacefulMode
            ? "Friedensmodus aktiv: Kriegserklärungen sind deaktiviert."
            : "Verträge, Beziehungen (Hover für Details), Tribut und Hilfslieferungen.";

        ClearChildren(_list);
        foreach (var other in Sim.State.Players.Values)
        {
            if (other.Id == Player) continue;
            _list.AddChild(BuildPlayerCard(other));
        }
        if (_list.GetChildCount() == 0)
            _list.AddChild(Small("Keine anderen Spieler in dieser Partie."));
    }

    private Control BuildPlayerCard(PlayerState other)
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 4);

        var status = DiplomacyRules.GetStatus(Sim, Player, other.Id);
        var fixedTeam = DiplomacyRules.AreFixedTeamAllies(Sim, Player, other.Id);
        var breakdown = DiplomacyRules.GetOpinionBreakdown(Sim, Player, other.Id);
        var rel = DiplomacyRules.GetRelation(Sim, Player, other.Id);

        // Top row: player name, status badge, opinion with +/- tooltip
        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 8);
        var nameLabel = Small($"{other.Name}{(other.IsAi ? " (KI)" : "")}");
        nameLabel.CustomMinimumSize = new Vector2(150, 0);
        top.AddChild(nameLabel);

        var statusText = fixedTeam ? "Team-Bündnis" : status switch
        {
            DiplomaticStatus.War => "Krieg",
            DiplomaticStatus.Peace => "Frieden",
            DiplomaticStatus.TradeAgreement => "Handelspakt",
            DiplomaticStatus.Alliance => "Bündnis",
            _ => status.ToString(),
        };
        var statusColor = status switch
        {
            DiplomaticStatus.War => Palette.UiBad,
            DiplomaticStatus.TradeAgreement or DiplomaticStatus.Alliance => Palette.UiGood,
            _ => Palette.UiTextDim,
        };
        var statusLabel = Small(statusText, statusColor);
        statusLabel.CustomMinimumSize = new Vector2(110, 0);
        top.AddChild(statusLabel);

        var thumb = breakdown.Total >= 60 ? "▲" : breakdown.Total <= 35 ? "▼" : "●";
        var opinionLabel = Small($"{thumb} Beziehung: {breakdown.Total}/100", breakdown.Total >= 60 ? Palette.UiGood : breakdown.Total <= 35 ? Palette.UiBad : Palette.UiTextDim);
        opinionLabel.MouseFilter = MouseFilterEnum.Stop;
        opinionLabel.TooltipText = string.Join("\n", breakdown.Factors.Select(f => $"{(f.Delta >= 0 ? "+" : "")}{f.Delta}  {f.Label}"));
        top.AddChild(opinionLabel);
        box.AddChild(top);

        // Active trade offers across this player's settlements
        var offersSummary = FormatPlayerOffers(other.Id);
        var offersLabel = Small(offersSummary, offersSummary.StartsWith("Keine ") ? Palette.UiTextDim : Palette.UiText);
        offersLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(offersLabel);

        // Active reparations info
        if (rel?.Reparations is { } rep)
        {
            var mins = Math.Max(1, (int)Math.Ceiling(rep.RemainingTicks / (double)(SimConstants.TicksPerSecond * 60)));
            var dir = rep.PayerId == Player ? $"Du zahlst {rep.GoldPerMinute} Taler/Min." : $"Du erhältst {rep.GoldPerMinute} Taler/Min.";
            box.AddChild(Small($"Reparationen: {dir} (noch ~{mins} Min.)", new Color(1f, 0.86f, 0.45f)));
        }

        // Incoming offer / counteroffer / ultimatum / reparations peace
        if (rel?.PendingOffer is { } offer && offer.TargetId == Player)
        {
            var offerRow = new HBoxContainer();
            offerRow.AddThemeConstantOverride("separation", 6);
            var desc = offer.Kind switch
            {
                DiplomaticOfferKind.CounterOffer => $"Gegenangebot ({offer.ProposedStatus}): {offer.GoldAmount} Taler",
                DiplomaticOfferKind.Ultimatum => $"Ultimatum: zahle {offer.GoldAmount} Taler!",
                DiplomaticOfferKind.ReparationsPeace => $"Friedensangebot: {offer.ReparationsGoldPerMinute} Taler/Min. für {offer.ReparationsDurationTicks / (SimConstants.TicksPerSecond * 60)} Min.",
                _ => $"Angebot: {offer.ProposedStatus}",
            };
            offerRow.AddChild(Small(desc, new Color(1f, 0.86f, 0.45f)));
            var oid = other.Id;
            offerRow.AddChild(SmallButton("Annehmen", () => Submit(new RespondDiplomacyCommand(oid, true))));
            offerRow.AddChild(SmallButton("Ablehnen", () => Submit(new RespondDiplomacyCommand(oid, false))));
            box.AddChild(offerRow);
        }

        // Active goods favor
        if (rel?.ActiveFavor is { } favor && favor.TargetPlayerId == Player)
        {
            var favorRow = new HBoxContainer();
            favorRow.AddThemeConstantOverride("separation", 6);
            var goodName = GameText.ResourceName(Sim, favor.ResourceId);
            favorRow.AddChild(Small($"Hilfslieferung: {favor.Amount} {goodName} → +{favor.GoldReward} Taler, +{favor.OpinionReward} Beziehung", Palette.UiGood));
            var dockedShip = FindDockedShipForFavor(favor);
            if (dockedShip != 0)
            {
                var sid = dockedShip;
                var oid = other.Id;
                favorRow.AddChild(SmallButton("Liefern", () => Submit(new DeliverFavorCommand(sid, oid))));
            }
            box.AddChild(favorRow);
        }

        // Action buttons
        if (!fixedTeam)
        {
            var actions = new HBoxContainer();
            actions.AddThemeConstantOverride("separation", 4);
            var oid = other.Id;

            if (status == DiplomaticStatus.War)
                actions.AddChild(SmallButton("Frieden anbieten", () => Submit(new ProposeDiplomacyCommand(oid, DiplomaticStatus.Peace))));
            else if (status == DiplomaticStatus.Peace)
                actions.AddChild(SmallButton("Handelspakt", () => Submit(new ProposeDiplomacyCommand(oid, DiplomaticStatus.TradeAgreement))));
            else if (status == DiplomaticStatus.TradeAgreement)
            {
                actions.AddChild(SmallButton("Bündnis", () => Submit(new ProposeDiplomacyCommand(oid, DiplomaticStatus.Alliance))));
                actions.AddChild(SmallButton("Kündigen", () => Submit(new CancelTreatyCommand(oid))));
            }
            else if (status == DiplomaticStatus.Alliance)
                actions.AddChild(SmallButton("Kündigen", () => Submit(new CancelTreatyCommand(oid))));

            actions.AddChild(SmallButton("Tribut 500", () => Submit(new SendTributeCommand(oid, 500))));

            if (status != DiplomaticStatus.War && !Sim.State.Match.PeacefulMode)
                actions.AddChild(SmallButton("Krieg erklären", () => Submit(new DeclareWarCommand(oid))));

            box.AddChild(actions);
        }

        box.AddChild(new HSeparator());
        return box;
    }

    private int FindDockedShipForFavor(DiplomaticFavorState favor)
    {
        foreach (var ship in Sim.State.Ships.Values)
            if (ship.OwnerId == Player && ship.DockedAtId == favor.SettlementId && ship.CargoAmount(favor.ResourceId) >= favor.Amount)
                return ship.Id;
        return 0;
    }

    private string FormatPlayerOffers(int ownerId)
    {
        var items = new List<string>();
        foreach (var s in Sim.State.Settlements.Values)
        {
            if (s.OwnerId != ownerId || s.TradeOffers.Count == 0) continue;
            foreach (var o in s.TradeOffers)
            {
                var dir = o.Mode == TradeOfferMode.Sell ? "Verkauft" : "Kauft";
                items.Add($"{dir} {GameText.ResourceName(Sim, o.Resource)} ({o.Price}c)");
            }
        }
        return items.Count == 0 ? "Keine aktiven Handelsangebote." : $"Handelsangebote: {string.Join(", ", items)}";
    }

    private void Submit(IGameCommand cmd) => Driver.Submit(cmd);
}
