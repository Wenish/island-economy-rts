using Godot;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.Core;

/// <summary>Warm early-17th-century palette shared by world meshes and UI.</summary>
public static class Palette
{
    // Terrain
    public static readonly Color Grass = new(0.47f, 0.60f, 0.30f);
    public static readonly Color GrassDark = new(0.40f, 0.53f, 0.26f);
    public static readonly Color ForestFloor = new(0.33f, 0.45f, 0.22f);
    /// <summary>DD-057 poor soil: grass and forest floor blend towards this.</summary>
    public static readonly Color BrownSoil = new(0.55f, 0.43f, 0.26f);
    public static readonly Color Beach = World.ArtStyle.Cliff; // steep earth shore (DD-089)
    public static readonly Color Rock = new(0.55f, 0.52f, 0.48f);
    public static readonly Color SeabedShallow = new(0.70f, 0.66f, 0.48f);
    public static readonly Color SeabedDeep = new(0.20f, 0.30f, 0.33f);

    // Materials
    public static readonly Color Timber = new(0.45f, 0.30f, 0.18f);
    public static readonly Color TimberDark = new(0.32f, 0.21f, 0.13f);
    public static readonly Color Plaster = new(0.92f, 0.87f, 0.75f);
    public static readonly Color Stone = new(0.68f, 0.64f, 0.58f);
    public static readonly Color StoneDark = new(0.50f, 0.47f, 0.43f);
    public static readonly Color Thatch = new(0.78f, 0.65f, 0.36f);
    public static readonly Color RoofTile = new(0.66f, 0.29f, 0.20f);
    public static readonly Color RoofSlate = new(0.30f, 0.33f, 0.38f);
    public static readonly Color RoofBlue = new(0.30f, 0.42f, 0.55f);
    public static readonly Color Copper = new(0.72f, 0.45f, 0.25f);
    public static readonly Color Canvas = new(0.94f, 0.90f, 0.80f);
    public static readonly Color Wool = new(0.95f, 0.94f, 0.90f);
    public static readonly Color Leaf = new(0.25f, 0.45f, 0.20f);
    public static readonly Color Cane = new(0.55f, 0.70f, 0.30f);
    public static readonly Color Road = new(0.60f, 0.50f, 0.36f);
    public static readonly Color RoadEdge = new(0.48f, 0.40f, 0.29f);
    /// <summary>DD-015 Kai (quay): weathered timber planks.</summary>
    public static readonly Color Quay = new(0.47f, 0.33f, 0.20f);
    public static readonly Color QuayEdge = new(0.33f, 0.22f, 0.13f);
    /// <summary>DD-016 wooden bridge: lighter fresh planks on dark beams, so it reads distinct from the Kai.</summary>
    // DD-058 paved road (grey cobbles) and plazas (light stone).
    public static readonly Color Paved = new(0.56f, 0.55f, 0.52f);
    public static readonly Color PavedJoint = new(0.40f, 0.39f, 0.37f);
    public static readonly Color Plaza = new(0.80f, 0.76f, 0.66f);
    public static readonly Color PlazaAlt = new(0.68f, 0.64f, 0.56f);
    public static readonly Color PlazaAccent = new(0.62f, 0.42f, 0.32f);
    public static readonly Color Bridge = new(0.62f, 0.46f, 0.28f);
    /// <summary>DD-093 stone bridge of paved roads and plazas.</summary>
    public static readonly Color StoneBridge = new(0.70f, 0.67f, 0.60f);
    public static readonly Color BridgeBeam = new(0.30f, 0.20f, 0.12f);
    /// <summary>DD-016 river: muddy bank on the river tile and the stream bed seen through the water.</summary>
    public static readonly Color RiverBank = new(0.36f, 0.34f, 0.20f);
    public static readonly Color RiverBed = new(0.20f, 0.34f, 0.32f);
    public static readonly Color RiverMinimap = new(0.22f, 0.48f, 0.62f);
    public static readonly Color LakeMinimap = new(0.20f, 0.44f, 0.60f);
    /// <summary>Wet dark rock of a spring basin where a river leaves the mountain (DD-017).</summary>
    public static readonly Color SpringRock = new(0.30f, 0.30f, 0.29f);
    public static readonly Color SpringFoam = new(0.78f, 0.88f, 0.90f);

    // UI: legacy names mapped onto the Penpot design tokens (UI/Kit/UiTokens.cs). New code uses UiTokens directly.
    /// <summary>Panel ground = surface at 97 %.</summary>
    public static readonly Color UiPanel = new(UiTokens.Surface, 0.97f);
    /// <summary>Raised ground = surface2.</summary>
    public static readonly Color UiPanelLight = UiTokens.Surface2;
    /// <summary>Borders = lineStrong.</summary>
    public static readonly Color UiBorder = UiTokens.LineStrong;
    /// <summary>Main text.</summary>
    public static readonly Color UiText = UiTokens.Text;
    /// <summary>Secondary text.</summary>
    public static readonly Color UiTextDim = UiTokens.Text2;
    /// <summary>Negative values and problems (danger as text).</summary>
    public static readonly Color UiBad = UiTokens.DangerText;
    /// <summary>Positive values and met conditions.</summary>
    public static readonly Color UiGood = UiTokens.Success;

    // Placement preview
    public static readonly Color TileValid = new(0.35f, 0.90f, 0.40f, 0.55f);
    public static readonly Color TileInvalid = new(0.95f, 0.25f, 0.20f, 0.60f);
    public static readonly Color TileExisting = new(0.95f, 0.85f, 0.30f, 0.45f);
    public static readonly Color TileDemolish = new(0.95f, 0.35f, 0.15f, 0.65f);
    /// <summary>Brass of the guide, a little lighter than the pointer so the building stays readable.</summary>
    public static readonly Color GhostSuggested = new(1.0f, 0.86f, 0.5f, 0.7f);
    public static readonly Color GhostValid = new(0.55f, 1.0f, 0.60f, 0.55f);
    public static readonly Color GhostInvalid = new(1.0f, 0.45f, 0.40f, 0.55f);

    /// <summary>Parses "#RRGGBB" player colours; falls back to white.</summary>
    public static Color FromHex(string? hex)
    {
        if (string.IsNullOrEmpty(hex)) return Colors.White;
        return Color.FromString(hex, Colors.White);
    }
}
