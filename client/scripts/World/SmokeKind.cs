namespace IslandEconomyRTS.Client.World;

/// <summary>What burns under a chimney. Sets amount, density and shade of the smoke (<see cref="SmokeRenderer"/>).</summary>
public enum SmokeKind
{
    /// <summary>Fireplace of a house: warm light grey.</summary>
    Hearth,
    /// <summary>Stove of a workshop that does not work with fire.</summary>
    SmallHearth,
    /// <summary>Open fire or simple stove with damp wood: blue-grey.</summary>
    WoodFire,
    /// <summary>Hot water: thin and white.</summary>
    Steam,
    /// <summary>Still or sugar kettle: creamy, half steam.</summary>
    Boiler,
    /// <summary>Baking oven: warm cream-grey.</summary>
    Oven,
    /// <summary>Smoking meat: brownish.</summary>
    Smokehouse,
    /// <summary>Drying tobacco: thin, yellowish brown.</summary>
    Tobacco,
    /// <summary>Smith's coal fire: cool grey.</summary>
    Forge,
    /// <summary>Roof vent of a hall with a furnace: a little coal smoke.</summary>
    Vent,
    /// <summary>Smelting furnace: a lot of dark soot.</summary>
    Furnace,
    /// <summary>Tar kettle: thin and dark.</summary>
    Tar,
}
