using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Farms whose animals move (<see cref="HerdRenderer"/>). Coordinates as in the models: centred on the unrotated
/// footprint, front = +Z. Keep them in step with <see cref="SheepFarm"/> and <see cref="CattleFarm"/>.</summary>
public static partial class BuildingModels
{
    /// <summary><paramref name="WayIn"/> leads from the front edge to the dark barn gate. <paramref name="Spots"/> are the
    /// animals that always stay in the yard: place, heading (0 = +Z) and how far they move from there.</summary>
    public sealed record Yard(Species Species, Vector2[] WayIn, (Vector2 At, float Yaw, float Roam)[] Spots);

    private static readonly Yard SheepYard = new(Species.Sheep,
        [new Vector2(-0.31f, 1.05f), new Vector2(-0.31f, 0.45f), new Vector2(-0.18f, -0.17f)],
        [(new Vector2(-0.68f, 0.42f), 0.6f, 0.10f), (new Vector2(0.18f, 0.58f), -0.7f, 0.08f), (new Vector2(0.68f, 0.26f), 2.4f, 0.08f)]);

    private static readonly Yard CattleYard = new(Species.Cow,
        [new Vector2(-0.48f, 1.05f), new Vector2(-0.50f, 0.20f)],
        [(new Vector2(0.42f, -0.44f), Mathf.Pi / 2f, 0f), (new Vector2(0.46f, 0.36f), -0.9f, 0.10f)]);

    public static Yard? YardOf(string visualId) => visualId switch
    {
        "building_sheep_farm" => SheepYard,
        "building_cattle_farm" => CattleYard,
        _ => null,
    };
}
