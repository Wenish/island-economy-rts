using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Guide;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using Tone = IslandEconomyRTS.Client.UI.Kit.Tone;

namespace IslandEconomyRTS.Client.Build;

/// <summary>DD-130: while the beginner guide runs, a quiet second preview in brass shows where the picked building works and
/// which road is missing. It stays in place until it is built (DD-132). Display only: it never moves the own preview and cannot be clicked.</summary>
public sealed partial class BuildTool
{
    /// <summary>Seconds until the suggestion is looked at again (coins and goods come in all the time, and the guide goes on).</summary>
    private const double SuggestRetrySeconds = 1;

    private PreviewRenderer _suggestions = null!;
    private (ToolMode Mode, string? Building, int Settlement, int Layout) _suggestKey;
    private double _suggestWait;

    /// <summary>Remembers the suggestions, null while the guide is off: then nothing is suggested.</summary>
    public GuidePlan? Suggestions { get; set; }

    /// <summary>Finds the sites, null while the guide is off.</summary>
    public GuideSites? Suggester => Suggestions?.Sites;

    /// <summary>How many of the building in hand the guide asks for, 0 for none.</summary>
    public Func<int> SuggestCount { get; set; } = () => 0;

    /// <summary>Settlement the suggestions are for.</summary>
    public Func<SettlementState?> SuggestFor { get; set; } = () => null;

    /// <summary>Where the guide wants a crop planted, nothing for other crops.</summary>
    public Func<string, IReadOnlyList<TilePos>> SuggestPlants { get; set; } = _ => [];

    /// <summary>Tiles shown right now while the field tool is active.</summary>
    public IReadOnlyList<TilePos> SuggestedPlants { get; private set; } = [];

    /// <summary>Sites shown right now, best first.</summary>
    public IReadOnlyList<SitePlan> SuggestedSites { get; private set; } = [];

    /// <summary>Road shown right now: with the road or quay tool, or with a building whose last one still needs its road.</summary>
    public GuideRoad? SuggestedRoad { get; private set; }

    private void UpdateSuggestions(double delta)
    {
        if (Suggestions is not { } plan || Mode is not (ToolMode.Building or ToolMode.FoundSettlement or ToolMode.Road or ToolMode.Quay or ToolMode.Plant))
        {
            ClearSuggestions();
            return;
        }
        var settlement = SuggestFor();
        var key = (Mode, BuildingId ?? PlantCrop, settlement?.Id ?? 0, _driver.LayoutVersion);
        _suggestWait -= delta;
        if (key == _suggestKey && _suggestWait > 0) return;
        _suggestKey = key;
        _suggestWait = SuggestRetrySeconds;
        (SuggestedSites, SuggestedRoad) = Mode switch
        {
            ToolMode.Building when settlement is not null => plan.ForBuilding(BuildingId!, settlement, SuggestCount),
            ToolMode.FoundSettlement when Sim.State.Ships.TryGetValue(ShipId, out var ship) => (plan.Sites.Founding(ship) is { } site ? [site] : [], null),
            ToolMode.Road or ToolMode.Quay when settlement is not null => ([], plan.ForRoad(settlement)),
            _ => ([], null),
        };
        SuggestedPlants = Mode == ToolMode.Plant && PlantCrop is { } crop ? SuggestPlants(crop) : [];
        _dirty = true;
        DrawSuggestions();
    }

    private void ClearSuggestions()
    {
        if (_suggestKey == default) return;
        _suggestKey = default;
        SuggestedSites = [];
        SuggestedRoad = null;
        SuggestedPlants = [];
        _suggestions.Clear();
    }

    private void DrawSuggestions()
    {
        _suggestions.Begin();
        foreach (var site in SuggestedSites)
        {
            var def = Sim.Content.GetBuilding(site.BuildingId);
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, site.Rotation);
            _suggestions.SuggestArea(site.Origin, w, h);
            foreach (var t in site.Roads.Concat(site.Quays).Concat(site.Bridges)) _suggestions.SuggestRoad(t);
            _suggestions.Ghost(BuildingMeshFactory.Get(def.VisualId, def.Footprint.Width, def.Footprint.Height),
                BuildingRenderer.BuildingTransform(_heights, def, site.Origin, site.Rotation), Materials.GhostSuggested(def.IsMountainSite));
        }
        if (SuggestedRoad is { } road)
            foreach (var t in road.Roads.Concat(road.Quays).Concat(road.Bridges)) _suggestions.SuggestRoad(t);
        foreach (var t in SuggestedPlants) _suggestions.SuggestRoad(t);
        _suggestions.End();
    }

    /// <summary>What the info card says about the site under the cursor: that it is the suggested one, how to turn the building, or that no
    /// road can ever reach it.</summary>
    private void AddSuggestionTip(BuildingDefinition def, PlacementItem item)
    {
        if (Suggester is not { } sites) return;
        if (Mode == ToolMode.Building && item.IsValid && !_check.WouldBeConnected && !_dragging)
        {
            if (Sim.State.Settlements.TryGetValue(item.SettlementId, out var settlement) && !sites.CanReach(settlement, def, item.Origin, item.Rotation))
                SetStatus("No road possible", Tone.Danger, "No road can reach this place. Build where the guide shows it.");
        }
        if (SuggestedSites.Count == 0) return;
        if (SuggestedSites.Any(s => s.Origin == item.Origin && SameSize(def, s.Rotation, item.Rotation))) Tip.Note("This is a place the guide suggests.");
        else if (Mode == ToolMode.Building && !def.IsMountainSite && !ShoreDocks.IsWaterfront(def.Id) && !SameSize(def, SuggestedSites[0].Rotation, item.Rotation))
            Tip.Note("Press R to turn it like the suggestion.");
    }

    private static bool SameSize(BuildingDefinition def, int a, int b) => def.Footprint.Width == def.Footprint.Height || (a & 1) == (b & 1);
}
