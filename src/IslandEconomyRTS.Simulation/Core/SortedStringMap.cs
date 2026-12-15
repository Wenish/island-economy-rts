namespace IslandEconomyRTS.Simulation.Core;

/// <summary>Sorted dictionary with ordinal string keys. Use this (not SortedDictionary&lt;string,T&gt;) in
/// state so a deserialized instance keeps the ordinal comparer and iteration order stays identical
/// after save/load and on every machine.</summary>
public sealed class SortedStringMap<TValue> : SortedDictionary<string, TValue>
{
    public SortedStringMap() : base(StringComparer.Ordinal)
    {
    }

    public TValue? GetOrDefault(string key) => TryGetValue(key, out var v) ? v : default;
}
