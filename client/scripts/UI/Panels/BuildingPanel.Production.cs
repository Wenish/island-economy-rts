using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI.Panels;

// S01: production buildings. Status pill + efficiency, production flow with stock and cycle progress, suppliers in
// reach with their state (hover highlights them on the map), facts. The primary targets the blocker.
public sealed partial class BuildingPanel
{
    private void GeneralSection()
    {
        if (_def.Recipe is not null) ProductionSection();
        else if (_def.ServiceId is not null || _def.ExtraServiceIds.Count > 0) ServiceStatus();
        if (_def.IsWarehouse && _settlement is not null) StorageSection(_settlement, showTabs: false);
        if (_b.Shipyard is not null) ShipyardSection();
        if (_def.TrainsUnits) TrainingSection();
        MilitarySection();
    }

    // ---------------------------------------------------------------- status

    private (string Word, Tone Tone, TooltipSpec? Tip) StatusWord()
    {
        var b = _b;
        if (FireRules.IsBurning(b)) return ("Burning", Tone.Danger, new TooltipSpec("Burning", "Nothing is produced while it burns. A fire station in range sends its cart."));
        if (!b.Enabled) return ("Paused", Tone.Neutral, new TooltipSpec("Paused", "You paused this building. Part of the upkeep is saved."));
        switch (b.Status)
        {
            case ProductionStatus.Producing: return ("Producing", Tone.Success, null);
            case ProductionStatus.MissingInput:
                var missing = MissingInput();
                return (missing is null ? "Waiting for input" : "Waiting for " + Res(missing), Tone.Warning,
                    new TooltipSpec("Waiting for input", "The carrier has nothing to bring. Each cycle needs its full input."));
            case ProductionStatus.OutputFull: return ("Output full", Tone.Warning, new TooltipSpec("Output full", "Carts did not collect the goods yet, so production stopped."));
            case ProductionStatus.NoRoad: return ("No road", Tone.Danger, new TooltipSpec("No road", "Carts need a road from here to a Trading Post or Marketplace."));
            case ProductionStatus.MissingFertility: return ("Missing fertility", Tone.Danger, new TooltipSpec("Missing fertility", "This plant does not grow on this island."));
            case ProductionStatus.MissingResource: return ("No resource", Tone.Danger, ResourceTip());
            case ProductionStatus.Depleted: return ("Ore exhausted", Tone.Danger, new TooltipSpec("Ore exhausted", "The mountain has no ore left. A deeper mine can keep digging."));
            case ProductionStatus.NoWorkers: return ("No workers", Tone.Danger, null);
            case ProductionStatus.Disabled: return ("Paused", Tone.Neutral, null);
            default: return ("Idle", Tone.Neutral, null);
        }
    }

    private TooltipSpec ResourceTip()
    {
        if (_def.Harvest is { } h)
            return new TooltipSpec("No resource", h.Target == HarvestTarget.Tree ? "No grown trees in range." : "No ripe fields in range.");
        if (_def.QuarryRange > 0) return new TooltipSpec("No resource", "No free quarry workplace within walking range.");
        return new TooltipSpec("No resource", "The natural resource this building needs is missing in range.");
    }

    /// <summary>First input with less stock than one cycle needs.</summary>
    private string? MissingInput()
    {
        if (_def.Recipe is not { } recipe) return null;
        foreach (var i in recipe.Inputs)
            if (ProductionRules.Amount(_b.InputStorage, i.Resource) < i.Amount) return i.Resource;
        return recipe.Inputs.Count > 0 ? recipe.Inputs[0].Resource : null;
    }

    private void ProductionSection()
    {
        var recipe = _def.Recipe!;
        var (word, tone, tip) = StatusWord();
        var util = _b.Utilization;
        Rows.Take("status", () => new StatusLine()).Set(word, tone, $"Efficiency {util * 100:0} %", Sel.ShareColor(util), tip,
            new TooltipSpec("Efficiency", "Share of the recent production cycles in which this building was working." + EfficiencyHint(),
                "Green from 85 %, amber from 50 %, red below."));
        Log($"Status: {word}");
        Log($"Efficiency: {util * 100:0}%");
        if (FireRules.IsBurning(_b)) FireNotes();
        FlowCard(recipe);
        if (_own) ProductionDetails(recipe);
        Blockers(recipe);
    }

