using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Selection panel for one building (design S01 production, S02 residence, S03 Trading Post). The status pill
/// and the brass primary always name the current blocker (Go to Sheep Farm, Build road, Clear ruin, Repair), the body
/// shows flow, suppliers, checklists and facts, the footer holds Pause and Demolish (with a confirmation). Shipyards,
/// castles, towers, mines, quarries, foresters, service and storage buildings, ruins, construction sites, pirate and
/// native buildings get their own sections (partial files next to this one).</summary>
public sealed partial class BuildingPanel : SelectionPanel
{
    /// <summary>Raised by the Trading Post "Trade routes" button.</summary>
    public event Action? OpenRoutes;

    /// <summary>Raised by the Trading Post "Trade menu" button with the settlement id (DD-061).</summary>
    public event Action<int>? OpenTradeMenu;

    /// <summary>DD-062: "Select market cart" with the cart id.</summary>
    public event Action<int>? SelectMarketCart;

    /// <summary>DD-069: "Pirate nest" with the crew id.</summary>
    public event Action<int>? OpenPirateNest;

    /// <summary>DD-083: "Village" on a chief hut with the tribe id.</summary>
    public event Action<int>? OpenNativeVillage;

    /// <summary>Primary of this refresh (set by the sections, drawn last).</summary>
    private (string Text, string? Icon, Action OnClick, string? Disabled, TooltipSpec? Tip)? _primary;
    /// <summary>Footer controls after the buttons (S02: Upgrade automatically right of Upgrade).</summary>
    private Action? _footerTail;
    /// <summary>Secondary footer button of this refresh.</summary>
    private (string Text, string? Icon, Action OnClick, string? Disabled, TooltipSpec? Tip)? _secondary;

    private BuildingState _b = null!;
    private BuildingDefinition _def = null!;
    private SettlementState? _settlement;
    private bool _own;

    protected override void Build() => Name = "BuildingPanel";

    public override void Refresh()
    {
        if (!Sim.State.Buildings.TryGetValue(Selection.BuildingId, out var b) || Sim.Content.FindBuilding(b.DefId) is not { } def)
        {
            Visible = false;
            return;
        }
        _b = b;
        _def = def;
        _own = b.OwnerId == Player;
        Sim.State.Settlements.TryGetValue(b.SettlementId, out _settlement);
        _primary = null;
        _secondary = null;
        _footerTail = null;
        var core = def.IsSettlementCore && _settlement is not null && _settlement.TradingPostBuildingId == b.Id;

        // DD-064: the Trading Post's title is its settlement's name, renamable by the owner.
        Title = core ? _settlement!.Name : def.Name;
        var settlementId = _settlement?.Id ?? 0;
        SetRename(core && _own ? _settlement!.Name : null, name => Actions.RenameSettlement(settlementId, name));
        SetHeader(HeaderIcon(def, b), HeaderGoods(def, b), Subtitle(core));
        LocateTarget = Center(b);

        BeginRows();
        Log(Title);
        if (!b.IsRuin) AppendOwnership(b);
        if (b.IsRuin) RuinSection();
        else if (b.Construction == ConstructionState.UnderConstruction) ConstructionSection();
        else if (b.Residence is { } r) ResidenceSection(r);
        else if (core) TradingPostSection();
        else GeneralSection();
        if (!b.IsRuin && b.Construction == ConstructionState.Completed) CommonFacts();
        BuildFooter(core);
        EndRows();
    }

    // ---------------------------------------------------------------- header

    private static string HeaderIcon(BuildingDefinition def, BuildingState b)
    {
        if (b.IsRuin) return "fire";
        if (b.Residence is { } r) return "tier_" + r.TierId;
        if (def.IsSettlementCore || def.IsWarehouse) return "storage";
        if (def.Shipyard() || def.FleetLimitBonus > 0) return "fleet";
        return def.Category switch
        {
            BuildingCategory.Military => "cat_military",
            BuildingCategory.Public => "cat_public",
            BuildingCategory.Maritime => "cat_maritime",
            BuildingCategory.Infrastructure => "cat_infrastructure",
            BuildingCategory.Residence => "cat_residences",
            BuildingCategory.Storage => "cat_storage",
            _ => "cat_production",
        };
    }

