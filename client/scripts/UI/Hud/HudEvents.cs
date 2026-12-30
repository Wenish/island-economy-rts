using Godot;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.UI.Panels;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Simulation events as notifications (H01) and Events log entries (DD-064, O01). Every report is a plain
/// sentence as title, an optional second line, the kind for muting, a resolve rule for problems and a fix list.</summary>
public sealed partial class Hud
{
    private static readonly Color WarnColor = new(1f, 0.8f, 0.45f);

    /// <summary>Fires and plague reported by <see cref="ReportRunningDisasters"/>, and the tick of that look.</summary>
    private readonly HashSet<(SimEventType Type, int BuildingId)> _reportedAtStart = [];
    private long _startTick;

    /// <summary>DD-103: reports the player's buildings that already burn or have the plague when the match opens. Dev
    /// scenarios and saves carry no events for them, and a guest joins after the host sent them.</summary>
    internal void ReportRunningDisasters()
    {
        _reportedAtStart.Clear();
        _startTick = Sim.CurrentTick;
        var running = new List<SimEvent>();
        foreach (var b in Sim.State.Buildings.Values)
        {
            if (b.OwnerId != Player) continue;
            if (FireRules.IsBurning(b)) Add(SimEventType.BuildingCaughtFire, b, b.FireTicks);
            if (PlagueRules.IsInfected(b)) Add(SimEventType.PlagueOutbreak, b, b.Residence!.PlagueTicks);
        }
        foreach (var e in running.OrderBy(e => e.Tick))
        {
            OnSimEvent(e);
            _reportedAtStart.Add((e.Type, e.EntityId));
        }

        // Both counters start at 1 in the tick of the outbreak.
        void Add(SimEventType type, BuildingState b, int age) =>
            running.Add(new SimEvent(Math.Max(0, _startTick - age + 1), type, Player) { EntityId = b.Id, Message = b.DefId });
    }