    private string EfficiencyHint() => _b.Status switch
    {
        ProductionStatus.MissingInput => "\n\nFix the supply first, then think about a second building.",
        ProductionStatus.OutputFull => "\n\nThe goods are not collected fast enough.",
        _ when _b.Efficiency < 0.99 => $"\n\nThe site gives {_b.Efficiency * 100:0} % yield, so each cycle takes longer.",
        _ => "",
    };

    private void FlowCard(RecipeDefinition recipe)
    {
        var card = Rows.Take("flow:" + string.Join(",", recipe.Inputs.Select(i => i.Resource)) + ">" + string.Join(",", recipe.Outputs.Select(o => o.Resource)),
            () => new FlowCard(recipe, Res));
        var cycle = SimTime.TicksToSeconds(ProductionRules.CycleTicks(_def, _b));
        var progress = ProductionRules.Progress(Sim, _b);
        for (var i = 0; i < recipe.Inputs.Count; i++)
        {
            var input = recipe.Inputs[i];
            var have = ProductionRules.Amount(_b.InputStorage, input.Resource);
            card.SetInput(i, $"{have} / {_def.InputCapacity} in stock", have < input.Amount ? UiTokens.Warning : UiTokens.Text2);
            Log($"In: {Res(input.Resource)} {have}/{_def.InputCapacity}");
        }
        for (var i = 0; i < recipe.Outputs.Count; i++)
        {
            var output = recipe.Outputs[i];
            var have = ProductionRules.Amount(_b.OutputStorage, output.Resource);
            card.SetOutput(i, $"{have} / {_def.OutputCapacity} ready", have >= _def.OutputCapacity ? UiTokens.Warning : UiTokens.Text2);
            Log($"Out: {Res(output.Resource)} {have}/{_def.OutputCapacity}");
        }
        var ins = string.Join(" and ", recipe.Inputs.Select(i => $"{i.Amount} {Res(i.Resource)}"));
        var outs = string.Join(" and ", recipe.Outputs.Select(o => $"{o.Amount} {Res(o.Resource)}"));
        var formula = ins.Length > 0 ? $"{ins} make {outs} every {Fmt(cycle)} s" : $"{outs} every {Fmt(cycle)} s";
        var producing = _b.Status == ProductionStatus.Producing && _b.Enabled;
        card.SetCycle(formula, producing ? $"{Math.Max(0, cycle * (1 - progress)):0} s" : "", (float)progress);
        Log($"Cycle: {Fmt(cycle)} s");
    }

    private void ProductionDetails(RecipeDefinition recipe)
    {
        if (_def.FetchRadius > 0 && recipe.Inputs.Count > 0) Suppliers(recipe);
        if (_def.Harvest is { } harvest) HarvestFacts(harvest);
        if (_def.QuarryRange > 0) QuarryFacts();
        if (_def.QuarrySlots > 0) QuarrySiteFacts();
        if (_def.Mining is not null) MineFacts();
        if (_def.NaturalResource is { } nr && Sim.Content.FindNaturalResource(nr.Resource) is { } resource)
        {
            var (w, h) = Footprint.RotatedSize(_def.Footprint.Width, _def.Footprint.Height, _b.Rotation);
            var usable = Sim.Grid.CountUsableResource(resource, _b.Origin, w, h, nr.Radius, _b.Id);
            Fact("natural", resource.Name, $"{usable:0.#} of {nr.MinTiles} tiles for full yield", usable < nr.MinTiles ? UiTokens.Warning : null);
        }
        if (_def.RequiredFertility is { } f)
            Fact("fertility", "Fertility", (Sim.Content.FindFertility(f)?.Name ?? f) + (ProductionRules.HasFertility(Sim, _def, _b) ? ", grows here" : ", missing on this island"),
                ProductionRules.HasFertility(Sim, _def, _b) ? null : UiTokens.DangerText);
        if (_def.FetchRadius > 0) CarrierFacts(recipe);
        Toggles();
    }

