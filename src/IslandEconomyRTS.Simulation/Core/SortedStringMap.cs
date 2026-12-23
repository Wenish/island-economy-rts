namespace IslandEconomyRTS.Simulation.Core;

/// <summary>Sorted dictionary with ordinal string keys. Use this (not SortedDictionary&lt;string,T&gt;) in
/// state so a deserialized instance keeps the ordinal comparer and iteration order stays identical
/// after save/load and on every machine.</summary>
public sealed class SortedStringMap<TValue> : SortedArrayMap<string, TValue>
{
    public TValue? GetOrDefault(string key) => TryGetValue(key, out var v) ? v : default;

    protected override int Search(string[] keys, int count, string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        int lo = 0, hi = count - 1;
        while (lo <= hi)
        {
            var mid = (lo + hi) >>> 1;
            var c = ReferenceEquals(keys[mid], key) ? 0 : string.CompareOrdinal(keys[mid], key);
            if (c == 0) return mid;
            if (c < 0) lo = mid + 1;
            else hi = mid - 1;
        }
        return ~lo;
    }
}
