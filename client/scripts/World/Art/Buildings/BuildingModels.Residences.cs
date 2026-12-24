using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Residences, one step richer and taller per tier like in Anno 1602 (DD-120): log hut under thatch → half-timbered house under
/// shingles → stone and brick house under red tiles → tall merchant house with a shaped gable → white palace under slate and copper.
/// Wall and roof tell the tier, the five looks of a tier only differ in shape.</summary>
public static partial class BuildingModels
{
    /// <summary>House shapes per tier (DD-120).</summary>
    private const int ResidenceLooks = 5;

    private static void RegisterResidences()
    {
        Add("building_pioneer_residence", PioneerResidence, ResidenceLooks);
        Add("building_settler_residence", SettlerResidence, ResidenceLooks);
        Add("building_citizen_residence", CitizenResidence, ResidenceLooks);
        Add("building_merchant_residence", MerchantResidence, ResidenceLooks);
        Add("building_aristocrat_residence", AristocratResidence, ResidenceLooks);
    }

    /// <summary>Draws the house shape of the kit's variant.</summary>
    private static void Look(BuildingKit b, params Action<BuildingKit>[] shapes) => shapes[b.Variant % shapes.Length](b);
}