    // ---------------------------------------------------------------- suppliers (DD-009 carrier catchment)

    private readonly record struct Supplier(BuildingState Building, BuildingDefinition Def, bool Warehouse);

    /// <summary>Producers of <paramref name="resource"/> in the carrier's square catchment, then a warehouse with stock.</summary>
    private List<Supplier> SuppliersOf(string resource)
    {
        var list = new List<Supplier>();
        Supplier? warehouse = null;
        foreach (var s in Sim.State.Buildings.Values)
        {
            if (s.Id == _b.Id || s.OwnerId != _b.OwnerId || s.SettlementId != _b.SettlementId || s.IsRuin) continue;
            if (Sim.Content.FindBuilding(s.DefId) is not { } sd || !InReach(s, sd)) continue;
            if (sd.IsWarehouse)
            {
                if (warehouse is null && _settlement is not null && ConstructionRules.Available(_settlement, resource) > 0) warehouse = new Supplier(s, sd, true);
                continue;
            }
            if (sd.Recipe is { } r && r.Outputs.Any(o => o.Resource == resource)) list.Add(new Supplier(s, sd, false));
        }
        list.Sort((a, c) => a.Building.Id.CompareTo(c.Building.Id));
        if (warehouse is { } wh) list.Add(wh);
        return list;
    }

    /// <summary>True when any tile of <paramref name="s"/> lies in the carrier catchment (same rule as the carriers).</summary>
    private bool InReach(BuildingState s, BuildingDefinition sd)
    {
        var (sw, sh) = Footprint.RotatedSize(sd.Footprint.Width, sd.Footprint.Height, s.Rotation);
        for (var y = 0; y < sh; y++)
        for (var x = 0; x < sw; x++)
            if (CarrierRules.InReach(_def, _b.Origin, _b.Rotation, s.Origin.Offset(x, y))) return true;
        return false;
    }

    /// <summary>Output per minute of a producer at its recent utilisation.</summary>
    private static double RatePerMinute(BuildingDefinition def, BuildingState b, string resource)
    {
        if (def.Recipe is not { } r || r.CycleSeconds <= 0) return 0;
        var amount = r.Outputs.Where(o => o.Resource == resource).Sum(o => o.Amount);
        return amount * 60.0 / r.CycleSeconds * Math.Max(0, b.Utilization) * Math.Max(0.05, b.Efficiency);
    }

    /// <summary>Problem of a supplier in a few words, or null while it works.</summary>
    private string? SupplierProblem(BuildingState s, BuildingDefinition sd)
    {
        if (s.Construction == ConstructionState.UnderConstruction) return "Under construction";
        if (FireRules.IsBurning(s)) return "Burning";
        if (!s.Enabled) return "Paused";
        return s.Status switch
        {
            ProductionStatus.NoRoad => sd.RequiresRoad ? $"No road to a warehouse" : "No road",
            ProductionStatus.MissingFertility => "Missing fertility",
            ProductionStatus.MissingResource => sd.Harvest?.Target == HarvestTarget.Tree ? "No grown trees" : sd.Harvest is not null ? "No ripe fields" : "No resource",
            ProductionStatus.MissingInput => "Waiting for input",
            ProductionStatus.Depleted => "Ore exhausted",
            ProductionStatus.NoWorkers => "No workers",
            _ => null,
        };
    }

    private int _blockedSupplier;
    private BuildingDefinition? _missingProducer;

