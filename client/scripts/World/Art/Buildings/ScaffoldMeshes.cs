using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Timber scaffolds around buildings under construction: poles, rails, plank platforms, a ladder and building
/// material in the yard. One mesh per building mesh; it hugs the house and stays inside the footprint.</summary>
public static class ScaffoldMeshes
{
    private const float Storey = 0.48f;
    private static readonly Dictionary<ArrayMesh, ArrayMesh> Cache = new();

    public static ArrayMesh Get(ArrayMesh building, int width, int height)
    {
        if (Cache.TryGetValue(building, out var mesh)) return mesh;
        var storeys = Mathf.Clamp(Mathf.FloorToInt(building.GetAabb().End.Y / Storey), 1, 4);
        var b = new BuildingKit(width, height, 0);
        var limit = new Rect2(-width / 2f + 0.09f, -height / 2f + 0.09f, width - 0.18f, height - 0.18f);
        var body = EffectMeshes.Body(building, width, height).Grow(0.10f).Intersection(limit);
        var centre = new Vector3(body.GetCenter().X, 0, body.GetCenter().Y);
        var (hx, hz) = (width / 2f - 0.09f, height / 2f - 0.09f);
        for (var i = 0; i < 4; i++)
        {
            var alongX = i % 2 == 0;
            b.On(centre, body.Size.X, body.Size.Y, (Side)i, () => Face(b, alongX ? body.Size.X : body.Size.Y, storeys, i));
        }
        b.Planks(-hx + 0.34f, hz - 0.16f, 0.46f, 3);
        for (var i = 0; i < 4; i++)
            b.M.Box(new Vector3(hx - 0.30f + 0.10f * (i % 2), 0.055f * (i / 2), hz - 0.16f), new Vector3(0.09f, 0.05f, 0.07f), S.Brick.On(Surface.Plain).Lightened(0.05f * (i % 2)));
        mesh = b.M.ToMesh(Materials.Construction);
        return Cache[building] = mesh;
    }

    /// <summary>One side: x along the wall, z = 0 is the outer plane.</summary>
    private static void Face(BuildingKit b, float span, int storeys, int side)
    {
        var bays = Mathf.Max(1, Mathf.RoundToInt(span / 0.75f));
        var top = storeys * Storey;
        for (var i = 0; i < bays; i++) // the last pole belongs to the next side
            b.M.Box(new Vector3((i / (float)bays - 0.5f) * span, -BuildingKit.Sink, 0), new Vector3(0.045f, top + BuildingKit.Sink + 0.10f + 0.05f * (i % 2), 0.045f), S.WoodLight.Darkened(0.06f * (i % 2)));
        for (var s = 1; s <= storeys; s++)
        {
            b.M.Box(new Vector3(0, s * Storey - 0.04f, 0), new Vector3(span, 0.032f, 0.032f), S.Wood);
            // Platforms on alternating sides, so the walls stay visible.
            if ((s + side) % 2 == 0) b.M.Box(new Vector3(span * 0.06f * (side - 1.5f), s * Storey, -0.07f), new Vector3(span * 0.72f, 0.028f, 0.15f), S.WoodLight);
        }
        if (side == 0)
        {
            // Ladder leaning on the front.
            foreach (var x in new[] { -0.05f, 0.05f }) b.Strut(new Vector3(span * 0.22f + x, -0.05f, 0.03f), new Vector3(span * 0.22f + x, Storey + 0.10f, -0.04f), 0.022f, S.Wood);
            for (var r = 1; r < 6; r++) b.M.Box(new Vector3(span * 0.22f, r * 0.085f, 0.03f - 0.07f * r / 6f), new Vector3(0.11f, 0.016f, 0.016f), S.Wood);
        }
        else if (side == 1) b.Strut(new Vector3(-span / 2f, 0.02f, 0), new Vector3(-span / 2f + span / bays, Storey, 0), 0.028f, S.Wood);
    }
}