    private static string? HeaderGoods(BuildingDefinition def, BuildingState b) =>
        !b.IsRuin && def.Recipe is { Outputs.Count: > 0 } recipe ? recipe.Outputs[0].Resource : null;

    private string Subtitle(bool core)
    {
        var place = _settlement?.Name ?? "";
        if (core)
        {
            var tier = TradingPostRules.CurrentTier(Sim.Content, _settlement!).Name;
            return _own ? $"{tier}, your settlement" : $"{tier}, {OwnerName(_b.OwnerId)}";
        }
        if (_b.Residence is { } r && !_b.IsRuin)
            return Join($"{r.Residents} of {r.MaxResidents} residents", place, _own ? null : OwnerName(_b.OwnerId));
        var (w, h) = Footprint.RotatedSize(_def.Footprint.Width, _def.Footprint.Height, _b.Rotation);
        return Join(place.Length > 0 ? place : null, $"{w} x {h}", _own ? null : OwnerName(_b.OwnerId));
    }

    private static string Join(params string?[] parts) => string.Join(", ", parts.Where(p => !string.IsNullOrEmpty(p)));

    private string OwnerName(int ownerId)
    {
        if (SimConstants.IsPirate(ownerId)) return PirateView.CrewName(Sim, ownerId);
        if (NativeView.Tribe(Sim, ownerId) is { } tribe) return tribe.Name;
        return Sim.State.Players.TryGetValue(ownerId, out var p) ? p.Name : "another player";
    }

    private Vector3 Center(BuildingState b)
    {
        var def = Sim.Content.GetBuilding(b.DefId);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        return new Vector3(b.Origin.X + w / 2f, 0, b.Origin.Y + h / 2f);
    }

    /// <summary>Selects another building and moves the camera to it (Go to supplier).</summary>
    private void GoTo(int buildingId)
    {
        if (!Sim.State.Buildings.TryGetValue(buildingId, out var target)) return;
        Selection.HoverBuildingId = 0;
        JumpTo(Center(target));
        Selection.SelectBuilding(buildingId);
    }

    // ---------------------------------------------------------------- footer

    private void Primary(string text, Action onClick, string? icon = null, string? disabled = null, TooltipSpec? tip = null) =>
        _primary ??= (text, icon, onClick, disabled, tip);

    private void Secondary(string text, Action onClick, string? icon = null, string? disabled = null, TooltipSpec? tip = null) =>
        _secondary ??= (text, icon, onClick, disabled, tip);

    private void BuildFooter(bool core)
    {
        if (!_own) { ForeignFooter(); return; }
        if (_def.Recipe is not null || _def.ServiceId is not null || _def.TrainsUnits || _b.Shipyard is not null)
            if (Toggleable()) Secondary(_b.Enabled ? "Pause" : "Resume", ToggleEnabled, _b.Enabled ? "pause" : "play", null,
                new TooltipSpec(_b.Enabled ? "Pause" : "Resume", _b.Enabled
                    ? "Stops work and saves part of the upkeep."
                    : "Starts work again at full upkeep."));
        if (_primary is { } p)
        {
            FooterButton("primary", ButtonKind.Primary, p.Text, p.OnClick, p.Icon, p.Disabled, p.Tip, expand: true);
            Log("Primary: " + p.Text);
        }
        if (_secondary is { } s && !(_primary is { } pp && pp.Text == s.Text))
        {
            var b = FooterButton("secondary", ButtonKind.Secondary, s.Text, s.OnClick, s.Icon, s.Disabled, s.Tip, expand: _primary is null);
            b.CustomMinimumSize = new Vector2(_primary is null ? 0 : 110, 40);
        }
        _footerTail?.Invoke();
        // S02: houses keep the footer for Upgrade, the demolish tool (X) removes them.
        if (_b.IsRuin || (_def.IsResidence && _b.Construction == ConstructionState.Completed)) return;
        var check = new DemolishBuildingCommand(_b.Id).Validate(Sim, Player);
        var disabled = check.Success ? null : core ? "Demolish all other buildings on this island first." : GameText.Rejection(check.Reason, check.Detail);
        FooterDanger("demolish", "demolish", _b.Construction == ConstructionState.UnderConstruction ? "Cancel construction" : "Demolish",
            ConfirmDemolish, disabled, core ? "Gives up the island. Only coins come back." : DemolishRefundText());
    }