    private void Suppliers(RecipeDefinition recipe)
    {
        _blockedSupplier = 0;
        _missingProducer = null;
        var cycle = Math.Max(0.1, recipe.CycleSeconds);
        var missingNow = _b.Status == ProductionStatus.MissingInput ? MissingInput() : null;
        foreach (var input in recipe.Inputs)
        {
            var key = "sup:" + input.Resource;
            var suppliers = SuppliersOf(input.Resource);
            Head(key + ":head", Res(input.Resource) + " suppliers in reach", suppliers.Count == 0 ? "None" : "", suppliers.Count == 0 ? UiTokens.DangerText : null);
            var gets = 0.0;
            var shown = 0;
            foreach (var s in suppliers)
            {
                if (shown++ >= 4) break;
                var id = s.Building.Id;
                var row = Rows.Take(key + ":" + id, () => new SupplierRow(input.Resource));
                string sub;
                Color subColor;
                var problem = s.Warehouse ? null : SupplierProblem(s.Building, s.Def);
                if (s.Warehouse)
                {
                    sub = $"{ConstructionRules.Available(_settlement!, input.Resource)} t in stock";
                    subColor = UiTokens.Text2;
                }
                else if (problem is not null)
                {
                    sub = problem;
                    subColor = UiTokens.DangerText;
                    if (_blockedSupplier == 0 && input.Resource == (missingNow ?? input.Resource)) _blockedSupplier = id;
                }
                else
                {
                    var rate = RatePerMinute(s.Def, s.Building, input.Resource);
                    gets += rate;
                    sub = $"Makes {rate:0.0} / min";
                    subColor = UiTokens.Text2;
                }
                row.Set(s.Def.Name, sub, subColor, problem is not null ? () => GoTo(id) : null);
                row.Clicked = _ => GoTo(id);
                row.Hovered = on => Selection.HoverBuildingId = on ? id : (Selection.HoverBuildingId == id ? 0 : Selection.HoverBuildingId);
                Log($"{s.Def.Name}: {sub}");
            }
            var need = input.Amount * 60.0 / cycle;
            var producersInReach = suppliers.Any(x => !x.Warehouse);
            if (suppliers.Count == 0)
            {
                // The carrier also fetches from a Marketplace or the Trading Post that has the good in stock.
                var producer = ProducerOf(input.Resource);
                if (input.Resource == (missingNow ?? input.Resource)) _missingProducer ??= producer;
                Note(key + ":none", $"No {Res(input.Resource)} source in reach. Build a {producer?.Name ?? "producer"} within {_def.FetchRadius} tiles or a Marketplace with stock.", UiTokens.DangerText);
            }
            else if (producersInReach)
            {
                var line = $"Needs {need:0.0} {Res(input.Resource)} / min for full speed, suppliers make {gets:0.0}.";
                Note(key + ":need", line, gets + 0.05 < need ? UiTokens.Text2 : UiTokens.Text3);
                if (gets + 0.05 < need && _blockedSupplier == 0 && input.Resource == (missingNow ?? "")) _missingProducer ??= ProducerOf(input.Resource);
            }
        }
    }

    // ---------------------------------------------------------------- facts per kind

    private void CarrierFacts(RecipeDefinition recipe)
    {
        Fact("catchment", "Catchment", $"{_def.FetchRadius} tiles, the carrier walks without roads");
        Fact("carrier", "Carrier", CarrierText(recipe));
    }

    private string CarrierText(RecipeDefinition recipe)
    {
        var b = _b;
        if (CarrierRules.GetCarrier(Sim, b) is { } carrier)
        {
            var resource = carrier.Resource is null ? "goods" : Res(carrier.Resource);
            var source = Sim.State.Buildings.TryGetValue(carrier.SourceId, out var s) && Sim.Content.FindBuilding(s.DefId) is { } sd ? sd.Name : "the source";
            var back = "";
            if (b.CarrierPath is { Count: > 0 } path)
            {
                var leg = CarrierRules.WalkTicks(Sim, path);
                var left = carrier.Returning ? leg - b.CarrierTicks : 2 * leg - b.CarrierTicks;
                if (left > 0) back = $", back in {Sel.Time(SimTime.TicksToSeconds(left))}";
            }
            if (!carrier.Returning) return $"Walking to {source} for {resource}{back}";
            return b.CarrierAmount > 0 ? $"Bringing {b.CarrierAmount} {resource} from {source}{back}" : $"Coming back empty from {source}{back}";
        }
        if (!b.Enabled) return "Waits while the building is paused";
        string? missingName = null;
        BuildingState? waitingAt = null;
        string? waitingFor = null;
        var anyMissing = false;
        foreach (var i in recipe.Inputs)
        {
            var missing = _def.InputCapacity - ProductionRules.Amount(b.InputStorage, i.Resource) - ProductionRules.Amount(b.IncomingReserved, i.Resource);
            if (missing <= 0) continue;
            anyMissing = true;
            if (CarrierRules.FindSource(Sim, Player, _def, b.Origin, b.Rotation, i.Resource) is not null) return "About to fetch " + Res(i.Resource);
            // A producer in reach that has nothing ready yet is not a missing source.
            if (waitingAt is null && CarrierRules.FindSource(Sim, Player, _def, b.Origin, b.Rotation, i.Resource, requireStock: false) is { } producer)
            {
                waitingAt = producer;
                waitingFor = Res(i.Resource);
                continue;
            }
            missingName ??= Res(i.Resource);
        }
        if (!anyMissing) return "At home, the input store is full";
        if (waitingAt is not null && missingName is null) return $"Waiting for {waitingFor} from the {Sim.Content.GetBuilding(waitingAt.DefId).Name}";
        return $"At home, no {missingName} to fetch";
    }

