using Godot;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Simulation events as notifications (H01) and Events log entries (DD-064).</summary>
public sealed partial class Hud
{
    private void OnSimEvent(SimEvent e)
    {
        if (e.Type == SimEventType.PlayerDefeated && e.PlayerId != Player)
        {
            if (Sim.State.Players.TryGetValue(e.PlayerId, out var loser)) Report(e, $"{loser.Name} has been defeated", Palette.UiGood);
            return;
        }
        if (e.PlayerId != Player && e.PlayerId != SimConstants.NoPlayer) return;
        switch (e.Type)
        {
            // DD-071..073 land military.
            case SimEventType.UnitTrained:
                Report(e, $"Unit trained: {UnitName(e.Message)}", Palette.UiGood);
                break;
            case SimEventType.UnitKilled:
                Report(e, $"Your {UnitName(e.Message)} was killed", Palette.UiBad);
                break;
            case SimEventType.EmbarkShipFull:
                Report(e, $"{ShipName(e.EntityId)} is full: {e.Value} unit(s) stay ashore", new Color(1f, 0.8f, 0.45f));
                break;
            case SimEventType.SettlementConquered:
                Report(e, $"You conquered {e.Message ?? "a settlement"}!", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.SettlementLost:
                Report(e, $"{e.Message ?? "A settlement"} was captured by {PlayerName((int)e.Value)}", Palette.UiBad);
                SoundFx.Play(Sfx.Reject);
                break;
            case SimEventType.PlayerDefeated:
                Report(e, "You have been defeated: no settlement, ship or land unit left", Palette.UiBad);
                break;
            case SimEventType.CommandRejected:
                Toast(GameText.Rejection(e.Reason, e.Message), Palette.UiBad);
                SoundFx.Play(Sfx.Reject);
                break;
            case SimEventType.BuildingPlaced:
                SoundFx.Play(Sfx.Place);
                break;
            case SimEventType.SettlementFounded:
                if (Sim.State.Settlements.TryGetValue(e.EntityId, out var s)) Report(e, $"Settlement founded: {s.Name}", Palette.UiGood);
                if (_tool.Mode == ToolMode.FoundSettlement) _tool.Cancel();
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.ShipBuilt:
                if (Sim.State.Ships.TryGetValue(e.EntityId, out var ship)) Report(e, $"Ship launched: {ship.Name}", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.ResidenceUpgraded:
                Toast($"Residence upgraded to {Sim.Content.FindBuilding(e.Message ?? "")?.Name ?? "next tier"}", Palette.UiGood);
                break;
            case SimEventType.ResidenceDowngraded:
                Report(e, $"Residence downgraded to {Sim.Content.FindBuilding(e.Message ?? "")?.Name ?? "a lower tier"} (needs unmet)", Palette.UiBad);
                break;
            case SimEventType.TradingPostUpgraded:
                Report(e, $"Trading Post upgraded to {e.Message ?? "the next tier"}", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.RouteWarning:
                if (Sim.State.TradeRoutes.TryGetValue(e.EntityId, out var route) && Enum.IsDefined(typeof(RouteWarning), (int)e.Value))
                    Report(e, $"{route.Name}: {GameText.Warning((RouteWarning)(int)e.Value)}", new Color(1f, 0.8f, 0.45f));
                break;
            case SimEventType.Notification:
                if (e.Reason == 0 && e.CommandType is not null) break; // batch placement summary: placement sounds suffice
                if (!string.IsNullOrEmpty(e.Message)) Toast(e.Reason != 0 ? GameText.Rejection(e.Reason, e.Message) : e.Message, new Color(1f, 0.8f, 0.45f));
                break;
            case SimEventType.GameSpeedChanged:
                _refresh = 0;
                break;
            case SimEventType.MatchEnded:
                Report(e, "The match has ended", Palette.UiText);
                break;
            // DD-049 disasters (only the owner's own buildings reach this point).
            case SimEventType.BuildingCaughtFire:
                Report(e, $"Fire! {BuildingName(e.Message)} is burning", Palette.UiBad);
                break;
            case SimEventType.FireExtinguished:
                Report(e, $"Fire at {BuildingName(e.Message)} put out", Palette.UiGood);
                break;
            case SimEventType.BuildingBurnedDown:
                Report(e, $"{BuildingName(e.Message)} burned down", Palette.UiBad);
                break;
            case SimEventType.PlagueOutbreak:
                Report(e, $"Plague outbreak in a {BuildingName(e.Message)}", Palette.UiBad);
                break;
            case SimEventType.PlagueEnded:
                Report(e, e.Value != 0 ? $"Doctor cured the plague in a {BuildingName(e.Message)}" : $"Plague in a {BuildingName(e.Message)} has ended", Palette.UiGood);
                break;
            // DD-059: one shared text so repeated emigration from several houses stacks into one toast.
            case SimEventType.ResidentsEmigrated:
                Report(e, "Unhappy residents are leaving their houses", new Color(1f, 0.8f, 0.45f));
                break;
            case SimEventType.ResidenceDecayed:
                Report(e, $"An empty {BuildingName(e.Message)} has fallen into ruin", Palette.UiBad);
                break;
            case SimEventType.ShipRepaired:
                if (Sim.State.Ships.TryGetValue(e.EntityId, out var repaired)) Report(e, $"Ship repaired: {repaired.Name}", Palette.UiGood);
                break;
            case SimEventType.SettlementTradeExecuted:
                if (Sim.State.Settlements.TryGetValue(e.EntityId, out var traded))
                    Report(e, $"{traded.Name} {(e.Value > 0 ? "sold" : "bought")} {Math.Abs(e.Value)} {GameText.ResourceName(Sim, e.Message ?? "")} {(e.Value > 0 ? "to" : "from")} another player", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.MarketCartLost:
                Report(e, "A market cart was lost with its building", Palette.UiBad);
                break;
            case SimEventType.MonumentUnlocked:
                Report(e, "Your citizens are proud: the Monument can now be built", Palette.UiGood);
                _refresh = 0;
                break;
            case SimEventType.TriumphalArchUnlocked:
                var beaten = Sim.State.Players.TryGetValue(e.EntityId, out var victim) ? victim.Name : "an opponent";
                Report(e, $"Victory over {beaten}: you may build a Triumphal Arch ({e.Value} earned)", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                _refresh = 0;
                break;
            case SimEventType.BuildingCompleted when Sim.Content.FindBuilding(e.Message ?? "")?.TaxTolerance is { } tolerance:
                Report(e, $"{BuildingName(e.Message)} completed: {Sim.Content.FindTier(tolerance.TierId)?.Name ?? tolerance.TierId} tolerate higher taxes for a while", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.ShipSold:
                if (Sim.State.Ships.TryGetValue(e.EntityId, out var sold))
                    Report(e, e.Value > 0 ? $"{sold.Name} sold for {e.Value:N0} coins" : $"Bought {sold.Name} for {-e.Value:N0} coins", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.MineDepleted:
                Report(e, $"The ore under your {BuildingName(e.Message)} is exhausted", Palette.UiBad);
                break;
            case SimEventType.ShipDestroyed:
                Report(e, $"Your {Sim.Content.FindShip(e.Message ?? "")?.Name ?? "ship"} was sunk in naval combat", Palette.UiBad);
                break;
            // Own trades are the player's doing (or a route's): logged without a toast.
            case SimEventType.TradeExecuted when e.Value != 0:
            {
                var visitor = Sim.State.Ships.TryGetValue(e.EntityId, out var tradeShip) ? tradeShip.Name
                    : Sim.State.MarketCarts.TryGetValue(e.EntityId, out var cart) ? cart.Name : "Your ship";
                var verb = e.Value < 0 ? "bought" : "sold";
                Log(e, $"{visitor} {verb} {Math.Abs(e.Value)} {GameText.ResourceName(Sim, e.Message ?? "")}", Palette.UiText);
                break;
            }
            default:
                OnCombatOrPirateEvent(e);
                break;
        }
    }

    private static readonly Color PirateWarn = new(1f, 0.7f, 0.4f);

    /// <summary>DD-069 building combat and pirate events (Value carries the crew id), DD-083 native events (Value
    /// carries the tribe id).</summary>
    private void OnCombatOrPirateEvent(SimEvent e)
    {
        var crew = PirateView.CrewName(Sim, (int)e.Value);
        switch (e.Type)
        {
            // Every shot is an event: a merged toast only, no log spam.
            case SimEventType.BuildingAttacked:
            {
                var name = BuildingName(Sim.State.Buildings.TryGetValue(e.EntityId, out var hit) ? hit.DefId : null);
                var id = e.EntityId;
                var hitTick = Sim.CurrentTick;
                _lastHit[id] = hitTick;
                Notifications.Push(new Notice(NotificationPriority.Urgent, $"Your {name} is under fire", "Send ships or units to defend it, or repair it after the attack.",
                    NotificationStack.Clock(e.Tick), BuildingCenter(id), $"Go to {name}",
                    () => !Sim.State.Buildings.ContainsKey(id) || Sim.CurrentTick - _lastHit.GetValueOrDefault(id) > SimTime.SecondsToTicks(20),
                    Key: $"attack:{id}"));
                break;
            }
            case SimEventType.BuildingDestroyed:
                Report(e, $"Your {BuildingName(e.Message)} was destroyed", Palette.UiBad);
                break;
            case SimEventType.BuildingRepaired:
                Report(e, $"{BuildingName(e.Message)} repaired", Palette.UiGood);
                break;
            case SimEventType.PirateWaveArrived:
                Report(e, e.Message == "return" ? $"{crew} are back, their hideout is unknown" : $"Pirate sails sighted: {crew} have arrived", PirateWarn);
                break;
            case SimEventType.PirateRaidWarning:
                Report(e, $"{crew} are closing in on {SettlementName(e.EntityId)}", PirateWarn);
                break;
            case SimEventType.PirateRaid:
                Report(e, $"{crew} raided {SettlementName(e.EntityId)}{LootText(e.Message)}", Palette.UiBad);
                break;
            case SimEventType.PirateRaidAborted:
                Report(e, $"{crew} called off their raid on {SettlementName(e.EntityId)}", Palette.UiGood);
                break;
            case SimEventType.PirateNestFounded:
                Report(e, KnowsCrew((int)e.Value) ? $"{crew} have built a nest" : "Rumours say a pirate crew has built a nest", PirateWarn);
                break;
            case SimEventType.PirateNestUpgraded:
                if (KnowsCrew((int)e.Value)) Report(e, $"{crew} expanded their nest: {e.Message}", PirateWarn);
                break;
            case SimEventType.PirateRevierExpanded:
                if (KnowsCrew((int)e.Value)) Report(e, $"{crew} have extended their waters", PirateWarn);
                break;
            case SimEventType.PirateNoNestSite:
                // Emitted on every retry: log each crew and reason once.
                if (_noSiteLogged.Add((e.Value, e.Message ?? "")))
                    Log(e, $"{crew} found no place for a hideout ({NoSiteText(e.Message)})", Palette.UiTextDim);
                break;
            case SimEventType.PirateNestDestroyed:
                Report(e, e.Message == Player.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    ? $"The nest of {crew} is destroyed. The bounty is yours!" : $"The nest of {crew} was destroyed", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.PirateIntelUpdated when e.Message is "rumor" or "known":
                Report(e, e.Message == "known" ? $"The waters of {crew} are now known" : $"Rumours of {crew} reach your harbours", PirateWarn);
                break;
            case SimEventType.PirateTributePaid:
                Report(e, e.Message == "contract" ? $"{crew} are now hunting your rival" : $"Tribute paid: {crew} leave you alone for now", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.PirateTributeVoided:
                Report(e, $"You attacked {crew}: your tribute is void", PirateWarn);
                break;
            case SimEventType.PiratesHiredAgainstYou:
                Report(e, $"Someone has hired {crew} against you", Palette.UiBad);
                break;
            case SimEventType.PirateCrewClash:
                Report(e, $"Pirate crews clash: {PirateView.CrewName(Sim, ParseInt(e.Message))} sank a ship of {crew}", PirateWarn);
                break;
            case SimEventType.PirateWaveDefeated:
                Report(e, e.Message == "final" ? $"{crew} are defeated for good" : $"{crew} are beaten, but they will return", Palette.UiGood);
                break;
            case SimEventType.PirateShipSurrendered:
                Report(e, $"{ShipName(e.EntityId)} struck its colours to {crew}{(e.Message == "auto" ? " (automatic)" : "")}", PirateWarn);
                break;
            case SimEventType.PirateShipPlundered:
                Report(e, $"{crew} plundered {ShipName(e.EntityId)}{LootText(e.Message)}", Palette.UiBad);
                break;
            // DD-083 natives.
            case SimEventType.NativeVillageDiscovered:
                Report(e, $"You discovered the village of {e.Message ?? "a native tribe"}: barter goods for their wares", Palette.UiGood);
                break;
            case SimEventType.NativeWarDeclared:
                Report(e, $"You are at war with {e.Message ?? "the natives"}", Palette.UiBad);
                break;
            case SimEventType.NativeVillageDestroyed:
                if (e.PlayerId == Player)
                {
                    Report(e, e.EntityId != 0
                        ? $"The village of {e.Message} is destroyed. A curse of drought lies on {SettlementName(e.EntityId)}"
                        : $"The village of {e.Message} is destroyed. Its spirits curse you", Palette.UiBad);
                    SoundFx.Play(Sfx.Reject);
                }
                else Report(e, $"The village of {e.Message ?? "a native tribe"} was destroyed", new Color(1f, 0.8f, 0.45f));
                break;
            case SimEventType.NativeRelocationRequested:
                Report(e, $"{NativeView.TribeName(Sim, (int)e.Value)} accepted your goods and are moving away", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.NativeVillageRelocated:
                Report(e, $"{NativeView.TribeName(Sim, (int)e.Value)} have settled their new village. The old land is free", Palette.UiGood);
                break;
        }
    }

    private readonly HashSet<(long, string)> _noSiteLogged = [];

    private static string NoSiteText(string? reason) => reason switch
    {
        nameof(PirateNoSiteReason.NoFreeIsland) => "no free island left",
        nameof(PirateNoSiteReason.NoValidSite) => "no island with room for a nest",
        nameof(PirateNoSiteReason.NoReachableWater) => "no reachable water",
        _ => reason ?? "",
    };

    private bool KnowsCrew(int crewId) =>
        Sim.State.Players.TryGetValue(Player, out var p) && p.PirateIntel is { } known && known.TryGetValue(crewId, out var intel)
        && intel?.Level == PirateIntelLevel.Known;

    private string SettlementName(int id) => Sim.State.Settlements.TryGetValue(id, out var s) ? s.Name : "your Trading Post";
    private string ShipName(int id) => Sim.State.Ships.TryGetValue(id, out var s) ? s.Name : "Your ship";
    private static int ParseInt(string? s) => int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;

    /// <summary>": 5 Wood, 2 Tools" from the sim's "res:amount,…" summary.</summary>
    private string LootText(string? summary)
    {
        if (string.IsNullOrEmpty(summary)) return "";
        var parts = new List<string>();
        foreach (var item in summary.Split(','))
        {
            var i = item.IndexOf(':');
            if (i > 0) parts.Add($"{item[(i + 1)..]} {GameText.ResourceName(Sim, item[..i])}");
        }
        return parts.Count > 0 ? ": " + string.Join(", ", parts) : "";
    }

    private Vector3? PirateLocation(SimEvent e)
    {
        var crewId = (int)e.Value;
        switch (e.Type)
        {
            case SimEventType.PirateRaidWarning or SimEventType.PirateRaid or SimEventType.PirateRaidAborted:
                return Sim.State.Settlements.TryGetValue(e.EntityId, out var s) ? BuildingCenter(s.TradingPostBuildingId) : null;
            case SimEventType.PirateWaveArrived or SimEventType.PirateTributePaid or SimEventType.PirateCrewClash
                or SimEventType.PirateShipSurrendered or SimEventType.PirateShipPlundered:
                return Sim.State.Ships.TryGetValue(e.EntityId, out var ship) ? new Vector3((float)ship.X, 0, (float)ship.Y) : null;
            case SimEventType.PirateNestFounded or SimEventType.PirateNestUpgraded or SimEventType.PirateNestDestroyed or SimEventType.PirateIntelUpdated
                or SimEventType.PirateRevierExpanded:
                foreach (var z in PirateView.Zones(Sim, Player))
                    if (z.Crew.Id == crewId) return new Vector3(z.Center.X, 0, z.Center.Y);
                return e.Type == SimEventType.PirateNestDestroyed ? BuildingCenter(e.EntityId) : null;
            default:
                return null;
        }
    }

    /// <summary>DD-064: toast plus an entry in the event list.</summary>
    private readonly Dictionary<int, long> _lastHit = new();

    /// <summary>DD-064: notification (H01 priority, jump, resolve rule) plus an entry in the Events log.</summary>
    private void Report(SimEvent e, string text, Color color)
    {
        var location = EventLocation(e);
        var priority = NotificationRules.Priority(e.Type, color);
        Notifications.Push(new Notice(priority, text, null, NotificationStack.Clock(e.Tick), location,
            location is null ? null : LinkText(e), priority == NotificationPriority.Urgent ? ResolveRule(e) : null));
        Log(e, text, color);
    }

    /// <summary>Jump text of a notification: "Go to Weaver" for building events, "Show on map" otherwise.</summary>
    private string LinkText(SimEvent e)
    {
        switch (e.Type)
        {
            case SimEventType.SettlementFounded or SimEventType.SettlementTradeExecuted or SimEventType.SettlementConquered
                or SimEventType.SettlementLost or SimEventType.PirateRaidWarning or SimEventType.PirateRaid or SimEventType.PirateRaidAborted:
                return "Go to Trading Post";
            case SimEventType.ShipBuilt or SimEventType.ShipRepaired or SimEventType.ShipSold or SimEventType.EmbarkShipFull
                or SimEventType.PirateShipPlundered or SimEventType.PirateShipSurrendered:
                return "Go to ship";
        }
        if (Sim.State.Buildings.TryGetValue(e.EntityId, out var b) && Sim.Content.FindBuilding(b.DefId) is { } def) return $"Go to {def.Name}";
        if (Sim.Content.FindBuilding(e.Message ?? "") is { } named) return $"Go to {named.Name}";
        return "Show on map";
    }

    /// <summary>When an urgent notification counts as solved: fire out, plague over, raid over. Null = stays until
    /// closed (or until it drops out of the list).</summary>
    private Func<bool>? ResolveRule(SimEvent e)
    {
        var id = e.EntityId;
        var start = Sim.CurrentTick;
        return e.Type switch
        {
            SimEventType.BuildingCaughtFire => () => !Sim.State.Buildings.TryGetValue(id, out var b) || b.FireTicks <= 0,
            SimEventType.PlagueOutbreak => () => !Sim.State.Buildings.TryGetValue(id, out var b) || (b.Residence?.PlagueTicks ?? 0) <= 0,
            SimEventType.PirateRaidWarning or SimEventType.PirateRaid => () => Sim.CurrentTick - start > SimTime.SecondsToTicks(120),
            _ => null,
        };
    }

    private void Log(SimEvent e, string text, Color color) =>
        EventLog.Add((long)SimTime.TicksToSeconds(e.Tick), text, color, EventLocation(e));

    /// <summary>World position an event refers to (building, ship, settlement or market cart), if it still exists.</summary>
    private Vector3? EventLocation(SimEvent e)
    {
        switch (e.Type)
        {
            case SimEventType.ShipBuilt or SimEventType.ShipRepaired or SimEventType.ShipSold or SimEventType.TradeExecuted:
                if (Sim.State.Ships.TryGetValue(e.EntityId, out var ship)) return new Vector3((float)ship.X, 0, (float)ship.Y);
                if (Sim.State.MarketCarts.TryGetValue(e.EntityId, out var cart)) return new Vector3((float)cart.X, 0, (float)cart.Y);
                return null;
            case SimEventType.SettlementFounded or SimEventType.SettlementTradeExecuted:
                return Sim.State.Settlements.TryGetValue(e.EntityId, out var s) ? BuildingCenter(s.TradingPostBuildingId) : null;
            case SimEventType.MarketCartLost:
                return BuildingCenter((int)e.Value);
            case SimEventType.RouteWarning or SimEventType.MatchEnded or SimEventType.MonumentUnlocked or SimEventType.Notification:
                return null;
            // DD-071..073 military events.
            case SimEventType.UnitTrained:
                return Sim.State.Units.TryGetValue(e.EntityId, out var unit) ? new Vector3((float)unit.X, 0, (float)unit.Y) : BuildingCenter((int)e.Value);
            case SimEventType.UnitKilled or SimEventType.PlayerDefeated or SimEventType.UnitAttacked or SimEventType.TriumphalArchUnlocked:
                return null;
            case SimEventType.EmbarkShipFull:
                return Sim.State.Ships.TryGetValue(e.EntityId, out var full) ? new Vector3((float)full.X, 0, (float)full.Y) : null;
            case SimEventType.SettlementConquered or SimEventType.SettlementLost:
                return Sim.State.Settlements.TryGetValue(e.EntityId, out var taken) ? BuildingCenter(taken.TradingPostBuildingId) : null;
            case SimEventType.NativeVillageDiscovered or SimEventType.NativeWarDeclared or SimEventType.NativeRelocationRequested
                or SimEventType.NativeVillageRelocated:
                return NativeView.Tribe(Sim, (int)e.Value) is { } tribe ? BuildingCenter(tribe.ChiefHutBuildingId) : null;
            case SimEventType.NativeVillageDestroyed:
                return Sim.State.Settlements.TryGetValue(e.EntityId, out var drought) ? BuildingCenter(drought.TradingPostBuildingId) : null;
            case >= SimEventType.PirateWaveArrived:
                return PirateLocation(e);
            default:
                return BuildingCenter(e.EntityId);
        }
    }

    private Vector3? BuildingCenter(int buildingId)
    {
        if (!Sim.State.Buildings.TryGetValue(buildingId, out var b) || Sim.Content.FindBuilding(b.DefId) is not { } def) return null;
        var (x, y) = Simulation.World.Footprint.Center(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
        return new Vector3((float)x, 0, (float)y);
    }

    private string BuildingName(string? defId) => Sim.Content.FindBuilding(defId ?? "")?.Name ?? "building";
    private string UnitName(string? defId) => Sim.Content.FindUnit(defId ?? "")?.Name ?? "unit";
    private string PlayerName(int playerId) => Sim.State.Players.TryGetValue(playerId, out var p) ? p.Name : "another player";
}