    private void ForeignFooter()
    {
        if (_primary is { } p) FooterButton("primary", ButtonKind.Primary, p.Text, p.OnClick, p.Icon, p.Disabled, p.Tip, expand: true);
        if (_secondary is { } s) FooterButton("secondary", ButtonKind.Secondary, s.Text, s.OnClick, s.Icon, s.Disabled, s.Tip, expand: _primary is null);
    }

    private bool Toggleable() => _own && !_def.IsResidence && !_def.IsWarehouse && !_def.IsSettlementCore
        && _b.Construction == ConstructionState.Completed && !_b.IsRuin;

    private void ToggleEnabled()
    {
        if (Sim.State.Buildings.TryGetValue(Selection.BuildingId, out var b)) Actions.SetEnabled(b.Id, !b.Enabled);
    }

    private string DemolishRefundText()
    {
        if (_b.Construction == ConstructionState.UnderConstruction) return "Cancels the construction site. The full cost comes back.";
        var fraction = Sim.Content.Balance.DemolishRefundFraction;
        var refund = RefundCost(_def.BuildCost, fraction);
        return $"Gives back {fraction * 100:0} % of the build cost ({GameText.Cost(Sim, refund)}). Stored goods move to the island.";
    }

    private static CostDefinition RefundCost(CostDefinition cost, double fraction) => new()
    {
        Coins = (int)Math.Floor(cost.Coins * fraction),
        Goods = cost.Goods.Select(g => new ResourceAmount { Resource = g.Resource, Amount = (int)Math.Floor(g.Amount * fraction) })
            .Where(g => g.Amount > 0).ToList(),
    };

    private void ConfirmDemolish()
    {
        var id = _b.Id;
        var name = _def.IsSettlementCore && _settlement is not null ? _settlement.Name : _def.Name;
        if (_b.Construction == ConstructionState.UnderConstruction)
            Confirm($"Cancel the {name}?", "The construction site is removed and the full cost comes back.", "Cancel construction", () => Actions.Demolish(id));
        else if (_def.IsSettlementCore)
            Confirm($"Give up {name}?", "The Trading Post is torn down and the island is no longer yours. Its stock is lost, only coins come back.",
                "Give up island", () => Actions.Demolish(id));
        else
            Confirm($"Demolish the {name}?", DemolishRefundText(), "Demolish", () => Actions.Demolish(id));
    }

    // ---------------------------------------------------------------- ownership, ruin, construction