    // DD-011: forester / crop farm worker activity and plants in range.
    private void HarvestFacts(HarvestDefinition harvest)
    {
        var tree = harvest.Target == HarvestTarget.Tree;
        var plant = tree ? "Trees" : (harvest.Crop is { } c && Sim.Content.FindCrop(c) is { } crop ? Res(crop.Resource) + " fields" : "Fields");
        var all = HarvestRules.CountTargets(Sim, Player, _def, _b.Origin, _b.Rotation, readyOnly: false);
        var ready = HarvestRules.CountTargets(Sim, Player, _def, _b.Origin, _b.Rotation, readyOnly: true);
        Fact("plants", plant, $"{all} {(harvest.Radius == 1 ? "next to it" : $"in {harvest.Radius} tiles")}, {ready} {(tree ? "grown" : "ripe")}", all == 0 ? UiTokens.DangerText : null);
        string activity;
        if (HarvestRules.GetWorker(Sim, _b) is { } worker)
            activity = worker.Extracting ? (tree ? "Felling a tree" : "Harvesting")
                : worker.Returning ? (tree ? "Carrying wood back" : "Carrying the harvest back")
                : (tree ? "Walking to a tree" : "Walking to a field");
        else activity = all == 0 ? (tree ? "Plant trees nearby with Plant trees" : "Plant fields nearby with Plant fields") : "At home";
        Fact("worker", "Worker", activity);
    }

    private void QuarryFacts()
    {
        Fact("range", "Walking range", $"{_def.QuarryRange} tiles");
        string activity;
        if (QuarryRules.GetWorker(Sim, _b) is { } mason)
            activity = mason.Extracting ? "Cutting stone" : mason.Returning ? "Carrying stone back" : "Walking to the quarry";
        else if (_b.QuarryId == 0 && _b.Status == ProductionStatus.MissingResource)
            activity = QuarryRules.FindQuarry(Sim, Player, _def, _b.Origin, _b.Rotation, false) is null ? "No quarry in reach, check the path" : "Waiting for a free quarry workplace";
        else activity = "At home";
        Fact("mason", "Mason", activity);
    }

    private void QuarrySiteFacts()
    {
        Fact("slots", "Workplaces", $"{QuarryRules.Occupancy(Sim, _b)} of {_def.QuarrySlots} taken");
        Fact("entrance", "Entrance", "No road needed here");
    }

