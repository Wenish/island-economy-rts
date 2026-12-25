using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

public sealed partial class ShipKit
{
    /// <summary>How calmly the ship moves, 1 = small trader.</summary>
    public float Weight { get; init; } = 1f;
    public bool Pirate { get; init; }

    /// <summary>Spar over the bow with its knee and lashing.</summary>
    public void Bowsprit(float x, Vector3 tip, float radius)
    {
        var root = Main.Deck(x) with { Z = 0 } + new Vector3(0, 0.03f, 0);
        Spar(root, tip, radius, radius * 0.65f, S.Wood);
        if (Rigged) M.Lump(tip, Vector3.One * radius, S.Gilt, 0, 0f);
        var bow = Hull.Side(Hull.Bow, 1f) with { Z = 0 };
        Line(root.Lerp(tip, 0.80f), Hull.Side(Hull.Bow, 0.42f) with { Z = 0 } + new Vector3(0.02f, 0, 0));
        // Knee: the curved bracket below the spar.
        var under = root.Lerp(tip, Mathf.Clamp((bow.X + 0.16f - root.X) / (tip.X - root.X), 0.1f, 0.7f));
        B.Strut(Hull.Side(Hull.Bow, 0.62f) with { Z = 0 }, under - new Vector3(0, radius, 0), radius * 1.5f, S.Gilt);
    }

    /// <summary>Gilded lion below the bowsprit, looking ahead: wreath of a mane, a light face with muzzle and ears, chest and paws.</summary>
    public void LionHead(Vector3 at, float size)
    {
        var (gold, mane) = (S.Gilt.Lightened(0.16f), S.Gilt.Darkened(0.22f));
        Vector3 P(float x, float y, float z = 0) => at + new Vector3(x, y, z) * size;
        B.Strut(Hull.Side(Hull.Bow, 0.74f) with { Z = 0 } - new Vector3(0.10f, 0, 0), P(-0.02f, -0.06f), 0.13f * size, S.Gilt);
        // Mane: locks around the face.
        for (var i = 0; i < 9; i++)
        {
            var a = Mathf.Tau * i / 9f;
            M.Lump(P(0.005f, 0.05f + Mathf.Cos(a) * 0.095f, Mathf.Sin(a) * 0.095f), new Vector3(0.050f, 0.046f, 0.046f) * size, i % 2 == 0 ? mane : mane.Lightened(0.08f), 0, 0f);
        }
        M.Lump(P(0.045f, 0.055f), new Vector3(0.075f, 0.085f, 0.082f) * size, gold, 1, 0f);
        M.Lump(P(0.115f, 0.030f), new Vector3(0.048f, 0.036f, 0.046f) * size, gold.Lightened(0.12f), 0, 0f);
        M.Lump(P(0.155f, 0.045f), Vector3.One * 0.016f * size, S.WoodDark.On(Surface.Plain), 0, 0f);
        foreach (var s in Sides)
        {
            M.Lump(P(0.030f, 0.140f, s * 0.062f), Vector3.One * 0.028f * size, gold, 0, 0f);
            M.Lump(P(0.098f, 0.085f, s * 0.036f), Vector3.One * 0.014f * size, S.WoodDark.On(Surface.Plain), 0, 0f);
            B.Strut(P(-0.06f, -0.09f, s * 0.050f), P(0.10f, -0.07f, s * 0.060f), 0.046f * size, gold);
        }
    }

    /// <summary>Small flag at the stern in the owner's colour. On pirates it is the only sign of the crew.</summary>
    public void CrewFlag(Vector3 foot, float pole, float size = 1f)
    {
        if (!Rigged) return;
        var top = foot + new Vector3(-0.05f, pole, 0);
        Spar(foot, top, 0.014f, 0.012f, S.WoodDark, 4);
        A.Flag(top - new Vector3(0, 0.17f * size, 0), top, new Vector3(-0.30f, 0, 0.06f) * size, S.Cloth, 0f, 5);
    }

    /// <summary>A pair of cargo places at both sides of the deck.</summary>
    public void CargoRow(float x, float side, CargoKind port, CargoKind starboard, float size = 1f)
    {
        var y = Main.Deck(x).Y;
        Cargo.Add(new CargoPlace(new Vector3(x, y, side), starboard, size, 0.2f));
        Cargo.Add(new CargoPlace(new Vector3(x + 0.02f, y, -side), port, size, -0.3f));
    }

    /// <summary>Places for soldiers in ranks across the deck, filled from the middle.</summary>
    public void TroopBlock(float from, float to, int ranks, int files, float gap)
    {
        var places = new List<Vector3>();
        for (var r = 0; r < ranks; r++)
            for (var f = 0; f < files; f++)
            {
                var x = Mathf.Lerp(from, to, ranks == 1 ? 0.5f : r / (ranks - 1f)) + (f % 2) * 0.05f;
                places.Add(new Vector3(x, Main.Deck(x).Y, (f - (files - 1) / 2f) * gap));
            }
        var mid = new Vector3((from + to) / 2f, 0, 0);
        Troops.AddRange(places.OrderBy(p => new Vector2(p.X - mid.X, p.Z).Length()));
    }
}