    internal void OnSimEvent(SimEvent e)
    {
        // A guest can still receive the host's event for a fire its first snapshot already showed.
        if (e.Tick <= _startTick && _reportedAtStart.Contains((e.Type, e.EntityId))) return;
        if (e.Type == SimEventType.PlayerDefeated && e.PlayerId != Player)
        {
            if (Sim.State.Players.TryGetValue(e.PlayerId, out var loser)) Report(e, $"{loser.Name} has been defeated", Palette.UiGood, DefeatText());
            return;
        }
        if (e.Type == SimEventType.MatchContinued)
        {
            var host = Sim.State.Players.TryGetValue(e.PlayerId, out var h) ? h.Name : "The host";
            Report(e, e.PlayerId == Player ? "The match goes on without a goal" : $"{host} keeps the match going",
                Palette.UiText, "The result stays saved. Build on as long as you like.");
            return;
        }
        if (e.PlayerId != Player && e.PlayerId != SimConstants.NoPlayer) return;
        switch (e.Type)
        {
            // DD-071..073 land military.
            case SimEventType.UnitTrained:
                Report(e, $"{Capital(UnitName(e.Message))} trained", Palette.UiGood, "Ready for orders");
                break;
            case SimEventType.UnitKilled:
                Report(e, $"Your {UnitName(e.Message)} was killed", Palette.UiBad);
                break;
            case SimEventType.EmbarkShipFull:
                Report(e, $"{ShipName(e.EntityId)} is full", WarnColor, e.Value == 1 ? "1 unit stays ashore" : $"{e.Value} units stay ashore");
                break;
            case SimEventType.SettlementConquered:
                Report(e, $"You conquered {e.Message ?? "a settlement"}", Palette.UiGood, "The Trading Post and its land are yours now");
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.SettlementLost:
                Report(e, $"{e.Message ?? "A settlement"} was captured", Palette.UiBad, $"{PlayerName((int)e.Value)} took the Trading Post",
                    x => x.Fixes = [new EventFix("Take it back", "Land soldiers next to the Trading Post and hold the ground until it turns.")]);
                SoundFx.Play(Sfx.Reject);
                break;
            case SimEventType.AiInvasionLaunched:
                Report(e, $"{PlayerName((int)e.Value)} is invading {e.Message ?? "your settlement"}", Palette.UiBad,
                    "Enemy troops are on their way to your Trading Post", x =>
                    {
                        x.Explanation = "Enemy soldiers capture a Trading Post when they hold the ground around it. Towers, castles and your own soldiers nearby stop them.";
                        x.Fixes = [
                            new EventFix("Defend the Trading Post", "Send soldiers next to the Trading Post before the attackers arrive.", "Go to Trading Post", JumpAction(x.Location)),
                            new EventFix("Intercept the transport", "Warships can sink a troop transport at sea together with the soldiers aboard."),
                        ];
                    });
                SoundFx.Play(Sfx.Reject);
                break;
            case SimEventType.PlayerDefeated:
                Report(e, "You have been defeated", Palette.UiBad, DefeatText());
                break;
            case SimEventType.CommandRejected:
                Toast(GameText.Rejection(e.Reason, e.Message), Palette.UiBad);
                SoundFx.Play(Sfx.Reject);
                break;
            case SimEventType.BuildingPlaced:
                SoundFx.Play(Sfx.Place);
                break;
            case SimEventType.SettlementFounded:
                if (Sim.State.Settlements.TryGetValue(e.EntityId, out var s)) Report(e, $"{s.Name} founded", Palette.UiGood, "Your new settlement");
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.ShipBuilt:
                if (Sim.State.Ships.TryGetValue(e.EntityId, out var ship)) Report(e, $"{ship.Name} launched", Palette.UiGood, "Your new ship is ready");
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.ResidenceUpgraded:
                Toast($"Residence upgraded to {Sim.Content.FindBuilding(e.Message ?? "")?.Name ?? "the next tier"}", Palette.UiGood);
                break;
            case SimEventType.ResidenceDowngraded:
                Report(e, $"A residence fell back to {Sim.Content.FindBuilding(e.Message ?? "")?.Name ?? "a lower tier"}", Palette.UiBad,
                    $"{PlaceOf(e.EntityId)}, its needs were not met");
                break;
            case SimEventType.TradingPostUpgraded:
                Report(e, $"Trading Post upgraded to {e.Message ?? "the next tier"}", Palette.UiGood, PlaceOf(e.EntityId));
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.RouteWarning:
                if (Sim.State.TradeRoutes.TryGetValue(e.EntityId, out var route) && Enum.IsDefined(typeof(RouteWarning), (int)e.Value))
                    ReportRouteWarning(e, route, (RouteWarning)(int)e.Value);
                break;
            case SimEventType.Notification:
                if (e.Reason == 0 && e.CommandType is not null) break; // batch placement summary: placement sounds suffice
                if (e.CommandType == nameof(FoundSettlementCommand) && Sim.State.Ships.TryGetValue(e.EntityId, out var founder))
                {
                    // DD-109: the voyage to a founding site ended without a settlement.
                    var missing = e.Reason is CommandRejectReason.InsufficientFunds or CommandRejectReason.InsufficientResources ? GameText.MissingForFounding(Sim, founder) : "";
                    Report(e, "Settlement not founded", Palette.UiBad, $"{founder.Name}: {(missing.Length > 0 ? missing : GameText.Rejection(e.Reason, e.Message))}");
                    SoundFx.Play(Sfx.Reject);
                    break;
                }
                if (!string.IsNullOrEmpty(e.Message)) Toast(e.Reason != 0 ? GameText.Rejection(e.Reason, e.Message) : e.Message, WarnColor);
                break;
            case SimEventType.GameSpeedChanged:
                _refresh = 0;
                break;
            case SimEventType.MatchEnded:
            {
                var winner = Sim.State.Players.TryGetValue(e.EntityId, out var w) ? w.Name : null;
                var teamWon = e.EntityId != Player && Sim.State.Players.TryGetValue(Player, out var self) && Sim.State.Victory.IsWinner(self);
                Report(e, winner is null ? "The match has ended" : e.EntityId == Player ? "You won the match"
                    : teamWon ? "Your team won the match" : $"{winner} won the match",
                    Palette.UiText, Sim.State.Victory.EndReason);
                break;
            }
            // DD-049 disasters (only the owner's own buildings reach this point).
            case SimEventType.BuildingCaughtFire:
                Report(e, $"Your {BuildingName(e.Message)} is on fire", Palette.UiBad, PlaceOf(e.EntityId), x =>
                {
                    x.Explanation = "A burning building produces nothing and the fire can spread to its neighbours. Fire carts put it out if a Fire Station is in reach.";
                    x.Fixes = [
                        new EventFix($"Look at the {BuildingName(e.Message)}", "See if a fire cart is on its way.", $"Go to {BuildingName(e.Message)}", JumpAction(x)),
                        new EventFix("Build a Fire Station nearby", "Its carts drive along roads, so keep the street connected."),
                    ];
                });
                break;
            case SimEventType.FireExtinguished:
                Report(e, $"The fire at your {BuildingName(e.Message)} is out", Palette.UiGood, PlaceOf(e.EntityId));
                break;
            case SimEventType.BuildingBurnedDown:
                Report(e, $"Your {BuildingName(e.Message)} burned down", Palette.UiBad, "Only a ruin is left. Clear it to build again.", x =>
                {
                    x.Explanation = "The ruin blocks its land until you clear it.";
                    x.Fixes = [
                        new EventFix("Clear the ruin", "Demolish it (X). That is free.", "Go to the ruin", JumpAction(x)),
                        new EventFix("Build a Fire Station nearby", "Its carts put out the next fire in reach before the building is lost."),
                    ];
                });
                break;
            case SimEventType.PlagueOutbreak:
                Report(e, $"Plague in a {BuildingName(e.Message)}", Palette.UiBad, PlaceOf(e.EntityId), x =>
                {
                    x.Explanation = "Sick residents leave or die and the plague can spread to the houses next door. A Doctor in reach cures it.";
                    x.Fixes = [
                        new EventFix("Look at the house", null, "Go to the house", JumpAction(x)),
                        new EventFix("Build a Doctor nearby", "Doctors cure houses in their reach and protect them for a while."),
                    ];
                });
                break;
            case SimEventType.PlagueEnded:
                Report(e, e.Value != 0 ? $"A doctor cured the plague in a {BuildingName(e.Message)}" : $"The plague in a {BuildingName(e.Message)} is over", Palette.UiGood);
                break;
            // DD-059: one shared text so repeated emigration from several houses stacks into one card.
            case SimEventType.ResidentsEmigrated:
                Report(e, "Unhappy residents are leaving", WarnColor, $"{PlaceOf(e.EntityId)}, {e.Value} moved away", x =>
                {
                    x.Kind = "emigration";
                    x.Explanation = "Residents leave houses that stay unhappy for too long. Missing goods, services and high taxes make them unhappy.";
                    x.Fixes = [
                        new EventFix("Check the house", "The house panel lists which needs are not met.", "Go to the house", JumpAction(x)),
                        new EventFix("Lower the taxes", "Lower taxes raise happiness right away. Open the economy window with G."),
                    ];
                });
                break;
            case SimEventType.ResidenceDecayed:
                Report(e, $"An empty {BuildingName(e.Message)} fell into ruin", Palette.UiBad, PlaceOf(e.EntityId));
                break;
            case SimEventType.ShipRepaired:
                if (Sim.State.Ships.TryGetValue(e.EntityId, out var repaired)) Report(e, $"{repaired.Name} is repaired", Palette.UiGood);
                break;
            case SimEventType.SettlementTradeExecuted:
                if (Sim.State.Settlements.TryGetValue(e.EntityId, out var traded))
                    Report(e, $"{traded.Name} {(e.Value > 0 ? "sold" : "bought")} {Math.Abs(e.Value)} t {GameText.ResourceName(Sim, e.Message ?? "")}", Palette.UiGood,
                        e.Value > 0 ? "Sold to another player" : "Bought from another player");
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.MarketCartLost:
                Report(e, "A market cart was lost with its building", Palette.UiBad);
                break;
            case SimEventType.MonumentUnlocked:
                Report(e, "You can now build the Monument", Palette.UiGood, "Your citizens are proud of their city", x =>
                {
                    x.Link = "Open build menu";
                    x.LinkAction = () => SetBuildMenu(true);
                });
                _refresh = 0;
                break;
            case SimEventType.TriumphalArchUnlocked:
                var beaten = Sim.State.Players.TryGetValue(e.EntityId, out var victim) ? victim.Name : "an opponent";
                Report(e, "You may build a Triumphal Arch", Palette.UiGood, $"Victory over {beaten}, {e.Value} earned", x =>
                {
                    x.Link = "Open build menu";
                    x.LinkAction = () => SetBuildMenu(true);
                });
                SoundFx.Play(Sfx.Coin);
                _refresh = 0;
                break;
            case SimEventType.BuildingCompleted when Sim.Content.FindBuilding(e.Message ?? "")?.TaxTolerance is { } tolerance:
                Report(e, $"{BuildingName(e.Message)} completed", Palette.UiGood,
                    $"{Sim.Content.FindTier(tolerance.TierId)?.Name ?? tolerance.TierId} accept higher taxes for a while");
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.ShipSold:
                if (Sim.State.Ships.TryGetValue(e.EntityId, out var sold))
                    Report(e, e.Value > 0 ? $"{sold.Name} sold for {e.Value:N0} coins" : $"You bought {sold.Name} for {-e.Value:N0} coins", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.MineDepleted:
                Report(e, $"The ore under your {BuildingName(e.Message)} is used up", Palette.UiBad, PlaceOf(e.EntityId), x =>
                    x.Fixes = [new EventFix("Build a new mine", "Survey other mountains with a ship to find fresh deposits.")]);
                break;
            case SimEventType.ShipDestroyed:
                Report(e, $"Your {Sim.Content.FindShip(e.Message ?? "")?.Name ?? "ship"} was sunk", Palette.UiBad, "Lost in naval combat");
                break;
            // Own trades are the player's doing (or a route's): logged without a card.
            case SimEventType.TradeExecuted when e.Value != 0:
            {
                var visitor = Sim.State.Ships.TryGetValue(e.EntityId, out var tradeShip) ? tradeShip.Name
                    : Sim.State.MarketCarts.TryGetValue(e.EntityId, out var cart) ? cart.Name : "Your ship";
                var verb = e.Value < 0 ? "bought" : "sold";
                Log(e, $"{visitor} {verb} {Math.Abs(e.Value)} t {GameText.ResourceName(Sim, e.Message ?? "")}", Palette.UiText);
                break;
            }
            case SimEventType.DiplomacyOfferReceived:
                ReportOffer(e);
                break;
            case SimEventType.DiplomacyChanged:
                ReportDiplomacy(e);
                break;
            case SimEventType.DiplomacyFavorPosted:
                ReportFavor(e);
                break;
            case SimEventType.DiplomacyFavorCompleted:
                Report(e, $"{PlayerName(e.EntityId)} thanks you for the {GameText.ResourceName(Sim, e.Message ?? "")}", Palette.UiGood,
                    e.Value > 0 ? $"You received {e.Value:N0} coins" : "Your relation improved");
                break;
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
            // Every shot is an event: a merged card only, no log spam.
            case SimEventType.BuildingAttacked:
            {
                var name = BuildingName(Sim.State.Buildings.TryGetValue(e.EntityId, out var hit) ? hit.DefId : null);
                var id = e.EntityId;
                var hitTick = Sim.CurrentTick;
                var first = !_lastHit.ContainsKey(id) || hitTick - _lastHit[id] > SimTime.SecondsToTicks(20);
                _lastHit[id] = hitTick;
                Func<bool> over = () => !Sim.State.Buildings.ContainsKey(id) || Sim.CurrentTick - _lastHit.GetValueOrDefault(id) > SimTime.SecondsToTicks(20);
                if (!EventLog.IsMuted("attack"))
                    Notifications.Push(new Notice(NotificationPriority.Urgent, $"Your {name} is under fire", "Send ships or units to defend it, or repair it after the attack.",
                        NotificationStack.Clock(e.Tick), BuildingCenter(id), $"Go to {name}", over, Key: $"attack:{id}"));
                if (first)
                    EventLog.Add(new EventLog.Entry
                    {
                        GameSeconds = (long)SimTime.TicksToSeconds(e.Tick), Text = $"Your {name} is under fire", Color = Palette.UiBad,
                        Location = BuildingCenter(id), Detail = PlaceOf(id), Kind = "attack", KindLabel = "attack warnings",
                        Priority = NotificationPriority.Urgent, Topic = EventTopic.Military, Icon = "attack", Link = $"Go to {name}",
                        ResolvedRule = over,
                        Explanation = "Enemy ships or soldiers damage the building. It stops working when it is destroyed.",
                        Fixes = [
                            new EventFix($"Defend the {name}", "Send warships or soldiers to drive the attackers away.", $"Go to {name}", JumpAction(BuildingCenter(id))),
                            new EventFix("Repair it afterwards", "Select the building and press Repair once the attack is over."),
                        ],
                    });
                break;
            }
            case SimEventType.BuildingDestroyed:
                Report(e, $"Your {BuildingName(e.Message)} was destroyed", Palette.UiBad);
                break;
            case SimEventType.BuildingRepaired:
                Report(e, $"{BuildingName(e.Message)} repaired", Palette.UiGood);
                break;
            case SimEventType.PirateWaveArrived:
                Report(e, e.Message == "return" ? $"{crew} are back" : "Pirate sails sighted", PirateWarn,
                    e.Message == "return" ? "Their hideout is unknown" : $"{crew} have arrived");
                break;
            case SimEventType.PirateRaidWarning:
                Report(e, $"{crew} are closing in on {SettlementName(e.EntityId)}", PirateWarn, "A raid is coming", x =>
                {
                    x.Explanation = "Pirates plunder the Trading Post and carry goods away unless defences or ships stop them.";
                    x.Fixes = [
                        new EventFix("Defend the Trading Post", "Warships nearby or towers on the coast drive pirates off.", "Go to Trading Post", JumpAction(x.Location)),
                        new EventFix("Pay tribute", "Open the pirate nest and pay, then they leave you alone for a while."),
                    ];
                });
                break;
            case SimEventType.PirateRaid:
                Report(e, $"{crew} raided {SettlementName(e.EntityId)}", Palette.UiBad, LootText(e.Message) is { Length: > 0 } loot ? $"They took {loot}" : null);
                break;
            case SimEventType.PirateRaidAborted:
                Report(e, $"{crew} called off their raid on {SettlementName(e.EntityId)}", Palette.UiGood);
                break;
            case SimEventType.PirateNestFounded:
                Report(e, KnowsCrew((int)e.Value) ? $"{crew} have built a nest" : "Rumours of a new pirate nest", PirateWarn);
                break;
            case SimEventType.PirateNestUpgraded:
                if (KnowsCrew((int)e.Value)) Report(e, $"{crew} expanded their nest", PirateWarn, e.Message);
                break;
            case SimEventType.PirateRevierExpanded:
                if (KnowsCrew((int)e.Value)) Report(e, $"{crew} have extended their waters", PirateWarn);
                break;
            case SimEventType.PirateNoNestSite:
                // Emitted on every retry: log each crew and reason once.
                if (_noSiteLogged.Add((e.Value, e.Message ?? "")))
                    Log(e, $"{crew} found no place for a hideout", Palette.UiTextDim, NoSiteText(e.Message));
                break;
            case SimEventType.PirateNestDestroyed:
                Report(e, $"The nest of {crew} is destroyed", Palette.UiGood,
                    e.Message == Player.ToString(System.Globalization.CultureInfo.InvariantCulture) ? "The bounty is yours" : null);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.PirateIntelUpdated when e.Message is "rumor" or "known":
                Report(e, e.Message == "known" ? $"The waters of {crew} are now known" : $"Rumours of {crew} reach your harbours", PirateWarn);
                break;
            case SimEventType.PirateTributePaid:
                Report(e, e.Message == "contract" ? $"{crew} are now hunting your rival" : $"Tribute paid to {crew}", Palette.UiGood,
                    e.Message == "contract" ? null : "They leave you alone for now");
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.PirateTributeVoided:
                Report(e, $"Your tribute to {crew} is void", PirateWarn, "You attacked them");
                break;
            case SimEventType.PiratesHiredAgainstYou:
                Report(e, $"Someone has hired {crew} against you", Palette.UiBad, "Expect raids on your coast");
                break;
            case SimEventType.PirateCrewClash:
                Report(e, "Pirate crews clash", PirateWarn, $"{PirateView.CrewName(Sim, ParseInt(e.Message))} sank a ship of {crew}");
                break;
            case SimEventType.PirateWaveDefeated:
                Report(e, e.Message == "final" ? $"{crew} are defeated for good" : $"{crew} are beaten", Palette.UiGood,
                    e.Message == "final" ? null : "They will return");
                break;
            case SimEventType.PirateShipSurrendered:
                Report(e, $"{ShipName(e.EntityId)} struck its colours to {crew}", PirateWarn, e.Message == "auto" ? "It gave up on its own" : null);
                break;
            case SimEventType.PirateShipPlundered:
                Report(e, $"{crew} plundered {ShipName(e.EntityId)}", Palette.UiBad, LootText(e.Message) is { Length: > 0 } taken ? $"They took {taken}" : null);
                break;
            // DD-083 natives.
            case SimEventType.NativeVillageDiscovered:
                Report(e, $"You found the village of {e.Message ?? "a native tribe"}", Palette.UiGood, "Barter goods for their wares");
                break;
            case SimEventType.NativeWarDeclared:
                Report(e, $"You are at war with {e.Message ?? "the natives"}", Palette.UiBad);
                break;
            case SimEventType.NativeVillageDestroyed:
                if (e.PlayerId == Player)
                {
                    Report(e, $"The village of {e.Message} is destroyed", Palette.UiBad, e.EntityId != 0
                        ? $"A curse of drought lies on {SettlementName(e.EntityId)}" : "Its spirits curse you");
                    SoundFx.Play(Sfx.Reject);
                }
                else Report(e, $"The village of {e.Message ?? "a native tribe"} was destroyed", WarnColor);
                break;
            case SimEventType.NativeRelocationRequested:
                Report(e, $"{NativeView.TribeName(Sim, (int)e.Value)} are moving away", Palette.UiGood, "They accepted your goods");
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.NativeVillageRelocated:
                Report(e, $"{NativeView.TribeName(Sim, (int)e.Value)} settled their new village", Palette.UiGood, "The old land is free now");
                break;
        }
    }

    // ---------------------------------------------------------------- special reports

    private string DefeatText() =>
        !Sim.State.Victory.Continued && Sim.Content.FindVictoryCondition(Sim.State.Victory.ConditionId)?.Type == VictoryType.Military
            ? "No settlement left" : "No settlement, ship or land unit left";

    /// <summary>Highest victory warning already given per opponent.</summary>
    private readonly Dictionary<int, int> _victoryWarnings = [];

    /// <summary>DD-134: warns once when an opponent reaches 75 % and 90 % of the victory target. Derived from the
    /// progress the simulation keeps; called with the goal card's refresh.</summary>
    internal void WatchVictoryProgress()
    {
        var victory = Sim.State.Victory;
        if (!Notifications.IsInsideTree() || victory.HasResult || victory.Target <= 0) return;
        if (Sim.Content.FindVictoryCondition(victory.ConditionId) is not { HasTarget: true } condition) return;
        if (!Sim.State.Players.TryGetValue(Player, out var me) || me.IsDefeated) return;
        foreach (var rival in VictoryText.Opponents(Sim, Player))
        {
            if (rival.IsDefeated) continue;
            var progress = victory.Progress.GetValueOrDefault(rival.Id);
            var level = VictoryText.WarningLevel(progress, victory.Target);
            if (level <= _victoryWarnings.GetValueOrDefault(rival.Id)) continue;
            _victoryWarnings[rival.Id] = level;
            ReportVictoryWarning(rival, condition, progress, victory.Target, level);
        }
    }

    private void ReportVictoryWarning(PlayerState rival, VictoryConditionDefinition condition, int progress, int target, int level)
    {
        const string kind = "victory:rival";
        var title = $"{rival.Name} reached {level} % of the goal";
        var detail = $"{VictoryText.Number(progress)} of {VictoryText.Amount(Sim.Content, condition, target)}";
        var home = Sim.State.Settlements.Values.Where(s => s.OwnerId == rival.Id).OrderBy(s => s.Id).FirstOrDefault();
        var place = home is null ? null : BuildingCenter(home.TradingPostBuildingId);
        var color = level >= 90 ? Palette.UiBad : WarnColor;
        if (!EventLog.IsMuted(kind))
            Notifications.Push(new Notice(NotificationPriority.Warning, title, detail, NotificationStack.Clock(Sim.CurrentTick),
                place, place is null ? null : "Show on map", Key: $"victory:{rival.Id}:{level}"));
        EventLog.Add(new EventLog.Entry
        {
            GameSeconds = (long)SimTime.TicksToSeconds(Sim.CurrentTick), Text = title, Color = color, Location = place,
            Detail = detail, Kind = kind, KindLabel = "goal warnings", Priority = NotificationPriority.Warning,
            Topic = EventTopic.Other, Icon = "score", Link = place is null ? null : "Show on map",
            Explanation = $"The first player with {VictoryText.Amount(Sim.Content, condition, target)} wins the match. "
                + $"You have {VictoryText.Number(Sim.State.Victory.Progress.GetValueOrDefault(Player))}.",
        });
    }

    private void ReportRouteWarning(SimEvent e, TradeRouteState route, RouteWarning warning)
    {
        var routeId = route.Id;
        var name = RouteName(route.Name);
        Report(e, GameText.Warning(warning), WarnColor, $"Route {name}", x =>
        {
            x.Kind = $"route:{warning}";
            x.KindLabel = "warnings like this";
            x.Topic = EventTopic.Economy;
            x.Icon = "routes";
            x.Link = "Open route";
            x.LinkAction = () => Routes.Open();
            x.ResolvedRule = () => !Sim.State.TradeRoutes.TryGetValue(routeId, out var r) || !r.Warnings.Contains(warning);
            x.Explanation = RouteHelp(warning);
            x.Fixes = [new EventFix($"Check route {name}", "Look at the stops and their loading orders.", "Open trade routes", () => Routes.Open())];
        });
    }

    private static string RouteHelp(RouteWarning w) => w switch
    {
        RouteWarning.MissingGoods => "A ship waits at a stop where the goods it should load are not in store. It sails on with less cargo.",
        RouteWarning.DestinationFull => "The store at the unloading stop is full, so the ship keeps its cargo.",
        RouteWarning.Unreachable => "A ship cannot find a way to one of the stops.",
        RouteWarning.StopDemolished => "A stop of the route no longer exists. Remove it or pick a new place.",
        RouteWarning.NoShips => "No ship sails this route yet. Assign a ship to it.",
        RouteWarning.CargoFull => "The holds are full, so nothing more can be loaded.",
        RouteWarning.InsufficientFunds => "There are not enough coins to buy at a foreign stop.",
        _ => "The route does not run as planned.",
    };

    private void ReportOffer(SimEvent e)
    {
        var from = e.EntityId;
        var key = DiplomacyRules.PairKey(Player, from);
        var offer = Sim.State.Diplomacy.TryGetValue(key, out var rel) ? rel.PendingOffer : null;
        var created = offer?.CreatedTick ?? 0;
        var name = PlayerName(from);
        var title = offer?.Kind switch
        {
            DiplomaticOfferKind.CounterOffer => $"{name} asks {offer.GoldAmount:N0} coins for {StatusWords(offer.ProposedStatus)}",
            DiplomaticOfferKind.Ultimatum => $"{name} demands {offer.GoldAmount:N0} coins",
            DiplomaticOfferKind.ReparationsPeace => $"{name} offers peace for reparations",
            not null => $"{name} offers {StatusWords(offer.ProposedStatus)}",
            null => $"{name} sent you an offer",
        };
        var left = offer is null ? 0 : (long)SimTime.TicksToSeconds(Math.Max(0, offer.ExpiresTick - Sim.CurrentTick));
        Report(e, title, offer?.Kind == DiplomaticOfferKind.Ultimatum ? Palette.UiBad : WarnColor,
            left > 0 ? $"Diplomacy, expires in {left / 60}:{left % 60:00}" : "Diplomacy", x =>
            {
                x.Kind = "diplomacy:offer";
                x.KindLabel = "offers";
                x.Priority = offer?.Kind == DiplomaticOfferKind.Ultimatum ? NotificationPriority.Urgent : NotificationPriority.Warning;
                x.Link = "Review";
                x.LinkAction = () => Diplomacy.Open();
                x.ResolvedRule = () => !Sim.State.Diplomacy.TryGetValue(key, out var r) || r.PendingOffer is null || r.PendingOffer.CreatedTick != created;
                x.Explanation = offer?.Kind == DiplomaticOfferKind.Ultimatum
                    ? "Pay before the time runs out, or your relation gets worse and may end in war."
                    : "Accept or decline in the diplomacy window before the offer expires.";
                x.Fixes = [new EventFix("Review the offer", "The diplomacy window shows what you give and what you get.", "Review offer", () => Diplomacy.Open())];
            });
    }

    private static string StatusWords(DiplomaticStatus s) => s switch
    {
        DiplomaticStatus.Alliance => "an alliance",
        DiplomaticStatus.TradeAgreement => "a trade agreement",
        DiplomaticStatus.Peace => "peace",
        _ => "war",
    };

    private void ReportDiplomacy(SimEvent e)
    {
        var name = PlayerName(e.EntityId);
        var war = e.Message == nameof(DiplomaticStatus.War);
        var title = e.Message switch
        {
            nameof(DiplomaticStatus.War) => $"You are at war with {name}",
            nameof(DiplomaticStatus.Peace) => $"Peace with {name}",
            nameof(DiplomaticStatus.TradeAgreement) => $"Trade agreement with {name}",
            nameof(DiplomaticStatus.Alliance) => $"Alliance with {name}",
            _ => $"Your relation with {name} changed",
        };
        Report(e, title, war ? Palette.UiBad : Palette.UiGood, "Diplomacy", x =>
        {
            x.Icon = war ? "attack" : "diplomacy";
            x.Link = "Open diplomacy";
            x.LinkAction = () => Diplomacy.Open();
        });
    }

    private void ReportFavor(SimEvent e)
    {
        var from = e.EntityId;
        var key = DiplomacyRules.PairKey(Player, from);
        var good = GameText.ResourceName(Sim, e.Message ?? "");
        var favor = Sim.State.Diplomacy.TryGetValue(key, out var rel) ? rel.ActiveFavor : null;
        var created = favor?.CreatedTick ?? 0;
        var post = Sim.State.Settlements.TryGetValue((int)e.Value, out var s) ? s : null;
        Report(e, favor is null ? $"{PlayerName(from)} asks for {good}" : $"{PlayerName(from)} asks for {favor.Amount} t {good}", Palette.UiText,
            post is null ? "Diplomacy" : $"Deliver to {post.Name}", x =>
            {
                x.Kind = "diplomacy:favor";
                x.KindLabel = "requests";
                x.Topic = EventTopic.Diplomacy;
                x.Location = post is null ? null : BuildingCenter(post.TradingPostBuildingId);
                x.Link = "Go to Trading Post";
                x.ResolvedRule = () => !Sim.State.Diplomacy.TryGetValue(key, out var r) || r.ActiveFavor is null || r.ActiveFavor.CreatedTick != created;
                x.Explanation = "Bring the goods by ship to their Trading Post. They pay for it and like you more.";
                x.Fixes = [new EventFix($"Ship {good} to {post?.Name ?? "their Trading Post"}", favor is null ? null : $"Reward {favor.GoldReward:N0} coins",
                    "Go to their Trading Post", JumpAction(x.Location))];
            });
    }

    /// <summary>Client-derived "runs out" problem (H01, O01 example): urgent card and an Events entry that stays until the
    /// stock recovers, with live supply facts and a fix list.</summary>
    private void ReportGoodsShortage(SettlementState s, ResourceDefinition good, GoodsStockInfo info)
    {
        var sid = s.Id;
        var gid = good.Id;
        Func<bool> recovered = () => !Sim.State.Settlements.TryGetValue(sid, out var st) || st.OwnerId != Player
            || GoodsStock.Compute(Sim, History, st, Sim.Content.FindResource(gid)!).State is not (GoodsState.Empty or GoodsState.EmptySoon);
        var place = BuildingCenter(s.TradingPostBuildingId);
        var title = $"{s.Name} runs out of {good.Name}";
        var detail = info.State == GoodsState.Empty ? $"{s.Name}, the store is empty"
            : $"{s.Name}, {info.Amount} t left, about {GoodsStock.Minutes(info.MinutesLeft ?? 0)} min";
        var users = TierNamesNeeding(gid);
        var fixes = GoodsFixes(s, good);
        var muteKey = $"goods:{gid}";
        if (!EventLog.IsMuted(muteKey))
        {
            var body = info.State == GoodsState.Empty
                ? $"The store is empty. {users} who need {good.Name} lose happiness and stop growing."
                : $"{info.Amount} t left, about {GoodsStock.Minutes(info.MinutesLeft ?? 0)} min. Nothing on the island produces it.";
            Notifications.Push(new Notice(NotificationPriority.Urgent, title, body, NotificationStack.Clock(Sim.CurrentTick),
                place, "Go to Trading Post", recovered, Key: $"goods:{sid}:{gid}"));
        }
        EventLog.Add(new EventLog.Entry
        {
            GameSeconds = (long)SimTime.TicksToSeconds(Sim.CurrentTick), Text = title, Color = Palette.UiBad, Location = place,
            Detail = detail, Kind = muteKey, KindLabel = $"{good.Name} warnings", Priority = NotificationPriority.Urgent,
            Topic = EventTopic.Economy, Icon = "warning", GoodsIcon = gid, Link = "Go to", ResolvedRule = recovered,
            PlaceName = s.Name, PlaceLocation = place,
            Explanation = $"{users} need {good.Name} to grow and to stay happy. When the store is empty, happiness drops and nobody new moves in.",
            FactsTitle = $"Supply on {s.Name}",
            Facts = () =>
            {
                if (!Sim.State.Settlements.TryGetValue(sid, out var st) || Sim.Content.FindResource(gid) is not { } g) return [];
                var now = GoodsStock.Compute(Sim, History, st, g);
                var empty = now.Amount <= 0 ? "now" : now.MinutesLeft is { } m ? $"about {GoodsStock.Minutes(m)} min" : "not soon";
                return
                [
                    new EventFact("In store", $"{now.Amount} t"),
                    new EventFact("Used", $"{now.Used:0.#} t / min"),
                    new EventFact("Produced", $"{now.Produced:0.#} t / min", now.Produced > 0 ? null : UiTokens.Text2),
                    new EventFact("Empty in", empty, now.Amount <= 0 || now.MinutesLeft is < GoodsStock.EmptySoonMinutes ? UiTokens.DangerText : null),
                ];
            },
            Fixes = fixes,
        });
    }

    private string TierNamesNeeding(string goodId)
    {
        var names = new List<string>();
        foreach (var tier in Sim.Content.Tiers)
            foreach (var need in tier.Needs)
                if (need.Kind == NeedKind.Good && (need.Target == goodId || need.IsEitherOr && need.Targets.Contains(goodId)))
                {
                    names.Add(tier.Name);
                    break;
                }
        return names.Count switch
        {
            0 => "Residents",
            1 => names[0],
            _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
        };
    }

    /// <summary>Fixes for a missing good: a producer on the island first (it may wait for input), else build one, then
    /// buying and shipping from another island.</summary>
    private IReadOnlyList<EventFix> GoodsFixes(SettlementState s, ResourceDefinition good)
    {
        var fixes = new List<EventFix>();
        var producers = Sim.Content.Buildings.Where(b => b.Recipe?.Outputs.Any(o => o.Resource == good.Id) == true).ToList();
        var own = Sim.State.Buildings.Values
            .Where(b => b.SettlementId == s.Id && producers.Any(p => p.Id == b.DefId))
            .OrderBy(b => b.Status == ProductionStatus.Producing ? 1 : 0).ThenBy(b => b.Id).FirstOrDefault();
        if (own is not null && Sim.Content.FindBuilding(own.DefId) is { } ownDef)
        {
            var status = own.Status switch
            {
                ProductionStatus.MissingInput => "It waits for its input goods.",
                ProductionStatus.NoRoad => "It has no road to the market.",
                ProductionStatus.Disabled => "It is paused.",
                ProductionStatus.OutputFull => "Its store is full, carts do not pick up.",
                _ => "It produces too little for your residents.",
            };
            fixes.Add(new EventFix($"Check your {ownDef.Name}", status, $"Go to {ownDef.Name}", JumpAction(BuildingCenter(own.Id))));
        }
        var buildable = producers.FirstOrDefault(p => p.Placeable && ConstructionRules.IsUnlocked(Sim, Player, p));
        if (buildable is not null)
            fixes.Add(new EventFix($"Build a {buildable.Name}", own is null ? $"Nothing on {s.Name} makes {good.Name} yet." : "A second one doubles the output.",
                $"Build {buildable.Name}", () => { _tool.SelectBuilding(buildable.Id); }));
        else if (producers.FirstOrDefault(p => p.Placeable) is { } locked && locked.Unlock is { } u)
            fixes.Add(new EventFix($"Unlock the {locked.Name}", $"Needs {u.MinResidents} {Sim.Content.FindTier(u.TierId)?.Name ?? u.TierId}."));
        foreach (var trader in Sim.State.Traders.Values)
        {
            if (Sim.Content.FindTrader(trader.DefId) is not { } def || def.Goods.FirstOrDefault(g => g.Resource == good.Id) is not { } offer) continue;
            if (trader.Stock.GetValueOrDefault(good.Id) <= 0) continue;
            fixes.Add(new EventFix($"Buy {good.Name}", $"at the {def.Name}, {offer.BuyPrice} coins per t"));
            break;
        }
        var spare = Sim.State.Settlements.Values.Where(o => o.OwnerId == Player && o.Id != s.Id)
            .Select(o => (o.Name, Amount: o.Inventory.GetValueOrDefault(good.Id))).Where(x => x.Amount > 0).OrderByDescending(x => x.Amount).FirstOrDefault();
        fixes.Add(new EventFix($"Bring {good.Name} by ship", spare.Name is null ? "none in your other stores" : $"{spare.Amount} t in {spare.Name}"));
        return fixes;
    }

    // ---------------------------------------------------------------- helpers

    private readonly HashSet<(long, string)> _noSiteLogged = [];

    private static string NoSiteText(string? reason) => reason switch
    {
        nameof(PirateNoSiteReason.NoFreeIsland) => "No free island is left",
        nameof(PirateNoSiteReason.NoValidSite) => "No island has room for a nest",
        nameof(PirateNoSiteReason.NoReachableWater) => "No water they can reach",
        _ => reason ?? "",
    };

    private bool KnowsCrew(int crewId) =>
        Sim.State.Players.TryGetValue(Player, out var p) && p.PirateIntel is { } known && known.TryGetValue(crewId, out var intel)
        && intel?.Level == PirateIntelLevel.Known;

    private string SettlementName(int id) => Sim.State.Settlements.TryGetValue(id, out var s) ? s.Name : "your Trading Post";
    private string ShipName(int id) => Sim.State.Ships.TryGetValue(id, out var s) ? s.Name : "Your ship";
    private static int ParseInt(string? s) => int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>Route names from older saves join the stops with " - ". Players read "A to B".</summary>
    internal static string RouteName(string name) => name.Replace(" - ", " to ", StringComparison.Ordinal);

    /// <summary>Settlement name of a building ("Isla Verde"), or null.</summary>
    private string? PlaceOf(int buildingId) =>
        Sim.State.Buildings.TryGetValue(buildingId, out var b) && Sim.State.Settlements.TryGetValue(b.SettlementId, out var s) ? s.Name : null;

    /// <summary>Jump to the place of <paramref name="entry"/> at the time of the click: a merged entry moves on to the
    /// next open problem.</summary>
    private Action JumpAction(EventLog.Entry entry) => () => { if (entry.Location is { } p) _camera.FocusOn(p); };

    private Action? JumpAction(Vector3? at) => at is { } p ? () => _camera.FocusOn(p) : null;

    /// <summary>"5 t Wood and 2 t Tools" from the sim's "res:amount,..." summary.</summary>
    private string LootText(string? summary)
    {
        if (string.IsNullOrEmpty(summary)) return "";
        var parts = new List<string>();
        foreach (var item in summary.Split(','))
        {
            var i = item.IndexOf(':');
            if (i > 0) parts.Add($"{item[(i + 1)..]} t {GameText.ResourceName(Sim, item[..i])}");
        }
        return parts.Count switch
        {
            0 => "",
            1 => parts[0],
            _ => string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1],
        };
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

    private readonly Dictionary<int, long> _lastHit = new();

    /// <summary>DD-064 and O01: notification (H01 priority, jump, resolve rule) plus an entry in the Events log.
    /// <paramref name="configure"/> adds explanation, fixes and other details. Muted kinds only go into the log.</summary>
    private void Report(SimEvent e, string text, Color color, string? detail = null, Action<EventLog.Entry>? configure = null)
    {
        var entry = MakeEntry(e, text, color, detail);
        configure?.Invoke(entry);
        // Rule 7: every list row has a jump. Diplomacy news without a place opens the diplomacy window.
        if (!entry.HasJump && entry.Topic == EventTopic.Diplomacy)
        {
            entry.Link ??= "Review";
            entry.LinkAction = () => Diplomacy.Open();
        }
        if (!EventLog.IsMuted(entry.Kind))
            Notifications.Push(new Notice(entry.Priority, text, detail, NotificationStack.Clock(e.Tick), entry.Location,
                entry.Location is null ? null : entry.Link ?? LinkText(e),
                entry.Priority == NotificationPriority.Urgent ? entry.ResolvedRule : null, Subject: entry.Subject));
        EventLog.Add(entry);
    }

    private EventLog.Entry MakeEntry(SimEvent e, string text, Color color, string? detail)
    {
        var location = EventLocation(e);
        var priority = NotificationRules.Priority(e.Type, color);
        return new EventLog.Entry
        {
            GameSeconds = (long)SimTime.TicksToSeconds(e.Tick), Text = text, Color = color, Location = location, Detail = detail,
            Priority = priority, Topic = TopicOf(e.Type), Icon = IconOf(e.Type, priority), Kind = KindOf(e.Type),
            KindLabel = KindLabelOf(e.Type), Link = location is null ? null : LinkText(e), ResolvedRule = ResolveRule(e),
            Subject = e.EntityId,
            PlaceName = PlaceOf(e.EntityId), PlaceLocation = PlaceOf(e.EntityId) is null ? null
                : Sim.State.Buildings.TryGetValue(e.EntityId, out var b) && Sim.State.Settlements.TryGetValue(b.SettlementId, out var st)
                    ? BuildingCenter(st.TradingPostBuildingId) : null,
        };
    }

    private static EventTopic TopicOf(SimEventType t) => t switch
    {
        SimEventType.UnitTrained or SimEventType.UnitKilled or SimEventType.UnitAttacked or SimEventType.EmbarkShipFull
            or SimEventType.SettlementConquered or SimEventType.SettlementLost or SimEventType.PlayerDefeated or SimEventType.AiInvasionLaunched
            or SimEventType.BuildingAttacked or SimEventType.BuildingDestroyed or SimEventType.BuildingRepaired
            or SimEventType.ShipDestroyed or SimEventType.ShipAttacked or SimEventType.TriumphalArchUnlocked
            or >= SimEventType.PirateWaveArrived and <= SimEventType.PirateNoNestSite => EventTopic.Military,
        SimEventType.DiplomacyChanged or SimEventType.DiplomacyOfferReceived or SimEventType.DiplomacyTributeSent
            or SimEventType.DiplomacyFavorPosted or SimEventType.DiplomacyFavorCompleted or SimEventType.NativeVillageDiscovered
            or SimEventType.NativeWarDeclared or SimEventType.NativeVillageDestroyed or SimEventType.NativeRelocationRequested
            or SimEventType.NativeVillageRelocated => EventTopic.Diplomacy,
        SimEventType.MatchEnded or SimEventType.MatchContinued => EventTopic.Other,
        _ => EventTopic.Economy,
    };

    private static string IconOf(SimEventType t, NotificationPriority p) => t switch
    {
        SimEventType.BuildingCaughtFire or SimEventType.FireExtinguished or SimEventType.BuildingBurnedDown => "fire",
        SimEventType.PlagueOutbreak or SimEventType.PlagueEnded => "health",
        SimEventType.ResidentsEmigrated or SimEventType.ResidenceDowngraded or SimEventType.ResidenceDecayed
            or SimEventType.ResidenceUpgraded or SimEventType.MonumentUnlocked => "population",
        SimEventType.ShipBuilt or SimEventType.ShipRepaired or SimEventType.ShipSold or SimEventType.ShipDestroyed
            or SimEventType.EmbarkShipFull or SimEventType.TradeExecuted => "fleet",
        SimEventType.RouteWarning => "routes",
        SimEventType.SettlementTradeExecuted or SimEventType.DiplomacyFavorCompleted => "trade",
        SimEventType.MineDepleted => "storage",
        SimEventType.TradingPostUpgraded or SimEventType.SettlementFounded or SimEventType.BuildingCompleted => "build",
        SimEventType.DiplomacyChanged or SimEventType.DiplomacyOfferReceived or SimEventType.DiplomacyFavorPosted => "diplomacy",
        >= SimEventType.NativeVillageDiscovered and <= SimEventType.NativeVillageRelocated => "natives",
        >= SimEventType.PirateWaveArrived and <= SimEventType.PirateNoNestSite => "pirates",
        SimEventType.UnitTrained or SimEventType.UnitKilled or SimEventType.BuildingAttacked or SimEventType.BuildingDestroyed
            or SimEventType.SettlementConquered or SimEventType.SettlementLost or SimEventType.PlayerDefeated
            or SimEventType.TriumphalArchUnlocked or SimEventType.BuildingRepaired or SimEventType.AiInvasionLaunched => "attack",
        SimEventType.MatchEnded or SimEventType.MatchContinued => "score",
        _ => p == NotificationPriority.Info ? "info" : "warning",
    };

    /// <summary>Mute key per event type. Defeat and conquest losses cannot be muted.</summary>
    private static string KindOf(SimEventType t) => t switch
    {
        SimEventType.PlayerDefeated or SimEventType.SettlementLost or SimEventType.MatchEnded or SimEventType.MatchContinued => "",
        >= SimEventType.PirateWaveArrived and <= SimEventType.PirateNoNestSite => "pirates",
        _ => t.ToString(),
    };

    private static string? KindLabelOf(SimEventType t) => t switch
    {
        SimEventType.PlayerDefeated or SimEventType.SettlementLost or SimEventType.MatchEnded or SimEventType.MatchContinued => null,
        SimEventType.BuildingCaughtFire => "fire warnings",
        SimEventType.FireExtinguished => "fire news",
        SimEventType.BuildingBurnedDown => "ruin warnings",
        SimEventType.PlagueOutbreak => "plague warnings",
        SimEventType.PlagueEnded => "plague news",
        SimEventType.ResidentsEmigrated => "emigration warnings",
        >= SimEventType.PirateWaveArrived and <= SimEventType.PirateNoNestSite => "pirate news",
        SimEventType.UnitTrained => "unit news",
        SimEventType.AiInvasionLaunched => "invasion warnings",
        SimEventType.SettlementTradeExecuted or SimEventType.TradeExecuted => "trade news",
        SimEventType.ShipBuilt or SimEventType.ShipRepaired or SimEventType.ShipSold => "ship news",
        _ => "messages like this",
    };

    /// <summary>Jump text of a notification: "Go to Weaver" for building events, "Show on map" otherwise.</summary>
    private string LinkText(SimEvent e)
    {
        switch (e.Type)
        {
            case SimEventType.SettlementFounded or SimEventType.SettlementTradeExecuted or SimEventType.SettlementConquered
                or SimEventType.SettlementLost or SimEventType.AiInvasionLaunched or SimEventType.PirateRaidWarning or SimEventType.PirateRaid or SimEventType.PirateRaidAborted:
                return "Go to Trading Post";
            case SimEventType.ShipBuilt or SimEventType.ShipRepaired or SimEventType.ShipSold or SimEventType.EmbarkShipFull
                or SimEventType.PirateShipPlundered or SimEventType.PirateShipSurrendered:
                return "Go to ship";
        }
        if (Sim.State.Buildings.TryGetValue(e.EntityId, out var b) && Sim.Content.FindBuilding(b.DefId) is { } def) return $"Go to {def.Name}";
        if (Sim.Content.FindBuilding(e.Message ?? "") is { } named) return $"Go to {named.Name}";
        return "Show on map";
    }

    /// <summary>When a reported problem counts as solved: fire out, ruin cleared, plague over, residents happy again, raid over.
    /// Null = information only.</summary>
    private Func<bool>? ResolveRule(SimEvent e)
    {
        var id = e.EntityId;
        var start = Sim.CurrentTick;
        return e.Type switch
        {
            SimEventType.BuildingCaughtFire => () => OwnBuilding(id) is not { } b || !FireRules.IsBurning(b),
            SimEventType.BuildingBurnedDown => () => OwnBuilding(id) is not { IsRuin: true },
            SimEventType.PlagueOutbreak => () => OwnBuilding(id) is not { } b || !PlagueRules.IsInfected(b),
            SimEventType.ResidentsEmigrated => () => !Sim.State.Buildings.TryGetValue(id, out var b) || (b.Residence?.UnhappyTicks ?? 0) == 0,
            SimEventType.PirateRaidWarning or SimEventType.PirateRaid => () => Sim.CurrentTick - start > SimTime.SecondsToTicks(120),
            SimEventType.AiInvasionLaunched => () => OwnBuilding(id) is null
                || !Sim.State.Diplomacy.TryGetValue(DiplomacyRules.PairKey(Player, (int)e.Value), out var war) || war.Status != DiplomaticStatus.War
                || Sim.CurrentTick - start > SimTime.SecondsToTicks(240),
            SimEventType.SettlementLost or SimEventType.PiratesHiredAgainstYou or SimEventType.NativeWarDeclared
                => () => Sim.CurrentTick - start > SimTime.SecondsToTicks(180),
            _ => null,
        };
    }

    private void Log(SimEvent e, string text, Color color, string? detail = null)
    {
        var entry = MakeEntry(e, text, color, detail);
        EventLog.Add(entry);
    }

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
            case SimEventType.RouteWarning or SimEventType.MatchEnded or SimEventType.MatchContinued or SimEventType.MonumentUnlocked
                or SimEventType.Notification or SimEventType.DiplomacyChanged or SimEventType.DiplomacyOfferReceived
                or SimEventType.DiplomacyFavorPosted or SimEventType.DiplomacyFavorCompleted or SimEventType.DiplomacyTributeSent:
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
            case >= SimEventType.PirateWaveArrived and <= SimEventType.PirateNoNestSite:
                return PirateLocation(e);
            default:
                return BuildingCenter(e.EntityId);
        }
    }

    /// <summary>The building if it still stands and belongs to the player (a conquered one is no longer their problem).</summary>
    private BuildingState? OwnBuilding(int id) => Sim.State.Buildings.TryGetValue(id, out var b) && b.OwnerId == Player ? b : null;

    internal Vector3? BuildingCenter(int buildingId)
    {
        if (!Sim.State.Buildings.TryGetValue(buildingId, out var b) || Sim.Content.FindBuilding(b.DefId) is not { } def) return null;
        var (x, y) = Simulation.World.Footprint.Center(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
        return new Vector3((float)x, 0, (float)y);
    }

    private string BuildingName(string? defId) => Sim.Content.FindBuilding(defId ?? "")?.Name ?? "building";
    private string UnitName(string? defId) => Sim.Content.FindUnit(defId ?? "")?.Name ?? "unit";
    private string PlayerName(int playerId) => Sim.State.Players.TryGetValue(playerId, out var p) ? p.Name : "another player";
}