    private void MineFacts()
    {
        var mining = _def.Mining!;
        if (MineRules.MountainAt(Sim, _b.Origin) is { } mountain && mining.Deposit == DepositKind.Iron)
        {
            if (!mining.Finite) Fact("reserve", "Ore reserve", "Unlimited, deep mine");
            else
            {
                var left = MineRules.Remaining(Sim, mountain);
                Fact("reserve", "Ore reserve", $"{left} t of {MineRules.OriginalReserve(Sim, mountain)} t, shared by all mines here",
                    left > 0 ? null : UiTokens.DangerText);
            }
        }
        else if (mining.Deposit == DepositKind.Gold) Fact("reserve", "Gold reserve", "Unlimited");
        var connected = Sim.Grid.IsMineConnected(_b.Origin, _def, _b.Rotation, Player);
        Fact("pickup", "Cart pickup", connected ? "Road connected" : "Connect a road to the entrance", connected ? null : UiTokens.Warning);
        if (Sim.Map.GetIsland(_b.Origin) is { } island && Driver.IsExplored(island.Id) && MiningRules.GetWorker(Sim, _b) is { } worker)
            Fact("miner", "Miner", worker.Extracting ? "Digging in the mountain" : worker.Returning ? "Carrying the load back" : "Walking to the mountain");
        // DD-056: mine upgrade (large mine, then deep mine on an exhausted mountain).
        if (MineRules.UpgradeTarget(Sim, _b) is not { } next) return;
        var check = MineRules.CheckUpgrade(Sim, Player, _b);
        var cost = GameText.Cost(Sim, next.BuildCost);
        var spec = new OrderSpec("mine-up", "Upgrade to " + next.Name, "build", () => Actions.UpgradeMine(_b.Id),
            check.Success ? null : GameText.Rejection(check.Reason, check.Detail), new TooltipSpec(next.Name, next.Description, "Cost " + cost));
        Orders("orders-mine", [spec]);
        if (_b.Status == ProductionStatus.Depleted && check.Success) Primary("Upgrade to " + next.Name, () => Actions.UpgradeMine(_b.Id), "build");
    }

    private void Toggles()
    {
        // DD-055: cart pickup block.
        if (_def.Recipe is { Outputs.Count: > 0 })
        {
            var pickup = Rows.Take("pickup-toggle", () => new CheckBoxRow("Carts leave the goods here")
            {
                Tip = new TooltipSpec("Carts leave the goods here", "Carts do not collect from this building. Carriers of workshops nearby still fetch the goods.",
                    "Default: off."),
            });
            var id = _b.Id;
            pickup.SetChecked(_b.PickupBlocked);
            pickup.Changed = on => Actions.SetPickupBlocked(id, on);
            Log("Carts leave the goods here: " + (_b.PickupBlocked ? "on" : "off"));
        }
        if (_def.Harvest?.Target == HarvestTarget.Tree)
        {
            var plant = Rows.Take("plant-toggle", () => new CheckBoxRow("Plant trees automatically")
            {
                Tip = new TooltipSpec("Plant trees automatically", "The forester plants a free tree on an empty tile in range when no grown tree is ready.", "Default: on."),
            });
            var id = _b.Id;
            plant.SetChecked(_b.AutoPlant);
            plant.Changed = on => Actions.SetAutoPlant(id, on);
        }
    }

    // ---------------------------------------------------------------- blockers: the primary names the fix

    private void Blockers(RecipeDefinition recipe)
    {
        if (!_own) return;
        var b = _b;
        if (FireRules.IsBurning(b))
        {
            if (!FireCovered() && FireRules.FireStationDefinition(Sim.Content) is { } station)
                Primary("Build " + station.Name, () => StartBuild(station), "build", LockText(station) is { } l ? "Unlocks at " + l : null);
            return;
        }
        if (!b.Enabled)
        {
            Primary("Resume", ToggleEnabled, "play");
            return;
        }
        switch (b.Status)
        {
            case ProductionStatus.NoRoad:
                Primary("Build road", () => Tool?.SelectRoad(), "road", tip: new TooltipSpec("Build road", "Connect this building to a Trading Post or Marketplace.", null, "T"));
                break;
            case ProductionStatus.MissingInput:
                if (_blockedSupplier != 0 && Sim.State.Buildings.TryGetValue(_blockedSupplier, out var sup))
                {
                    var id = _blockedSupplier;
                    Primary("Go to " + Sim.Content.GetBuilding(sup.DefId).Name, () => GoTo(id), "goto");
                }
                else if (_missingProducer is { } producer)
                    Primary("Build " + producer.Name, () => StartBuild(producer), "build", LockText(producer) is { } l ? "Unlocks at " + l : null,
                        new TooltipSpec("Build " + producer.Name, $"Place it within {_def.FetchRadius} tiles so the carrier can fetch from it."));
                break;
            case ProductionStatus.OutputFull:
                if (b.PickupBlocked) Primary("Let carts collect", () => Actions.SetPickupBlocked(b.Id, false), "cargo");
                else if (_def.RequiresRoad && !b.IsRoadConnected) Primary("Build road", () => Tool?.SelectRoad(), "road");
                else if (_settlement is not null && recipe.Outputs.Count > 0 && ConstructionRules.FreeCapacity(_settlement, recipe.Outputs[0].Resource) <= 0)
                {
                    var tp = _settlement.TradingPostBuildingId;
                    Primary("Go to Trading Post", () => GoTo(tp), "goto", tip: new TooltipSpec("Storage full", $"The island stores no more {Res(recipe.Outputs[0].Resource)}. Sell it or build more storage."));
                }
                break;
            case ProductionStatus.MissingResource when _def.Harvest is { } harvest:
                if (harvest.Target == HarvestTarget.Tree) Primary("Plant trees", () => Tool?.SelectPlant(null), "plus");
                else if (harvest.Crop is { } crop) Primary("Plant fields", () => Tool?.SelectPlant(crop), "plus");
                break;
            case ProductionStatus.MissingFertility:
                Note("fertility-hint", "Build it on an island where this plant grows. Point at an island on the large map (M) to see its fertility.", caption: true);
                break;
        }
    }

