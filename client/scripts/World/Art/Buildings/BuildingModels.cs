namespace IslandEconomyRTS.Client.World;

/// <summary>Registry of all building models by visual id. One file per category registers its models with
/// <see cref="Add"/>; every model is a method that draws with a <see cref="BuildingKit"/>.</summary>
public static partial class BuildingModels
{
    private static readonly Dictionary<string, (Action<BuildingKit> Build, int Variants)> Models = new(StringComparer.Ordinal);

    static BuildingModels()
    {
        RegisterResidences();
        RegisterPublic();
        RegisterMonuments();
        RegisterProduction();
        RegisterWorkshops();
        RegisterFarms();
        RegisterHarbour();
        RegisterMilitary();
        RegisterFactions();
    }

    private static void Add(string visualId, Action<BuildingKit> build, int variants = 1) => Models.Add(visualId, (build, variants));

    public static bool Has(string visualId) => Models.ContainsKey(visualId);

    public const string WaterMillId = "building_water_mill";

    /// <summary>Number of looks of a model. The renderer picks one by position, so streets do not repeat.</summary>
    public static int Variants(string visualId) => Models.TryGetValue(visualId, out var m) ? m.Variants : 1;

    public static BuildingKit Build(string visualId, int width, int height, int variant)
    {
        var kit = new BuildingKit(width, height, variant);
        Models[visualId].Build(kit);
        return kit;
    }
}
