using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Panel for the selected building: state, production (inputs/outputs, progress, efficiency, missing
/// requirements), upkeep, enable/disable; residences (tier, residents, happiness, needs, tax, upgrade blockers,
/// upgrade / auto-upgrade); shipyards (build buttons, queue with progress and cancel); warehouses (island stock);
/// Trading Post tier, next tier cost/unlock and upgrade button (DD-034).</summary>
public sealed partial class BuildingPanel : UiWindow
{
    private RichTextLabel _info = null!;
    private ProgressBar _progress = null!;
    private Label _progressLabel = null!;
    private HBoxContainer _buttons = null!;
    private Button _enable = null!, _upgrade = null!, _tradingPostUpgrade = null!, _mineUpgrade = null!, _demolishRuin = null!;
    private CheckBox _auto = null!, _pickupBlocked = null!, _materialLock = null!, _autoPlant = null!;
    private HBoxContainer _toggles = null!;
    private VBoxContainer _extra = null!;
    private string _extraKey = "";
    private Label? _fleetLabel;
    private readonly StringBuilder _sb = new(512);

    /// <summary>Raised by the Trading Post "Trade routes" button.</summary>
    public event Action? OpenRoutes;

    /// <summary>Raised by the Trading Post "Trade menu" button with the settlement id (DD-061).</summary>
    public event Action<int>? OpenTradeMenu;

    /// <summary>DD-062: "Select market cart" with the cart id.</summary>
    public event Action<int>? SelectMarketCart;
    private Button _marketCart = null!;
    private int _marketCartId;

    /// <summary>DD-069: "Pirate nest" with the crew id.</summary>
    public event Action<int>? OpenPirateNest;
    private Button _repairBuilding = null!, _pirateNest = null!, _gate = null!;

    /// <summary>DD-083: "Village" on a chief hut with the tribe id.</summary>
    public event Action<int>? OpenNativeVillage;
    private Button _nativeVillage = null!;

    // DD-071/DD-073: gate state, healing occupancy and the capture state of a Trading Post.
    private void AppendMilitary(BuildingState b, BuildingDefinition def)
    {
        if (def.Gate && b.Construction == ConstructionState.Completed)
            _sb.Append(b.GateClosed ? "[color=#f0c070]Gate closed: nobody passes[/color]\n" : "[color=#a8e08a]Gate open for your and allied units[/color]\n");
        if (def.Heals && b.Construction == ConstructionState.Completed && b.OwnerId == Player)
            _sb.Append("Healing: ").Append(HealingRules.Occupants(Sim.State, b.Id)).Append('/').Append(Sim.Content.Military.HealCapacityPerBuilding)
                .Append(" units inside\n");
        if (b.Training is { Count: > 0 } && b.OwnerId != Player) _sb.Append("[color=#bfae8f]Training units[/color]\n");
        if (ConquestRules.Status(Sim, b.Id) is not { } capture || (capture.Progress <= 0 && capture.Capturer == 0)) return;
        var who = Sim.State.Players.TryGetValue(capture.ProgressOwnerId != 0 ? capture.ProgressOwnerId : capture.Capturer, out var p) ? p.Name : "an enemy";
        _sb.Append("[color=#f0907a][b]Capture ").Append(capture.Progress.ToString("0")).Append("%[/b] by ").Append(who).Append("[/color]\n");
        _sb.Append(capture.Block == CaptureBlock.None
            ? $"[color=#f0c070]{capture.Attackers} unit(s) capturing, +{capture.RatePerSecond:0.#}/s[/color]\n"
            : $"[color=#bfae8f]{HealthBars.CaptureBlockText(capture.Block)}[/color]\n");
    }

    // DD-069: crew line for pirate buildings, hit points and repair state of defensive buildings.
    private void AppendDefense(BuildingState b, BuildingDefinition def)
    {
        if (SimConstants.IsPirate(b.OwnerId))
        {
            _sb.Append("[color=").Append(PirateView.CrewColor(Sim, b.OwnerId).Lightened(0.3f).ToHtml(false)).Append("]Pirates: ")
                .Append(PirateView.CrewName(Sim, b.OwnerId)).Append("[/color]");
            if (Sim.State.FindPirateCrew(b.OwnerId) is { } crew && crew.NestBuildingId != 0)
                _sb.Append("  ·  ").Append(PirateView.StageName(Sim, crew));
            _sb.Append('\n');
        }
        else if (NativeView.Tribe(Sim, b.OwnerId) is { } tribe)
            _sb.Append("[color=").Append(NativeView.TribeColor(Sim).Lightened(0.3f).ToHtml(false)).Append(']').Append(tribe.Name)
                .Append("[/color]  ·  ").Append(NativeView.RelationStatus(Sim, tribe, Player)).Append('\n');
        if (def.Defense is not { } defense || b.Construction != ConstructionState.Completed) return;
        var health = BuildingCombatRules.Health(def, b);
        _sb.Append(health < defense.MaxHealth ? "[color=#f0c070]" : "[color=#bfae8f]").Append("Health ").Append(health).Append('/').Append(defense.MaxHealth);
        if (BuildingCombatRules.IsRepairing(b)) _sb.Append("  (repairing, ").Append(Fmt(SimTime.TicksToSeconds(b.RepairTicksRemaining))).Append(" s)");
        _sb.Append("[/color]\n");
        if (defense.Range > 0 && defense.Damage > 0)
            _sb.Append("[color=#bfae8f]Fires at hostile ships and land units within ").Append(Fmt(defense.Range)).Append(" tiles: ")
                .Append(defense.Damage).Append(" damage every ").Append(Fmt(defense.CooldownSeconds)).Append(" s[/color]\n");
    }

    private void RefreshDefenseButtons(BuildingState b, BuildingDefinition def, bool own)
    {
        _repairBuilding.Visible = own && def.Defense is not null && b.Construction == ConstructionState.Completed
            && b.Damage > 0 && !BuildingCombatRules.IsRepairing(b);
        if (_repairBuilding.Visible)
        {
            var (coins, goods) = BuildingCombatRules.RepairCost(def, b);
            var cost = GameText.Cost(Sim, new CostDefinition { Coins = coins, Goods = goods });
            var check = new RepairBuildingCommand(b.Id).Validate(Sim, Player);
            _repairBuilding.Disabled = !check.Success;
            _repairBuilding.TooltipText = check.Success
                ? $"Repair to full health ({cost}, {Fmt(SimTime.TicksToSeconds(BuildingCombatRules.RepairTicks(def, b)))} s)"
                : $"Repair ({cost}): {GameText.Rejection(check.Reason, check.Detail)}";
        }
        _pirateNest.Visible = SimConstants.IsPirate(b.OwnerId) && Sim.State.FindPirateCrew(b.OwnerId)?.NestBuildingId == b.Id;
        _nativeVillage.Visible = NativeView.Tribe(Sim, b.OwnerId) is { } tribe && tribe.ChiefHutBuildingId == b.Id
            && tribe.Status != NativeTribeStatus.Destroyed;
        _gate.Visible = own && def.Gate && b.Construction == ConstructionState.Completed;
        if (_gate.Visible)
        {
            _gate.Text = b.GateClosed ? "Open gate" : "Close gate";
            _gate.TooltipText = b.GateClosed ? "Let your and allied units pass again" : "Close the gate for everyone, your own units included";
        }
    }

    /// <summary>Test hook (scenario test): the info text of the last refresh.</summary>
    internal string InfoText => _info.Text;

    protected override void Build()
    {
        _info = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, CustomMinimumSize = new Vector2(300, 0), MouseFilter = MouseFilterEnum.Pass };
        _info.AddThemeFontSizeOverride("normal_font_size", 13);
        _info.AddThemeFontSizeOverride("bold_font_size", 13);
        _info.AddThemeColorOverride("default_color", Palette.UiText);
        Body.AddChild(_info);

        var row = new HBoxContainer();
        _progress = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.001, ShowPercentage = false, CustomMinimumSize = new Vector2(200, 12), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var fill = new StyleBoxFlat { BgColor = new Color(0.85f, 0.7f, 0.35f) };
        var bg = new StyleBoxFlat { BgColor = new Color(0.1f, 0.07f, 0.05f, 0.9f) };
        _progress.AddThemeStyleboxOverride("fill", fill);
        _progress.AddThemeStyleboxOverride("background", bg);
        _progressLabel = Small();
        row.AddChild(_progress);
        row.AddChild(_progressLabel);
        Body.AddChild(row);

        _buttons = new HBoxContainer();
        _buttons.AddThemeConstantOverride("separation", 4);
        _enable = SmallButton("Disable", ToggleEnabled, "Pause production (reduced upkeep)");
        _upgrade = SmallButton("Upgrade", () => Actions.Upgrade(Selection.BuildingId), "Upgrade this residence to the next tier");
        _auto = new CheckBox { Text = "Auto-upgrade", FocusMode = FocusModeEnum.None, TooltipText = "Upgrade automatically once all requirements are met" };
        _auto.AddThemeFontSizeOverride("font_size", 13);
        _auto.Toggled += on => Actions.SetAutoUpgrade(Selection.BuildingId, on);
        _tradingPostUpgrade = SmallButton("Upgrade Trading Post", () => Actions.UpgradeTradingPost(Selection.BuildingId), "Upgrade the Trading Post to the next tier");
        _demolishRuin = SmallButton("Clear ruin", () => Actions.Demolish(Selection.BuildingId), "Demolish the ruin (free, nothing is refunded)");
        _mineUpgrade = SmallButton("Upgrade mine", () => Actions.UpgradeMine(Selection.BuildingId), "Upgrade this mine");
        _buttons.AddChild(_enable);
        _buttons.AddChild(_demolishRuin);
        _buttons.AddChild(_upgrade);
        _buttons.AddChild(_tradingPostUpgrade);
        _buttons.AddChild(_mineUpgrade);
        _buttons.AddChild(_auto);
        _marketCart = SmallButton("Request market cart", RequestOrSelectMarketCart);
        _buttons.AddChild(_marketCart);
        _repairBuilding = SmallButton("Repair", () => Actions.RepairBuilding(Selection.BuildingId), "Repair this building");
        _buttons.AddChild(_repairBuilding);
        _pirateNest = SmallButton("Pirate nest", () =>
        {
            if (Sim.State.Buildings.TryGetValue(Selection.BuildingId, out var nb)) OpenPirateNest?.Invoke(nb.OwnerId);
        }, "Tribute, contracts and fence goods");
        _buttons.AddChild(_pirateNest);
        _nativeVillage = SmallButton("Village", () =>
        {
            if (Sim.State.Buildings.TryGetValue(Selection.BuildingId, out var vb)) OpenNativeVillage?.Invoke(vb.OwnerId);
        }, "Barter, friendship and relocation");
        _buttons.AddChild(_nativeVillage);
        _gate = SmallButton("Close gate", () =>
        {
            if (Sim.State.Buildings.TryGetValue(Selection.BuildingId, out var gb)) Actions.SetGateOpen(gb.Id, gb.GateClosed);
        });
        _buttons.AddChild(_gate);
        Body.AddChild(_buttons);

        // DD-055: cart pickup block (producers) and building material lock (Trading Post / Marketplace).
        _toggles = new HBoxContainer();
        _toggles.AddThemeConstantOverride("separation", 8);
        _pickupBlocked = new CheckBox { Text = "Block cart pickup", FocusMode = FocusModeEnum.None, TooltipText = "Carts leave the goods here; carriers of nearby workshops still fetch them" };
        _pickupBlocked.AddThemeFontSizeOverride("font_size", 13);
        _pickupBlocked.Toggled += on => Actions.SetPickupBlocked(Selection.BuildingId, on);
        _materialLock = new CheckBox { Text = "Lock building material", FocusMode = FocusModeEnum.None, TooltipText = "Houses of this island do not upgrade while it costs wood, bricks or tools" };
        _materialLock.AddThemeFontSizeOverride("font_size", 13);
        _materialLock.Toggled += on =>
        {
            if (Sim.State.Buildings.TryGetValue(Selection.BuildingId, out var b)) Actions.SetBuildingMaterialLock(b.SettlementId, on);
        };
        _autoPlant = new CheckBox { Text = "Auto-plant trees", FocusMode = FocusModeEnum.None, TooltipText = "Automatically plants trees for free on empty tiles in range when no grown tree is ready" };
        _autoPlant.AddThemeFontSizeOverride("font_size", 13);
        _autoPlant.Toggled += on => Actions.SetAutoPlant(Selection.BuildingId, on);
        _toggles.AddChild(_pickupBlocked);
        _toggles.AddChild(_autoPlant);
        _toggles.AddChild(_materialLock);
        Body.AddChild(_toggles);

        _extra = new VBoxContainer();
        _extra.AddThemeConstantOverride("separation", 3);
        Body.AddChild(_extra);
    }

    private void RequestOrSelectMarketCart()
    {
        if (_marketCartId != 0) SelectMarketCart?.Invoke(_marketCartId);
        else Actions.RequestMarketCart(Selection.BuildingId);
    }

    // DD-009: the processor's carrier fetches inputs from producers (or a warehouse) in its square catchment.
    private void AppendCarrier(BuildingState b, BuildingDefinition def, RecipeDefinition recipe)
    {
        _sb.Append("Catchment: ").Append(def.FetchRadius).AppendLine(" tiles (carrier walks, no road needed)");
        if (CarrierRules.GetCarrier(Sim, b) is { } carrier)
        {
            var resource = carrier.Resource is null ? "goods" : GameText.ResourceName(Sim, carrier.Resource);
            var source = Sim.State.Buildings.TryGetValue(carrier.SourceId, out var s) && Sim.Content.FindBuilding(s.DefId) is { } sd
                ? sd.Name : "source";
            if (!carrier.Returning)
                _sb.Append("Carrier walking to ").Append(source).Append(" for ").Append(b.CarrierAmount).Append(' ').Append(resource).Append('\n');
            else if (b.CarrierAmount > 0)
                _sb.Append("Carrier bringing ").Append(b.CarrierAmount).Append(' ').Append(resource).Append(" back from ").Append(source).Append('\n');
            else
                _sb.AppendLine("Carrier returning empty-handed");
            return;
        }
        if (!b.Enabled)
        {
            _sb.AppendLine("Carrier paused (building disabled)");
            return;
        }
        string? missingName = null;
        BuildingState? waitingAt = null;
        string? waitingFor = null;
        var anyMissing = false;
        foreach (var i in recipe.Inputs)
        {
            var missing = def.InputCapacity - ProductionRules.Amount(b.InputStorage, i.Resource) - ProductionRules.Amount(b.IncomingReserved, i.Resource);
            if (missing <= 0) continue;
            anyMissing = true;
            if (CarrierRules.FindSource(Sim, Player, def, b.Origin, b.Rotation, i.Resource) is not null)
            {
                _sb.Append("Carrier about to fetch ").AppendLine(GameText.ResourceName(Sim, i.Resource));
                return;
            }
            // A producer in reach that has nothing ready yet is not a missing source.
            if (waitingAt is null && CarrierRules.FindSource(Sim, Player, def, b.Origin, b.Rotation, i.Resource, requireStock: false) is { } producer)
            {
                waitingAt = producer;
                waitingFor = GameText.ResourceName(Sim, i.Resource);
                continue;
            }
            missingName ??= GameText.ResourceName(Sim, i.Resource);
        }
        if (!anyMissing) _sb.AppendLine("Carrier idle (input storage full)");
        else if (waitingAt is not null && missingName is null)
            _sb.Append("Carrier waiting for ").Append(waitingFor).Append(" from ")
                .AppendLine(Sim.Content.GetBuilding(waitingAt.DefId).Name);
        else _sb.Append("[color=#f0b25e]No ").Append(missingName).Append(" source in reach. Build a producer within ")
            .Append(def.FetchRadius).AppendLine(" tiles or a marketplace with stock.[/color]");
    }

    private void ToggleEnabled()
    {
        if (Sim.State.Buildings.TryGetValue(Selection.BuildingId, out var b)) Actions.SetEnabled(b.Id, !b.Enabled);
    }

    public override void Refresh()
    {
        if (!Sim.State.Buildings.TryGetValue(Selection.BuildingId, out var b) || Sim.Content.FindBuilding(b.DefId) is not { } def)
        {
            Visible = false;
            return;
        }
        var own = b.OwnerId == Player;
        Sim.State.Settlements.TryGetValue(b.SettlementId, out var settlement);
        // DD-064: the Trading Post's title is its settlement's name, renamable by the owner.
        var core = def.IsSettlementCore && settlement is not null && settlement.TradingPostBuildingId == b.Id;
        Title = core ? $"{settlement!.Name} ({def.Name})" : def.Name;
        var settlementId = settlement?.Id ?? 0;
        SetRename(core && own ? settlement!.Name : null, name => Actions.RenameSettlement(settlementId, name));
        _sb.Clear();
        if (!own && Sim.State.Players.TryGetValue(b.OwnerId, out var owner))
            _sb.Append("[color=#e9b8a8]Owned by ").Append(owner.Name).Append("[/color]\n");
        if (settlement is not null && !core) _sb.Append("[color=#bfae8f]").Append(settlement.Name).Append("[/color]\n");
        if (!b.IsRuin)
        {
            AppendDefense(b, def);
            AppendMilitary(b, def);
        }

        if (def.QuarrySlots > 0 && own)
        {
            var entrance = MiningRules.Entrance(b.Origin, def, b.Rotation);
            _sb.Append("Workplaces occupied: ").Append(QuarryRules.Occupancy(Sim, b)).Append('/').Append(def.QuarrySlots)
                .Append("\nWorker entrance (").Append(entrance.X).Append(", ").Append(entrance.Y).Append(")\nNo road needed here.\n");
            if (!b.Enabled) _sb.AppendLine("Quarry disabled");
        }
        if (def.Mining is not null && own)
        {
            var entrance = MiningRules.Entrance(b.Origin, def, b.Rotation);
            _sb.Append(def.Mining.Deposit == DepositKind.Gold ? "Mining a gold vein\n" : "Mining an iron vein\n");
            // DD-056: the mountain's shared ore reserve.
            if (MineRules.MountainAt(Sim, b.Origin) is { } mountain && def.Mining.Deposit == DepositKind.Iron)
            {
                var left = MineRules.Remaining(Sim, mountain);
                if (!def.Mining.Finite) _sb.Append("Ore reserve: unlimited (deep mine)\n");
                else
                    _sb.Append("Ore reserve: [color=").Append(left > 0 ? "#e8dcc0" : "#f0907a").Append(']').Append(left).Append(" t[/color] of ")
                        .Append(MineRules.OriginalReserve(Sim, mountain)).Append(" t (shared by every mine on this mountain)\n");
            }
            else if (def.Mining.Deposit == DepositKind.Gold) _sb.Append("Gold reserve: unlimited\n");
            _sb.Append(Sim.Grid.IsMineConnected(b.Origin, def, b.Rotation, Player)
                    ? "Cart pickup connected" : "[color=#f0b25e]Connect a road for cart pickup[/color]")
                .Append(" (").Append(entrance.X).Append(", ").Append(entrance.Y).Append(")\n");
        }

        var progress = -1.0;
        var progressText = "";
        if (b.IsRuin)
        {
            // DD-049: a ruin only blocks its tiles until it is demolished (free, nothing returned).
            _sb.Append(b.Residence is not null
                ? "[color=#f0907a]Burned down or abandoned. Only a ruin remains: no residents.[/color]\n"
                : "[color=#f0907a]Burned down. Only a ruin remains: no production, residents or service.[/color]\n");
            _sb.Append(own ? "Clear the ruin to free the space. Demolishing it is free, but nothing is refunded.\n" : "");
            _info.Text = _sb.ToString().TrimEnd('\n');
            _progress.Visible = _progressLabel.Visible = false;
            _enable.Visible = _upgrade.Visible = _tradingPostUpgrade.Visible = _mineUpgrade.Visible = _auto.Visible = false;
            _repairBuilding.Visible = _pirateNest.Visible = _nativeVillage.Visible = _marketCart.Visible = _gate.Visible = false;
            _demolishRuin.Visible = own;
            _buttons.Visible = own;
            _toggles.Visible = false;
            RefreshExtra(b, def, own);
            return;
        }
        if (FireRules.IsBurning(b)) AppendFire(b);
        if (b.Construction == ConstructionState.UnderConstruction)
        {
            var total = Math.Max(1, SimTime.SecondsToTicks(def.BuildTimeSeconds));
            progress = 1.0 - (double)b.ConstructionTicksRemaining / total;
            progressText = $"Building {progress:P0}";
            _sb.Append("Under construction, ").Append(Fmt(SimTime.TicksToSeconds(b.ConstructionTicksRemaining))).Append(" s left\n");
        }
        else if (b.Residence is { } r) AppendResidence(b, r);
        else
        {
            if (def.Recipe is { } recipe)
            {
                progress = ProductionRules.Progress(Sim, b);
                progressText = $"{progress:P0}";
                if (def.QuarryRange == 0 || b.Status != ProductionStatus.MissingResource || !own)
                    AppendStatus(b, def);
                if (def.Harvest is { } harvest && own) AppendHarvest(b, def, harvest);
                if (def.QuarryRange > 0 && own)
                {
                    _sb.Append("Walking range: ").Append(def.QuarryRange).AppendLine(" tiles");
                    if (QuarryRules.GetWorker(Sim, b) is { } mason)
                    {
                        _sb.Append(mason.Extracting ? "Cutting stone" : mason.Returning ? "Carrying stone back" : "Walking to quarry")
                            .Append(" (").Append(mason.Target.X).Append(", ").Append(mason.Target.Y).AppendLine(")");
                    }
                    else if (b.QuarryId == 0 && b.Status == ProductionStatus.MissingResource)
                    {
                        var reachable = QuarryRules.FindQuarry(Sim, Player, def, b.Origin, b.Rotation, false);
                        if (reachable == null) _sb.AppendLine("No reachable quarry. Check the path.");
                        else _sb.AppendLine("Waiting for a free quarry workplace.");
                    }
                }
                if (def.FetchRadius > 0 && own) AppendCarrier(b, def, recipe);
                if (def.Mining != null && Sim.Map.GetIsland(b.Origin) is { } island &&
                    Driver.IsExplored(island.Id) && MiningRules.GetWorker(Sim, b) is { } worker)
                    _sb.AppendLine(worker.Extracting ? "Extracting at the mountain" : worker.Returning ? "Carrying load back" : "Walking to the mountain");
                _sb.Append("Efficiency: ").Append((b.Efficiency * 100).ToString("0")).Append("%");
                _sb.Append("   Cycle: ").Append(Fmt(SimTime.TicksToSeconds(ProductionRules.CycleTicks(def, b)))).Append(" s\n");
                if (b.Construction == ConstructionState.Completed)
                {
                    var util = b.Utilization;
                    var uc = util >= 0.75 ? "#a8e08a" : util >= 0.4 ? "#f0c070" : "#f0907a";
                    _sb.Append("Utilization: [color=").Append(uc).Append(']').Append((util * 100).ToString("0")).Append("%[/color]\n");
                }
                if (b.PickupBlocked) _sb.Append("[color=#f0c070]Cart pickup blocked[/color]\n");
                foreach (var i in recipe.Inputs)
                    _sb.Append("In:  ").Append(GameText.ResourceName(Sim, i.Resource)).Append(' ')
                        .Append(ProductionRules.Amount(b.InputStorage, i.Resource)).Append('/').Append(def.InputCapacity)
                        .Append("  (").Append(i.Amount).Append(" per cycle)\n");
                foreach (var o in recipe.Outputs)
                    _sb.Append("Out: ").Append(GameText.ResourceName(Sim, o.Resource)).Append(' ')
                        .Append(ProductionRules.Amount(b.OutputStorage, o.Resource)).Append('/').Append(def.OutputCapacity)
                        .Append("  (").Append(o.Amount).Append(" per cycle)\n");
                if (def.NaturalResource is { } nr && Sim.Content.FindNaturalResource(nr.Resource) is { } resource)
                {
                    var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
                    var usable = Sim.Grid.CountUsableResource(resource, b.Origin, w, h, nr.Radius, b.Id);
                    _sb.Append(resource.Name).Append("  ").Append(usable.ToString("0.#")).Append('/').Append(nr.MinTiles)
                        .Append(" tiles for full yield\n");
                }
                if (def.RequiredFertility is { } f) _sb.Append("Needs fertility: ").Append(Sim.Content.FindFertility(f)?.Name ?? f).Append('\n');
            }
            if (def.ServiceId is not null)
            {
                _sb.Append("Service radius ").Append(def.ServiceRadius).Append(" tiles");
                _sb.Append(b.Enabled ? "" : "  [color=#f0907a](disabled)[/color]").Append('\n');
                if (def.ExtraServiceIds.Count > 0)
                    _sb.Append("Also serves as: ").Append(string.Join(", ", def.ExtraServiceIds.Select(ServiceName))).Append('\n');
                if (def.ServiceId == Sim.Content.Balance.FireStationServiceId && b.Construction == ConstructionState.Completed)
                    AppendFireCart(b);
            }
            if (def.IsWarehouse && settlement is not null) AppendWarehouse(settlement, def);
            if (b.Shipyard is { } yard)
            {
                if (yard.Queue.Count > 0)
                {
                    var head = yard.Queue[0];
                    progress = head.TotalTicks <= 0 ? 0 : 1.0 - (double)head.TicksRemaining / head.TotalTicks;
                    progressText = $"{progress:P0}";
                }
                if (!b.IsRoadConnected) _sb.Append("[color=#f0907a]No road connection: construction paused[/color]\n");
            }
        }
        if (def.RequiresRoad && b.Construction == ConstructionState.Completed && !b.IsRoadConnected && b.Residence is null && b.Shipyard is null)
            _sb.Append("[color=#f0907a]Not connected to a warehouse by road[/color]\n");
        if (def.TaxTolerance is { } tolerance && Sim.State.Players.TryGetValue(b.OwnerId, out var tolerant))
        {
            var tierName = Sim.Content.FindTier(tolerance.TierId)?.Name ?? tolerance.TierId;
            var bonus = MonumentRules.TaxToleranceBonus(Sim, tolerant, tolerance.TierId);
            if (bonus > 0)
                _sb.Append("[color=#a8e08a]").Append(tierName).Append(" tolerate taxes: +").Append(bonus.ToString("0.#"))
                    .Append(" happiness against tax, ").Append(Math.Ceiling(MonumentRules.TaxToleranceSecondsLeft(Sim, tolerant) / 60).ToString("0"))
                    .Append(" min left[/color]\n");
            else if (b.Construction == ConstructionState.Completed)
                _sb.Append(tierName).Append("' tax tolerance has worn off\n");
            else
                _sb.Append("On completion ").Append(tierName).Append(" tolerate higher taxes (up to +").Append(tolerance.Happiness.ToString("0"))
                    .Append(" happiness, fading over ").Append((tolerance.DurationSeconds / 60).ToString("0")).Append(" min)\n");
        }
        if (def.MaxPerPlayer > 0) _sb.Append("Only ").Append(def.MaxPerPlayer).Append(" per player\n");
        if (def.FleetLimitBonus > 0)
            _sb.Append("Fleet limit +").Append(def.FleetLimitBonus).Append(" (ships ").Append(FleetRules.FleetCount(Sim, b.OwnerId))
                .Append('/').Append(FleetRules.FleetLimit(Sim, b.OwnerId)).Append(")\n");
        if (def.UpkeepPerMinute > 0)
        {
            var upkeep = FinanceRules.UpkeepPerMinute(Sim, def, b);
            _sb.Append("Upkeep: ").Append(Fmt(upkeep)).Append(" coins/min");
            if (b.Construction == ConstructionState.UnderConstruction) _sb.Append(" (after completion)");
            else if (FinanceRules.IsIdle(b)) _sb.Append(" (idle, active ").Append(Fmt(def.UpkeepPerMinute)).Append(')');
            _sb.Append('\n');
        }
        _info.Text = _sb.ToString().TrimEnd('\n');

        _progress.Visible = _progressLabel.Visible = progress >= 0;
        if (progress >= 0)
        {
            _progress.Value = progress;
            _progressLabel.Text = progressText;
        }

        var toggleable = own && !def.IsResidence && !def.IsWarehouse && !def.IsSettlementCore && b.Construction == ConstructionState.Completed;
        _enable.Visible = toggleable;
        _demolishRuin.Visible = false;
        _enable.Text = b.Enabled ? "Disable" : "Enable";
        var residence = own && b.Residence is not null && b.Construction == ConstructionState.Completed;
        var blockers = residence ? PopulationRules.GetUpgradeBlockers(Sim, b) : UpgradeBlockers.NotResidence;
        _upgrade.Visible = residence && !blockers.HasFlag(UpgradeBlockers.MaxTier);
        _upgrade.Disabled = blockers != UpgradeBlockers.None;
        _upgrade.TooltipText = blockers == UpgradeBlockers.None ? "Upgrade this residence to the next tier" : "Missing: " + string.Join(", ", GameText.UpgradeBlockers(blockers));
        _auto.Visible = residence && !blockers.HasFlag(UpgradeBlockers.MaxTier);
        if (b.Residence is { } res && _auto.ButtonPressed != res.AutoUpgrade) _auto.SetPressedNoSignal(res.AutoUpgrade);
        // DD-034: Trading Post upgrade (validated by the same rules as the command).
        var tradingPost = own && def.IsSettlementCore && settlement is not null && b.Construction == ConstructionState.Completed
            && TradingPostRules.NextTier(Sim.Content, settlement) is not null;
        _tradingPostUpgrade.Visible = tradingPost;
        if (tradingPost)
        {
            var check = TradingPostRules.CheckUpgrade(Sim, Player, settlement!);
            _tradingPostUpgrade.Disabled = !check.Success;
            _tradingPostUpgrade.TooltipText = check.Success
                ? $"Upgrade to {TradingPostRules.NextTier(Sim.Content, settlement!)!.Name}"
                : GameText.Reason(check.Reason);
        }
        // DD-056: mine upgrade (large mine, then deep mine on an exhausted mountain).
        var mineNext = own && b.Construction == ConstructionState.Completed ? MineRules.UpgradeTarget(Sim, b) : null;
        _mineUpgrade.Visible = mineNext is not null;
        if (mineNext is not null)
        {
            var check = MineRules.CheckUpgrade(Sim, Player, b);
            _mineUpgrade.Text = "Upgrade to " + mineNext.Name;
            _mineUpgrade.Disabled = !check.Success;
            var cost = GameText.Cost(Sim, mineNext.BuildCost);
            _mineUpgrade.TooltipText = check.Success ? $"{mineNext.Description}\nCost: {cost}"
                : $"{GameText.Reason(check.Reason)}{(check.Detail is { } d ? ": " + d : "")}\nCost: {cost}";
        }
        // DD-062: one market cart per own Marketplace / Trading Post.
        _marketCart.Visible = own && def.IsWarehouse && b.Construction == ConstructionState.Completed && !b.IsRuin;
        if (_marketCart.Visible)
        {
            _marketCartId = MarketCartRules.CartOf(Sim, b.Id)?.Id ?? 0;
            var cost = GameText.Cost(Sim, Sim.Content.Balance.MarketCart.Cost);
            if (_marketCartId != 0)
            {
                _marketCart.Text = "Select market cart";
                _marketCart.Disabled = false;
                _marketCart.TooltipText = "Select this building's market cart";
            }
            else
            {
                var check = new RequestMarketCartCommand(b.Id).Validate(Sim, Player);
                _marketCart.Text = "Request market cart";
                _marketCart.Disabled = !check.Success;
                _marketCart.TooltipText = check.Success
                    ? $"A cart you steer over the island to carry {Sim.Content.Balance.MarketCart.CargoSlots}x{Sim.Content.Balance.MarketCart.SlotCapacity} t and trade with other settlements\nCost: {cost}"
                    : $"{GameText.Reason(check.Reason)}{(check.Detail is { } d ? ": " + d : "")}\nCost: {cost}";
            }
        }
        RefreshDefenseButtons(b, def, own);
        _buttons.Visible = _enable.Visible || _upgrade.Visible || _tradingPostUpgrade.Visible || _mineUpgrade.Visible || _marketCart.Visible
            || _repairBuilding.Visible || _pirateNest.Visible || _nativeVillage.Visible || _gate.Visible;

        _pickupBlocked.Visible = own && def.Recipe is { Outputs.Count: > 0 };
        if (_pickupBlocked.Visible && _pickupBlocked.ButtonPressed != b.PickupBlocked) _pickupBlocked.SetPressedNoSignal(b.PickupBlocked);
        _materialLock.Visible = own && settlement is not null && b.Construction == ConstructionState.Completed
            && (def.IsSettlementCore || def.ServiceId == Sim.Content.Balance.GoodsSupplyServiceId);
        if (_materialLock.Visible && _materialLock.ButtonPressed != settlement!.BuildingMaterialLocked)
            _materialLock.SetPressedNoSignal(settlement.BuildingMaterialLocked);
        _autoPlant.Visible = own && def.Harvest?.Target == HarvestTarget.Tree && !b.IsRuin;
        if (_autoPlant.Visible && _autoPlant.ButtonPressed != b.AutoPlant) _autoPlant.SetPressedNoSignal(b.AutoPlant);
        _toggles.Visible = _pickupBlocked.Visible || _autoPlant.Visible || _materialLock.Visible;

        RefreshExtra(b, def, own);
    }

    // DD-011: forester / crop farm worker activity and plants in range.
    private void AppendHarvest(BuildingState b, BuildingDefinition def, HarvestDefinition harvest)
    {
        var tree = harvest.Target == HarvestTarget.Tree;
        var plant = tree ? "Trees" : (harvest.Crop is { } c && Sim.Content.FindCrop(c) is { } crop
            ? GameText.ResourceName(Sim, crop.Resource) + " fields" : "Fields");
        var all = HarvestRules.CountTargets(Sim, Player, def, b.Origin, b.Rotation, readyOnly: false);
        var ready = HarvestRules.CountTargets(Sim, Player, def, b.Origin, b.Rotation, readyOnly: true);
        _sb.Append(plant).Append(" in range (").Append(harvest.Radius).Append(" tiles): ").Append(all)
            .Append(" (").Append(ready).Append(tree ? " grown)\n" : " ripe)\n");
        if (HarvestRules.GetWorker(Sim, b) is { } worker)
            _sb.Append(worker.Extracting ? (tree ? "Felling a tree" : "Harvesting")
                    : worker.Returning ? (tree ? "Carrying wood back" : "Carrying the harvest back")
                    : (tree ? "Walking to a tree" : "Walking to a field"))
                .Append(" (").Append(worker.Target.X).Append(", ").Append(worker.Target.Y).AppendLine(")");
        else if (all == 0)
            _sb.AppendLine(tree ? "Plant trees nearby with the Tree tool." : "Plant fields nearby with the Field tool.");
    }

    private void AppendStatus(BuildingState b, BuildingDefinition? def = null)
    {
        if (def?.Harvest is { } harvest && b.Status == ProductionStatus.MissingResource)
        {
            _sb.Append("Status: [color=#f0907a]")
                .Append(harvest.Target == HarvestTarget.Tree ? "No grown trees in range" : "No ripe fields in range")
                .Append("[/color]\n");
            return;
        }
        var color = b.Status switch
        {
            ProductionStatus.Producing => "#a8e08a",
            ProductionStatus.Idle => "#e8ddc4",
            _ => "#f0907a",
        };
        _sb.Append("Status: [color=").Append(color).Append(']').Append(GameText.Status(b.Status)).Append("[/color]\n");
    }

    // DD-049: burning building, time left until it burns down and whether a fire station can help.
    private void AppendFire(BuildingState b)
    {
        var left = Math.Max(0, FireRules.BurnDownTicks(Sim) - b.FireTicks);
        _sb.Append("[color=#ff8a4a][b]On fire![/b] Burns down in ").Append(Fmt(SimTime.TicksToSeconds(left))).Append(" s[/color]\n");
        var cartComing = false;
        var covered = false;
        foreach (var s in Sim.State.Buildings.Values)
        {
            if (s.FireCartTargetId == b.Id && !s.FireCartReturning && s.FireCartPath is not null) cartComing = true;
            else if (!covered && FireRules.Covers(Sim, s, b)) covered = true;
        }
        if (cartComing) _sb.Append("[color=#a8e08a]Fire cart on its way[/color]\n");
        else if (covered) _sb.Append("[color=#f0c070]Fire station in range, waiting for a free cart[/color]\n");
        else _sb.Append("[color=#f0907a]No fire station in range with a road connection[/color]\n");
    }

    private void AppendFireCart(BuildingState station)
    {
        if (FireRules.GetFireCart(Sim, station) is not { } cart)
        {
            _sb.AppendLine(station.Enabled ? "Fire cart ready at the station" : "Fire cart idle (station disabled)");
            return;
        }
        var target = Sim.State.Buildings.TryGetValue(cart.TargetId, out var t) && Sim.Content.FindBuilding(t.DefId) is { } td ? td.Name : null;
        if (cart.Returning) _sb.AppendLine("Fire cart returning to the station");
        else _sb.Append("Fire cart driving to ").Append(target ?? "a fire").Append('\n');
    }

    // DD-049: plague in a house; a doctor in range heals it, otherwise it runs its course.
    private void AppendPlague(BuildingState b, ResidenceState r)
    {
        if (r.PlagueTicks <= 0)
        {
            // DD-050: immune for a while after the plague ended.
            if (r.PlagueImmuneTicks > 0)
                _sb.Append("[color=#a8e08a]Immune to the plague for about ").Append(Fmt(SimTime.TicksToSeconds(r.PlagueImmuneTicks))).Append(" s[/color]\n");
            return;
        }
        var balance = Sim.Content.Balance;
        _sb.Append("[color=#9fd18a][b]Plague![/b] Residents are dying, no growth, happiness -").Append(balance.PlagueHappinessPenalty).Append("[/color]\n");
        if (PopulationRules.IsCovered(Sim, b, balance.DoctorServiceId))
            _sb.Append("[color=#a8e08a]Doctor in range: healing[/color]\n");
        else
        {
            var left = Math.Max(0, balance.PlagueDurationSeconds - SimTime.TicksToSeconds(r.PlagueTicks - 1));
            _sb.Append("[color=#f0c070]No doctor in range: ends in about ").Append(Fmt(left)).Append(" s[/color]\n");
        }
    }

    // DD-059: unhappy houses lose residents; empty houses decay to a ruin.
    private void AppendEmigration(BuildingState b, ResidenceState r)
    {
        var balance = Sim.Content.Balance;
        if (PopulationRules.DecaySecondsLeft(Sim, b) is { } decay)
            _sb.Append("[color=#f0907a][b]Empty house[/b] decays in about ").Append(Fmt(decay)).Append(" s[/color]\n");
        if (PopulationRules.IsEmigrating(Sim, r) && r.Residents > 0)
            _sb.Append("[color=#f0907a][b]Residents are leaving![/b] Raise happiness above ").Append(balance.EmigrationHappinessThreshold).Append("[/color]\n");
        else if (r.UnhappyTicks > 0 && r.PlagueTicks <= 0)
        {
            var left = Math.Max(0, balance.EmigrationDelaySeconds - SimTime.TicksToSeconds(r.UnhappyTicks));
            _sb.Append("[color=#f0c070]Unhappy: residents leave in about ").Append(Fmt(left)).Append(" s[/color]\n");
        }
    }

    private void AppendResidence(BuildingState b, ResidenceState r)
    {
        var tier = Sim.Content.FindTier(r.TierId);
        _sb.Append(tier?.Name ?? r.TierId).Append(": [b]").Append(r.Residents).Append('/').Append(r.MaxResidents).Append("[/b] residents\n");
        AppendPlague(b, r);
        var hc = r.Happiness >= (tier?.MinHappinessForGrowth ?? 50) ? "#a8e08a" : "#f0c070";
        _sb.Append("Happiness: [color=").Append(hc).Append(']').Append(r.Happiness).Append("[/color]/100\n");
        AppendEmigration(b, r);
        if (tier is not null)
        {
            // DD-033: goods reach a house only through a Marketplace in range (Trading Post and storage only store).
            if (b.Construction == ConstructionState.Completed && tier.Needs.Any(n => n.Kind == NeedKind.Good)
                && !PopulationRules.IsGoodsSupplied(Sim, b))
                _sb.Append("[color=#f0907a]No Marketplace in range: goods cannot reach this house[/color]\n");
            _sb.Append("Needs:\n");
            foreach (var need in tier.Needs)
            {
                var sat = r.NeedSatisfaction.TryGetValue(need.Target, out var v) ? v : 0;
                var met = sat >= Sim.Content.Balance.NeedMetThreshold;
                _sb.Append("  [color=").Append(met ? "#a8e08a" : "#f0907a").Append(']').Append(met ? "+ " : "- ")
                    .Append(NeedName(need)).Append(' ').Append((sat * 100).ToString("0")).Append("%[/color]");
                if (need.RequiredForUpgrade && !need.RequiredForGrowth) _sb.Append(" [color=#bfae8f](for upgrade)[/color]");
                _sb.Append('\n');
            }
            AppendDowngradeWarning(b, r, tier);
            Sim.State.Players.TryGetValue(b.OwnerId, out var owner);
            var rate = owner is not null && owner.TaxRates.TryGetValue(tier.Id, out var p) ? p : Sim.Content.Balance.TaxRate.DefaultPercent;
            _sb.Append("Tax: ").Append(rate).Append("%  = ").Append(Fmt(r.Residents * tier.TaxPerResidentPerMinute * rate / 100.0)).Append(" coins/min\n");
            if (tier.Upgrade is { } up && tier.UpgradeToTierId is { } next)
            {
                _sb.Append("Upgrade to ").Append(Sim.Content.FindTier(next)?.Name ?? next).Append(": ").Append(GameText.Cost(Sim, up.Cost))
                    .Append(", ").Append(up.MinResidents).Append(" residents, happiness ").Append(up.MinHappiness).Append('\n');
                var blockers = PopulationRules.GetUpgradeBlockers(Sim, b);
                if (blockers == UpgradeBlockers.None) _sb.Append("[color=#a8e08a]Ready to upgrade[/color]\n");
                else _sb.Append("[color=#f0c070]Missing: ").Append(string.Join(", ", GameText.UpgradeBlockers(blockers))).Append("[/color]\n");
            }
        }
    }

    // DD-047: entry requirements (upgrade needs of the previous tier) unmet → the house drops a tier after the
    // tier's tolerance. Shows which needs are missing and roughly how long until the downgrade interval.
    private void AppendDowngradeWarning(BuildingState b, ResidenceState r, PopulationTierDefinition tier)
    {
        if (r.UnmetEntryTicks <= 0 || PopulationRules.PreviousTier(Sim, tier.Id) is not { } previous) return;
        var threshold = Sim.Content.Balance.NeedMetThreshold;
        var missing = new List<string>();
        foreach (var need in previous.Needs)
        {
            if (!need.RequiredForUpgrade) continue;
            bool met;
            if (need.Kind == NeedKind.Service)
                met = r.NeedSatisfaction.TryGetValue(need.Target, out var v) ? v >= threshold : PopulationRules.IsCovered(Sim, b, need.Target);
            else if (r.NeedSatisfaction.TryGetValue(need.Target, out var sat)) met = sat >= threshold;
            else if (!need.IsEitherOr) met = true; // good the current tier does not consume (DD-046)
            else
            {
                var tracked = need.Targets.Where(t => r.NeedSatisfaction.ContainsKey(t)).ToList();
                met = tracked.Count == 0 || tracked.Any(t => r.NeedSatisfaction[t] >= threshold);
            }
            if (!met) missing.Add(NeedName(need));
        }
        var interval = Math.Max(1, SimTime.SecondsToTicks(Sim.Content.Balance.PopulationIntervalSeconds));
        var tolerance = SimTime.SecondsToTicks(tier.DowngradeToleranceSeconds);
        var downAt = (tolerance / interval + 1) * interval; // first interval check where the timer exceeds the tolerance
        var seconds = Math.Max(0, downAt - r.UnmetEntryTicks) / SimConstants.TicksPerSecond;
        _sb.Append("[color=#f0907a]Missing ")
            .Append(missing.Count > 0 ? string.Join(", ", missing) : "entry needs")
            .Append(" - house drops to ").Append(previous.Name).Append(" in ~").Append(seconds).Append(" s[/color]\n");
    }

    // DD-034: tier, base storage and what the next tier needs.
    private void AppendTradingPostTier(SettlementState s)
    {
        var current = TradingPostRules.CurrentTier(Sim.Content, s);
        _sb.Append("[b]").Append(current.Name).Append("[/b]  (base storage ").Append(current.StorageCapacity).Append(" per good)\n");
        if (TradingPostRules.NextTier(Sim.Content, s) is not { } next)
        {
            _sb.Append("[color=#bfae8f]Highest tier reached[/color]\n");
            return;
        }
        _sb.Append("Next: ").Append(next.Name).Append(" (base ").Append(next.StorageCapacity).Append("): ")
            .Append(GameText.Cost(Sim, next.UpgradeCost ?? CostDefinition.Free)).Append('\n');
        if (next.Unlock is { } u)
        {
            var have = ConstructionRules.PlayerResidentsAtOrAbove(Sim, s.OwnerId, u.TierId);
            var met = have >= u.MinResidents;
            _sb.Append("  [color=").Append(met ? "#a8e08a" : "#f0c070").Append("]Needs ").Append(u.MinResidents).Append(' ')
                .Append(Sim.Content.FindTier(u.TierId)?.Name ?? u.TierId).Append(" on all islands (have ").Append(have).Append(")[/color]\n");
        }
        if (s.OwnerId == Player)
        {
            var check = TradingPostRules.CheckUpgrade(Sim, Player, s);
            if (check.Success) _sb.Append("[color=#a8e08a]Ready to upgrade[/color]\n");
            else if (check.Reason != Simulation.Commands.CommandRejectReason.NotUnlocked)
                _sb.Append("[color=#f0c070]").Append(GameText.Reason(check.Reason)).Append("[/color]\n");
        }
    }

    private string NeedName(NeedDefinition need)
    {
        // DD-040 either-or need (e.g. spices or tobacco products): any alternative satisfies it.
        if (need.Kind == NeedKind.Good && need.IsEitherOr)
            return string.Join(" or ", need.Targets.Select(t => GameText.ResourceName(Sim, t)));
        if (need.Kind == NeedKind.Good) return GameText.ResourceName(Sim, need.Target);
        return ServiceName(need.Target);
    }

    private string ServiceName(string serviceId)
    {
        foreach (var d in Sim.Content.Buildings)
            if (d.ServiceId == serviceId) return d.Name;
        return serviceId;
    }

    private void AppendWarehouse(SettlementState s, BuildingDefinition def)
    {
        if (def.IsSettlementCore) AppendTradingPostTier(s);
        _sb.Append("Storage capacity: ").Append(s.Capacity).Append(" per good\n");
        var col = 0;
        foreach (var g in Sim.Content.Goods)
        {
            _sb.Append(g.Name).Append(' ').Append(s.GetAmount(g.Id));
            _sb.Append(++col % 3 == 0 ? "\n" : "    ");
        }
        if (col % 3 != 0) _sb.Append('\n');
        if (def.CartCount > 0) _sb.Append("Carts: ").Append(def.CartCount).Append('\n');
        if (def.IsSettlementCore)
        {
            var docked = Sim.State.Ships.Values.Count(x => x.DockedAtId == s.Id);
            _sb.Append("Ships docked: ").Append(docked).Append('\n');
            AppendTradeOffersSummary(s);
        }
    }

    private void AppendTradeOffersSummary(SettlementState s)
    {
        if (s.OwnerId == Player)
        {
            var slots = TradeOfferRules.Slots(Sim.Content, s);
            _sb.Append("Trade offers: ").Append(s.TradeOffers.Count).Append('/').Append(slots).Append(" active\n");
            return;
        }
        if (SimConstants.IsPirate(s.OwnerId)) return;
        if (SimConstants.IsNative(s.OwnerId))
        {
            _sb.Append("[color=#bfae8f]No trade menu: the natives barter (open the village)[/color]\n");
            return;
        }
        var canTrade = DiplomacyRules.CanTrade(Sim, Player, s.OwnerId);
        _sb.Append(canTrade
            ? "[color=#a8e08a]Trade agreement active[/color]\n"
            : "[color=#f0c070]No trade agreement — propose one in Diplomacy (D)[/color]\n");
        if (s.TradeOffers.Count == 0)
        {
            _sb.Append("[color=#bfae8f]No trade offers at this Trading Post[/color]\n");
            return;
        }
        _sb.Append("[b]Trade offers:[/b]\n");
        foreach (var o in s.TradeOffers)
        {
            var dir = o.Mode == TradeOfferMode.Sell ? "Sells" : "Buys";
            var color = o.Mode == TradeOfferMode.Sell ? "#a8e08a" : "#9fd0ff";
            var room = TradeOfferRules.OfferRoom(s, o);
            _sb.Append("  [color=").Append(color).Append(']').Append(dir).Append("[/color] ")
                .Append(GameText.ResourceName(Sim, o.Resource)).Append(' ')
                .Append(o.Price).Append("c  (").Append(room).Append(" t avail.)\n");
        }
    }

    // ---------------------------------------------------------------- shipyard / trading post rows

    private void RefreshExtra(BuildingState b, BuildingDefinition def, bool own)
    {
        _sb.Clear();
        _sb.Append(b.Id).Append(':').Append(b.DefId).Append(':').Append(own).Append(':').Append(b.Construction).Append(':').Append(b.IsRuin);
        if (b.Shipyard is { } yard) foreach (var o in yard.Queue) _sb.Append(',').Append(o.OrderId);
        if (b.Training is { } training) foreach (var o in training) _sb.Append(';').Append(o.UnitDefId).Append(o.Remaining);
        var key = _sb.ToString();
        if (key != _extraKey)
        {
            _extraKey = key;
            ClearChildren(_extra);
            if (own && !b.IsRuin && b.Construction == ConstructionState.Completed) BuildExtra(b, def);
        }
        // Live queue progress labels.
        if (b.Shipyard is { } y)
        {
            var i = 0;
            foreach (var child in _extra.GetChildren())
            {
                if (child is not HBoxContainer row || row.GetMeta("order", -1).AsInt32() < 0) continue;
                if (i >= y.Queue.Count) break;
                var o = y.Queue[i++];
                var pct = o.TotalTicks <= 0 ? 0 : 1.0 - (double)o.TicksRemaining / o.TotalTicks;
                var what = o.Kind == ShipyardOrderKind.Repair
                    ? $"Repair {(Sim.State.Ships.TryGetValue(o.ShipId, out var rs) ? rs.Name : "ship")}"
                    : Sim.Content.FindShip(o.ShipDefId)?.Name ?? o.ShipDefId;
                ((Label)row.GetChild(0)).Text = $"{what}  {(i == 1 ? pct.ToString("P0") : "queued")}";
            }
            if (_fleetLabel is not null && IsInstanceValid(_fleetLabel))
                _fleetLabel.Text = $"Ships {FleetRules.FleetCount(Sim, Player)}/{FleetRules.FleetLimit(Sim, Player)} (incl. orders; harbour offices raise the limit)";
        }
        if (own && def.TrainsUnits && b.Construction == ConstructionState.Completed && !b.IsRuin) RefreshTraining(b, def);
    }

    // ---------------------------------------------------------------- DD-071 castle training

    private Label? _weaponsLabel, _unitCountLabel;

    private void BuildTraining(BuildingState b, BuildingDefinition def)
    {
        _extra.AddChild(Heading("Training"));
        _unitCountLabel = Small("", Palette.UiTextDim);
        _extra.AddChild(_unitCountLabel);
        _weaponsLabel = Small("", Palette.UiTextDim);
        _extra.AddChild(_weaponsLabel);
        foreach (var unit in Sim.Content.Units)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 4);
            row.SetMeta("unit", unit.Id);
            var label = Small($"{unit.Name}  {GameText.Cost(Sim, unit.Cost)}");
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.ClipText = true;
            label.CustomMinimumSize = new Vector2(150, 0);
            row.AddChild(label);
            var id = unit.Id;
            row.AddChild(SmallButton("+1", () => Actions.TrainUnits(b.Id, id, 1)));
            if (def.UnitsPerOrder > 1)
            {
                var n = def.UnitsPerOrder;
                row.AddChild(SmallButton($"+{n}", () => Actions.TrainUnits(b.Id, id, n)));
            }
            _extra.AddChild(row);
        }
        var mil = Sim.Content.Military;
        _extra.AddChild(Small($"Queue ({b.Training?.Count ?? 0}/{mil.TrainingQueueMax})", Palette.UiTextDim));
        if (b.Training is not { } training) return;
        for (var i = 0; i < training.Count; i++)
        {
            var row = new HBoxContainer();
            row.SetMeta("train", i);
            var label = Small();
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(label);
            var bar = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.001, ShowPercentage = false, CustomMinimumSize = new Vector2(70, 10), SizeFlagsVertical = SizeFlags.ShrinkCenter };
            bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.85f, 0.7f, 0.35f) });
            bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0.1f, 0.07f, 0.05f, 0.9f) });
            row.AddChild(bar);
            var index = i;
            row.AddChild(SmallButton("Cancel", () => Actions.CancelTraining(b.Id, index), "Cancel this order: coins and weapons of the units not yet trained are refunded"));
            _extra.AddChild(row);
        }
    }

    private void RefreshTraining(BuildingState b, BuildingDefinition def)
    {
        var mil = Sim.Content.Military;
        if (_unitCountLabel is not null && IsInstanceValid(_unitCountLabel))
            _unitCountLabel.Text = $"Units {UnitRules.CountUnitsWithTraining(Sim.State, Player)}/{mil.MaxUnitsPerPlayer} (incl. training)";
        Sim.State.Settlements.TryGetValue(b.SettlementId, out var settlement);
        if (_weaponsLabel is not null && IsInstanceValid(_weaponsLabel))
        {
            _sb.Clear();
            _sb.Append("In storage: ");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var unit in Sim.Content.Units)
            foreach (var g in unit.Cost.Goods)
            {
                if (!seen.Add(g.Resource)) continue;
                if (seen.Count > 1) _sb.Append(", ");
                _sb.Append(GameText.ResourceName(Sim, g.Resource)).Append(' ').Append(settlement?.GetAmount(g.Resource) ?? 0);
            }
            _weaponsLabel.Text = _sb.ToString();
        }
        var orderIndex = 0;
        foreach (var child in _extra.GetChildren())
        {
            if (child is not HBoxContainer row) continue;
            if (row.HasMeta("unit") && Sim.Content.FindUnit(row.GetMeta("unit").AsString()) is { } unit)
            {
                var unlocked = UnitRules.IsUnlocked(Sim, Player, unit);
                var label = (Label)row.GetChild(0);
                label.Modulate = unlocked ? Colors.White : new Color(1, 1, 1, 0.55f);
                var tip = UnitTooltip(unit);
                label.TooltipText = tip;
                label.MouseFilter = MouseFilterEnum.Stop;
                for (var i = 1; i < row.GetChildCount(); i++)
                {
                    var button = (Button)row.GetChild(i);
                    var count = i == 1 ? 1 : def.UnitsPerOrder;
                    var check = new TrainUnitsCommand(b.Id, unit.Id, count).Validate(Sim, Player);
                    button.Disabled = !check.Success;
                    button.TooltipText = check.Success
                        ? $"Train {count} {unit.Name} ({Fmt(def.TrainSecondsPerUnit * count)} s)\n{tip}"
                        : $"Train {count}: {GameText.Rejection(check.Reason, check.Detail)}\n{tip}";
                }
            }
            else if (row.HasMeta("train") && b.Training is { } training && orderIndex < training.Count)
            {
                var o = training[orderIndex];
                var name = Sim.Content.FindUnit(o.UnitDefId)?.Name ?? o.UnitDefId;
                var head = orderIndex == 0;
                var pct = head && o.TicksPerUnit > 0 ? 1.0 - (double)o.TicksRemaining / o.TicksPerUnit : 0;
                ((Label)row.GetChild(0)).Text = head
                    ? $"{o.Remaining}x {name}  {(o.TicksRemaining == 0 ? "waiting for free ground" : pct.ToString("P0"))}"
                    : $"{o.Remaining}x {name}  queued";
                ((ProgressBar)row.GetChild(1)).Value = pct;
                orderIndex++;
            }
        }
    }

    private string UnitTooltip(UnitDefinition unit)
    {
        var sb = new StringBuilder();
        sb.Append(unit.Name).Append(": health ").Append(unit.MaxHealth).Append(", damage ").Append(unit.Damage)
            .Append(" every ").Append(Fmt(unit.CooldownSeconds)).Append(" s, range ").Append(Fmt(unit.Range))
            .Append(", speed ").Append(Fmt(unit.Speed));
        sb.Append("\nCost: ").Append(GameText.Cost(Sim, unit.Cost)).Append(" (weapons from this island's storage)");
        sb.Append("\nUpkeep: ").Append(Fmt(unit.UpkeepPerMinute)).Append(" coins/min, ").Append(unit.TransportSlots).Append(" ship slot(s)");
        foreach (var (target, m) in unit.VsUnitType)
            if (m > 1) sb.Append("\nStrong against ").Append(Sim.Content.FindUnit(target)?.Name ?? target).Append(" (x").Append(m.ToString("0.##")).Append(')');
        if (unit.VsBuilding > 1) sb.Append("\nStrong against buildings (x").Append(unit.VsBuilding.ToString("0.##")).Append(')');
        if (unit.CanAttackShips) sb.Append("\nCan fire at ships");
        if (unit.Unlock is { } u)
        {
            var have = ConstructionRules.PlayerResidentsAtOrAbove(Sim, Player, u.TierId);
            var tier = Sim.Content.FindTier(u.TierId)?.Name ?? u.TierId;
            sb.Append(have >= u.MinResidents ? "\nUnlocked" : $"\nLOCKED: needs {u.MinResidents} {tier} residents across all islands (you have {have})");
        }
        return sb.ToString();
    }

    private void BuildExtra(BuildingState b, BuildingDefinition def)
    {
        if (def.TrainsUnits) BuildTraining(b, def);
        if (b.Shipyard is { } yard)
        {
            _extra.AddChild(Heading("Shipyard"));
            _fleetLabel = Small("", Palette.UiTextDim);
            _extra.AddChild(_fleetLabel);
            foreach (var shipId in def.BuildableShips)
            {
                var ship = Sim.Content.FindShip(shipId);
                if (ship is null) continue;
                var id = shipId;
                var seconds = ship.BuildTimeSeconds * FleetRules.BuildTimeFactor(def, id);
                _extra.AddChild(SmallButton($"Build {ship.Name}  ({GameText.Cost(Sim, ship.BuildCost)})", () => Actions.BuildShip(b.Id, id),
                    $"{ship.Name}: {ship.CargoSlots} cargo slots x {ship.SlotCapacity}, top speed {Fmt(ship.MaxSpeed)}, upkeep {Fmt(ship.UpkeepPerMinute)} coins/min, {Fmt(seconds)} s"));
            }
            _extra.AddChild(Small($"Queue ({yard.Queue.Count}/{Sim.Content.Balance.ShipyardMaxQueue})", Palette.UiTextDim));
            foreach (var order in yard.Queue)
            {
                var row = new HBoxContainer();
                row.SetMeta("order", order.OrderId);
                var label = Small();
                label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                row.AddChild(label);
                var orderId = order.OrderId;
                row.AddChild(SmallButton("Cancel", () => Actions.CancelShipBuild(b.Id, orderId), "Cancel and refund"));
                _extra.AddChild(row);
            }
        }
        if (def.IsSettlementCore)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 4);
            row.AddChild(SmallButton("Trade routes...", () => OpenRoutes?.Invoke(), "Open the trade route editor"));
            var settlementId = b.SettlementId;
            row.AddChild(SmallButton("Trade menu...", () => OpenTradeMenu?.Invoke(settlementId), "Goods this island buys from or sells to ships of other players"));
            _extra.AddChild(row);
        }
    }
}