    // ---------------------------------------------------------------- fire (DD-049)

    private bool FireCovered()
    {
        foreach (var s in Sim.State.Buildings.Values)
            if ((s.FireCartTargetId == _b.Id && !s.FireCartReturning && s.FireCartPath is not null) || FireRules.Covers(Sim, s, _b)) return true;
        return false;
    }

    private void FireNotes()
    {
        foreach (var s in Sim.State.Buildings.Values)
        {
            if (s.FireCartWorkTicks <= 0 || s.FireCartTargetId != _b.Id) continue;
            Note("fire-work", "The fire brigade is putting out the fire.", UiTokens.Success);
            return;
        }
        var left = Math.Max(0, FireRules.BurnDownTicks(Sim) - _b.FireTicks);
        Note("fire", $"On fire. Burns down in {Sel.Time(SimTime.TicksToSeconds(left))}.", UiTokens.DangerText);
        var cartComing = false;
        var covered = false;
        foreach (var s in Sim.State.Buildings.Values)
        {
            if (s.FireCartTargetId == _b.Id && !s.FireCartReturning && s.FireCartPath is not null) cartComing = true;
            else if (!covered && FireRules.Covers(Sim, s, _b)) covered = true;
        }
        Note("fire-help", cartComing ? "A fire cart is on its way." : covered ? "A fire station is in range and waits for a free cart." : "No fire station with a road connection is in range.",
            cartComing ? UiTokens.Success : covered ? UiTokens.Warning : UiTokens.DangerText);
    }
}

/// <summary>Production flow card (S01): inputs, chevron, outputs with stock lines, recipe caption with time left and a
/// 6 px brass cycle bar.</summary>
public sealed partial class FlowCard : PanelContainer
{
    private readonly List<KitLabel> _inputs = new(), _outputs = new();
    private readonly KitLabel _formula, _left;
    private readonly ThinBar _bar;

    /// <summary>Creates the card for <paramref name="recipe"/>.</summary>
    public FlowCard() : this(new RecipeDefinition { Outputs = [], CycleSeconds = 1 }, id => id) { }

