using System.Text.Json.Nodes;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.World;

/// <summary>DD-016 test content: the embedded content with archipelago_01 patched to carry two extra rivers
/// (legend char <c>w</c>) right next to the Quick Play Trading Post, so bridge tests have short, readable
/// coordinates. The carved rivers of the real map stay untouched (they lie further south and west).
/// <list type="bullet">
/// <item>South river: row y=47 from x=38 (next to the rock at x=37) to x=58 (former beach, shallow water at
/// x=59). It crosses the whole territory of the Trading Post at <see cref="Sites.TradingPost"/>; x=38..42 stay unclaimed.</item>
/// <item>West river: column x=47, y=31..46, between the quarry rock (45,36) and stonemason sites at x=48; it
/// flows into the south river (every river must reach the sea, ContentValidator). DD-017: its head springs at a
/// single plain rock tile patched in at (47,30) (<see cref="SpringRock"/>), since no river may start in nothing.</item>
/// </list>
/// A separate <see cref="ContentDatabase"/> keeps the shared default content (and its cached tile maps) untouched.</summary>
internal static class Rivers
{
    public const int SouthRow = 47;
    public const int SouthFromX = 38;
    public const int SouthToX = 58;
    public const int WestColumn = 47;
    public const int WestFromY = 31;
    public const int WestToY = SouthRow - 1;
    public static readonly TilePos SpringRock = new(WestColumn, WestFromY - 1);

    private static readonly Lazy<ContentDatabase> LazyContent = new(Build, LazyThreadSafetyMode.ExecutionAndPublication);

    public static ContentDatabase Content => LazyContent.Value;

    public static bool IsRiverTile(TilePos p) =>
        p.Y == SouthRow && p.X >= SouthFromX && p.X <= SouthToX
        || p.X == WestColumn && p.Y >= WestFromY && p.Y <= WestToY;

    private static ContentDatabase Build()
    {
        var files = ContentLoader.ReadEmbeddedFiles();
        var key = ContentLoader.MapPrefix + "archipelago_01.json";
        var map = JsonNode.Parse(files[key])!.AsObject();
        map["legend"]!.AsObject()["w"] = "river";
        var rows = map["rows"]!.AsArray();
        for (var y = 0; y < rows.Count; y++)
        {
            var chars = rows[y]!.GetValue<string>().ToCharArray();
            var changed = false;
            for (var x = 0; x < chars.Length; x++)
            {
                var p = new TilePos(x, y);
                if (p == SpringRock) chars[x] = 'r';
                else if (IsRiverTile(p)) chars[x] = 'w';
                else continue;
                changed = true;
            }
            if (changed) rows[y] = new string(chars);
        }
        files[key] = map.ToJsonString();
        return ContentLoader.LoadFromFiles(files);
    }

    /// <summary>Quick Play on the river map (AI paused), player 1 founded at <see cref="Sites.TradingPost"/>.</summary>
    public static GameSimulation Founded(ulong seed = 42)
    {
        var sim = GameSimulation.CreateNew(Content, MatchConfigs.QuickPlay("Tester", seed).Calm());
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        var r = sim.ExecuteNow(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation));
        Assert.True(r.Success, r.ToString());
        return sim;
    }
}
