using System.Text.Json;
using IslandEconomyRTS.Simulation.Core;
using Xunit;

namespace IslandEconomyRTS.Tests.Core;

/// <summary>The array-backed maps of the game state must behave exactly like the SortedDictionary they replaced:
/// iteration order and JSON decide checksums, saves and multiplayer sync.</summary>
public class SortedArrayMapTests
{
    [Fact]
    public void Random_operations_match_a_sorted_dictionary()
    {
        var random = new Random(12345);
        var expected = new SortedDictionary<int, string>();
        var map = new SortedIdMap<string>();
        for (var i = 0; i < 5000; i++)
        {
            var key = random.Next(-50, 400);
            switch (random.Next(4))
            {
                case 0: Assert.Equal(expected.Remove(key), map.Remove(key)); break;
                case 1: Assert.Equal(expected.TryAdd(key, $"a{i}"), map.TryAdd(key, $"a{i}")); break;
                case 2: expected[key] = map[key] = $"s{i}"; break;
                default:
                    Assert.Equal(expected.TryGetValue(key, out var a), map.TryGetValue(key, out var b));
                    Assert.Equal(a, b);
                    break;
            }
        }
        Assert.Equal(expected.Count, map.Count);
        Assert.Equal(expected.Keys, map.Keys);
        Assert.Equal(expected.Values, map.Values);
        Assert.Equal(expected, map);
        var json = JsonSerializer.Serialize(expected);
        Assert.Equal(json, JsonSerializer.Serialize(map));
        Assert.Equal(expected, JsonSerializer.Deserialize<SortedIdMap<string>>(json)!);
    }

    [Fact]
    public void Changing_the_map_while_iterating_throws()
    {
        var map = new SortedIdMap<int> { [1] = 1, [2] = 2 };
        Assert.Throws<InvalidOperationException>(() =>
        {
            foreach (var (key, _) in map) map.Remove(key);
        });
    }

    [Fact]
    public void String_keys_sort_ordinally()
    {
        var map = new SortedStringMap<int> { ["b"] = 1, ["a"] = 2, ["B"] = 3, ["10:2"] = 4, ["1:3"] = 5 };
        Assert.Equal(["10:2", "1:3", "B", "a", "b"], map.Keys);
    }
}