    /// <summary>Creates the card for <paramref name="recipe"/>; <paramref name="name"/> resolves goods names.</summary>
    public FlowCard(RecipeDefinition recipe, Func<string, string> name)
    {
        AddThemeStyleboxOverride("panel", Sel.Card(16, 12));
        MouseFilter = MouseFilterEnum.Pass;
        var col = Ui.VBox(8);
        AddChild(col);
        var row = Ui.HBox(10);
        col.AddChild(row);
        foreach (var i in recipe.Inputs) row.AddChild(Slot(i.Resource, name(i.Resource), _inputs));
        if (recipe.Inputs.Count > 0)
        {
            var chevron = Ui.Icon("chevronRight", 20, UiTokens.Text3);
            row.AddChild(chevron);
        }
        foreach (var o in recipe.Outputs) row.AddChild(Slot(o.Resource, name(o.Resource), _outputs));
        var caption = Ui.HBox(8);
        _formula = Ui.Text("", TextStyle.Caption, UiTokens.Text3, ellipsis: true);
        _formula.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        caption.AddChild(_formula);
        _left = Sel.Label("", UiFonts.RegularTabular, 12, UiTokens.Text3);
        _left.HorizontalAlignment = HorizontalAlignment.Right;
        caption.AddChild(_left);
        col.AddChild(caption);
        _bar = new ThinBar(0, UiTokens.Brass, 6) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddChild(_bar);
    }

    private static Control Slot(string id, string name, List<KitLabel> list)
    {
        var slot = Ui.HBox(8);
        slot.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        slot.AddChild(Ui.Goods(id, 32));
        var texts = Ui.VBox(0);
        texts.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        texts.AddChild(Sel.Label(name, UiFonts.SemiBold, 14, UiTokens.Text, ellipsis: true));
        var sub = Sel.Label("", UiFonts.RegularTabular, 12, UiTokens.Text2);
        texts.AddChild(sub);
        slot.AddChild(texts);
        list.Add(sub);
        return slot;
    }

    /// <summary>Stock line of input <paramref name="index"/>.</summary>
    public void SetInput(int index, string text, Color color)
    {
        if (index >= _inputs.Count) return;
        Sel.SetText(_inputs[index], text);
        Sel.SetColor(_inputs[index], color);
    }

    /// <summary>Stock line of output <paramref name="index"/>.</summary>
    public void SetOutput(int index, string text, Color color)
    {
        if (index >= _outputs.Count) return;
        Sel.SetText(_outputs[index], text);
        Sel.SetColor(_outputs[index], color);
    }

    /// <summary>Recipe caption, time left and cycle progress.</summary>
    public void SetCycle(string formula, string left, float progress)
    {
        Sel.SetText(_formula, formula);
        Sel.SetText(_left, left);
        _bar.Value = progress;
    }
}

/// <summary>Supplier row (S01): goods icon, building name, state line, optional Go to. Hover highlights the building
/// on the map, click goes there.</summary>
public sealed partial class SupplierRow : ClickCard
{
    private readonly KitLabel _name, _sub;
    private readonly ActionButton _goTo;

    /// <summary>Creates a row.</summary>
    public SupplierRow() : this("wood") { }

    /// <summary>Creates a row for suppliers of <paramref name="resource"/>.</summary>
    public SupplierRow(string resource) : base(10, 6)
    {
        CustomMinimumSize = new Vector2(0, 44);
        var row = Ui.HBox(10);
        row.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(row);
        row.AddChild(Ui.Goods(resource, 24));
        var texts = Ui.VBox(0);
        texts.MouseFilter = MouseFilterEnum.Ignore;
        texts.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _name = Sel.Label("", UiFonts.SemiBold, 14, UiTokens.Text, ellipsis: true);
        _name.MouseFilter = MouseFilterEnum.Ignore;
        _sub = Sel.Label("", UiFonts.Regular, 12, UiTokens.Text2, ellipsis: true);
        _sub.MouseFilter = MouseFilterEnum.Ignore;
        texts.AddChild(_name);
        texts.AddChild(_sub);
        row.AddChild(texts);
        _goTo = new ActionButton("Go to", ButtonKind.Secondary, ButtonSize.Compact);
        _goTo.CustomMinimumSize = new Vector2(76, 28);
        _goTo.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _goTo.AddThemeFontSizeOverride("font_size", 13);
        row.AddChild(_goTo);
        Tip = null;
    }

    /// <summary>Updates the row; <paramref name="goTo"/> null hides the button.</summary>
    public void Set(string name, string sub, Color subColor, Action? goTo)
    {
        Sel.SetText(_name, name);
        Sel.SetText(_sub, sub);
        Sel.SetColor(_sub, subColor);
        _goTo.Visible = goTo is not null;
        _goTo.OnClick = goTo;
    }
}