    private void AppendOwnership(BuildingState b)
    {
        if (SimConstants.IsPirate(b.OwnerId))
        {
            var line = "Pirates: " + PirateView.CrewName(Sim, b.OwnerId);
            if (Sim.State.FindPirateCrew(b.OwnerId) is { } crew && crew.NestBuildingId != 0) line += ", " + PirateView.StageName(Sim, crew);
            Note("pirates", line, PirateView.CrewColor(Sim, b.OwnerId).Lightened(0.3f));
            if (Sim.State.FindPirateCrew(b.OwnerId) is { } nestCrew && nestCrew.NestBuildingId == b.Id)
                Primary("Pirate nest", () => OpenPirateNest?.Invoke(b.OwnerId), "pirates",
                    tip: new TooltipSpec("Pirate nest", "Pay tribute, hire the crew against a rival or buy their loot."));
        }
        else if (NativeView.Tribe(Sim, b.OwnerId) is { } tribe)
        {
            Note("natives", $"{tribe.Name}, {NativeView.RelationStatus(Sim, tribe, Player)}", NativeView.TribeColor(Sim).Lightened(0.3f));
            if (tribe.ChiefHutBuildingId == b.Id && tribe.Status != NativeTribeStatus.Destroyed)
                Primary("Open village", () => OpenNativeVillage?.Invoke(b.OwnerId), "natives",
                    tip: new TooltipSpec("Village", "Barter, friendship and relocation."));
        }
        else if (!_own && Sim.State.Players.TryGetValue(b.OwnerId, out var owner))
            Note("owner", "Owned by " + owner.Name, UiTokens.Text2);
    }

    private void RuinSection()
    {
        Rows.Take("status", () => new StatusLine()).Set("Ruin", Tone.Danger);
        Log("Ruin");
        Note("ruin", _b.Residence is not null
            ? "Burned down or abandoned. Only a ruin remains, nobody lives here."
            : "Burned down. Only a ruin remains: no production, residents or service.");
        if (!_own) return;
        Note("ruin-hint", "Clearing the ruin frees the space. It is free, nothing comes back.", caption: true);
        Primary("Clear ruin", () => Actions.Demolish(_b.Id), "demolish");
    }

    private void ConstructionSection()
    {
        var total = Math.Max(1, SimTime.SecondsToTicks(_def.BuildTimeSeconds));
        var progress = 1.0 - (double)_b.ConstructionTicksRemaining / total;
        Rows.Take("status", () => new StatusLine()).Set("Under construction", Tone.Info, $"{progress * 100:0} %", UiTokens.Text2);
        Log("Under construction");
        Rows.Take("progress", () => new ThinBar(0, UiTokens.Brass, 6) { SizeFlagsHorizontal = SizeFlags.ExpandFill }).Value = (float)progress;
        Note("left", $"Ready in {Sel.Time(SimTime.TicksToSeconds(_b.ConstructionTicksRemaining))}.");
        if (!string.IsNullOrEmpty(_def.Description)) Note("desc", _def.Description, caption: true);
        if (_def.UpkeepPerMinute > 0)
            Fact("upkeep", "Upkeep", $"{Fmt(FinanceRules.UpkeepPerMinute(Sim, _def, _b))} coins / min after completion");
        AppendTaxTolerance();
    }

    // ---------------------------------------------------------------- facts shared by all completed buildings

    private void CommonFacts()
    {
        if (_b.Residence is not null || _def.IsSettlementCore) return;
        var facts = false;
        void Divide()
        {
            if (facts) return;
            facts = true;
            Line("facts-line");
        }
        if (_def.Workers > 0 && _own)
        {
            Divide();
            Fact("workers", "Workers", _def.Workers.ToString(System.Globalization.CultureInfo.InvariantCulture), null,
                new TooltipSpec("Workers", "People who work here. They count towards your population."));
        }
        if (_def.UpkeepPerMinute > 0 && _own)
        {
            Divide();
            var upkeep = FinanceRules.UpkeepPerMinute(Sim, _def, _b);
            var text = $"{Fmt(upkeep)} coins / min";
            if (FinanceRules.IsIdle(_b)) text += $", {Fmt(_def.UpkeepPerMinute)} when working";
            Fact("upkeep", "Upkeep", text);
        }
        if (_def.MaxPerPlayer > 0) { Divide(); Fact("limit", "Limit", $"Only {_def.MaxPerPlayer} per player"); }
        if (_def.FleetLimitBonus > 0)
        {
            Divide();
            Fact("fleet", "Fleet limit", $"+{_def.FleetLimitBonus}, ships {Simulation.Systems.Maritime.FleetRules.FleetCount(Sim, _b.OwnerId)} of {Simulation.Systems.Maritime.FleetRules.FleetLimit(Sim, _b.OwnerId)}");
        }
        AppendTaxTolerance();
    }

