using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>"legends" (DD-171): an island with a large wood and a meadow in the west, open sea in the east. Bigfoot stands on the meadow in
/// several moments of his walk and walks through the wood, the monster comes, swims and dives. "legends:&lt;seconds&gt;" shows both real
/// sightings at this moment. Look at 24,24 (wood), 20,49 (meadow) and 66,30 (sea) with zoom 9 to 30.</summary>
public static partial class ArtLab
{
    private static string[] LegendsMap()
    {
        const int width = 92, height = 76;
        var rows = new string[height];
        for (var y = 0; y < height; y++)
        {
            var row = new char[width];
            for (var x = 0; x < width; x++)
            {
                var (dx, dy) = ((x - 23.5) / 18.5, (y - 33.5) / 28.5);
                var far = Math.Sqrt(dx * dx + dy * dy) + 0.02 * Math.Sin(x * 0.9 + y * 0.6);
                row[x] = far > 1.16 ? '~' : far > 1.06 ? ':' : far > 0.98 ? '.' : y < 42 && far < 0.90 && Math.Sin(x * 0.55) * Math.Sin(y * 0.5) < 0.93 ? 'f' : 'g';
            }
            rows[y] = new string(row);
        }
        return rows;
    }

    public static void ShowLegends(LegendRenderer renderer)
    {
        var option = LaunchOptions.ArtLab!;
        double? moment = option.Contains(':') ? double.Parse(option[(option.IndexOf(':') + 1)..], System.Globalization.CultureInfo.InvariantCulture) : null;
        foreach (var who in Enum.GetValues<Legend>())
        {
            var s = renderer.Sightings.Find(who, 0)!;
            var at = LegendSightings.At(s, s.From + (moment ?? 8) * 20)!.Value;
            Godot.GD.Print($"ART LAB: {who} at {at.X:0.0},{at.Y:0.0} of {s.Seconds:0.0} s");
            if (moment is { } seconds) renderer.Shown.Add((s, seconds));
            else
                for (var i = 0; i < 6; i++)
                {
                    // Side by side, all coming towards the viewer.
                    double[] moments = who == Legend.Bigfoot ? [0.7, 3.0, 3.3, 3.6, s.Seconds * 0.52, 12.0] : [0.9, 1.8, 6.0, 9.0, s.Seconds - 1.6, s.Seconds - 0.8];
                    var (x, y) = who == Legend.Bigfoot ? (16.0 + i * 1.7, 51.0 - i * 1.2) : (58.0 + i % 3 * 7.0, 22.0 + i / 3 * 8.0 + i % 3 * 2.0);
                    renderer.Shown.Add((LegendSightings.Straight(s, x, y, moments[i]), moments[i]));
                }
        }
    }
}