    // DD-063: palace and cathedral make one tier tolerate higher taxes for a while.
    private void AppendTaxTolerance()
    {
        if (_def.TaxTolerance is not { } tolerance || !Sim.State.Players.TryGetValue(_b.OwnerId, out var tolerant)) return;
        var tierName = Sim.Content.FindTier(tolerance.TierId)?.Name ?? tolerance.TierId;
        var bonus = MonumentRules.TaxToleranceBonus(Sim, tolerant, tolerance.TierId);
        if (bonus > 0)
            Note("tolerance", $"{tierName} tolerate taxes: up to {bonus:0.#} happiness against tax, {Math.Ceiling(MonumentRules.TaxToleranceSecondsLeft(Sim, tolerant) / 60):0} min left.", UiTokens.Success);
        else if (_b.Construction == ConstructionState.Completed)
            Note("tolerance", $"The tax tolerance of the {tierName} has worn off.", caption: true);
        else
            Note("tolerance", $"When finished, {tierName} tolerate higher taxes (up to {tolerance.Happiness:0} happiness, fading over {tolerance.DurationSeconds / 60:0} min).", caption: true);
    }

    // ---------------------------------------------------------------- names

    private string Res(string id) => GameText.ResourceName(Sim, id);

    private string NeedName(NeedDefinition need)
    {
        // DD-040 either-or need (e.g. spices or tobacco products): any alternative satisfies it.
        if (need.Kind == NeedKind.Good && need.IsEitherOr) return OrList(need.Targets.Select(Res).ToList());
        if (need.Kind == NeedKind.Good) return Res(need.Target);
        return ServiceName(need.Target);
    }

    private static string OrList(IReadOnlyList<string> parts) => parts.Count switch
    {
        0 => "",
        1 => parts[0],
        _ => string.Join(", ", parts.Take(parts.Count - 1)) + " or " + parts[^1],
    };

    private BuildingDefinition? ServiceBuilding(string serviceId)
    {
        foreach (var d in Sim.Content.Buildings)
            if (d.ServiceId == serviceId && d.FactionOnly is null) return d;
        foreach (var d in Sim.Content.Buildings)
            if (d.ProvidesService(serviceId) && d.FactionOnly is null) return d;
        return null;
    }

    private string ServiceName(string serviceId) => ServiceBuilding(serviceId)?.Name ?? serviceId;

    /// <summary>First placeable building that produces <paramref name="resource"/> (for "Build Sheep Farm").</summary>
    private BuildingDefinition? ProducerOf(string resource)
    {
        foreach (var d in Sim.Content.Buildings)
            if (d.Placeable && d.FactionOnly is null && d.Recipe is { } r && r.Outputs.Any(o => o.Resource == resource)) return d;
        return null;
    }

    /// <summary>Unlock condition as text ("50 Settlers"), or null when unlocked.</summary>
    private string? LockText(BuildingDefinition def)
    {
        if (ConstructionRules.IsUnlocked(Sim, Player, def)) return null;
        if (def.Unlock is { } u) return $"{u.MinResidents} {Sim.Content.FindTier(u.TierId)?.Name ?? u.TierId}";
        return "Locked";
    }

    /// <summary>Starts placing <paramref name="def"/> (blocker action), or explains why not.</summary>
    private void StartBuild(BuildingDefinition def)
    {
        Tool?.SelectBuilding(def.Id);
    }
}

/// <summary>Small definition helpers for the panels.</summary>
internal static class BuildingDefinitionExtensions
{
    public static bool Shipyard(this BuildingDefinition def) => def.BuildableShips.Count > 0;
}
