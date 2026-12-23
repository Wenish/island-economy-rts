using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace IslandEconomyRTS.Simulation.Core;

/// <summary>Dictionary kept as two arrays in ascending key order. Same iteration order, errors and JSON as SortedDictionary, but
/// iterating walks plain memory and allocates nothing: systems and renderers go through all buildings many times per
/// second (DD-094). Adding at the end is O(1) (ids only grow), adding or removing elsewhere moves the rest, which is
/// cheap for the sizes of a match (some ten thousand entries).</summary>
public abstract class SortedArrayMap<TKey, TValue> : IDictionary<TKey, TValue>, IReadOnlyDictionary<TKey, TValue> where TKey : notnull
{
    private TKey[] _keys = [];
    private TValue[] _values = [];
    private int _count, _version;

    protected SortedArrayMap()
    {
        Keys = new KeyCollection(this);
        Values = new ValueCollection(this);
    }

    /// <summary>Position of the key, or the complement of where it belongs.</summary>
    protected abstract int Search(TKey[] keys, int count, TKey key);

    public int Count => _count;
    public KeyCollection Keys { get; }
    public ValueCollection Values { get; }

    public TValue this[TKey key]
    {
        get => Search(_keys, _count, key) is var i and >= 0 ? _values[i] : throw new KeyNotFoundException($"The given key '{key}' was not present in the dictionary.");
        set
        {
            var i = Search(_keys, _count, key);
            if (i >= 0) _values[i] = value;
            else Insert(~i, key, value);
        }
    }

    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        var i = Search(_keys, _count, key);
        value = i >= 0 ? _values[i] : default;
        return i >= 0;
    }

    public bool ContainsKey(TKey key) => Search(_keys, _count, key) >= 0;

    public void Add(TKey key, TValue value)
    {
        var i = Search(_keys, _count, key);
        if (i >= 0) throw new ArgumentException($"An item with the same key has already been added. Key: {key}");
        Insert(~i, key, value);
    }

    public bool Remove(TKey key) => Remove(key, out _);

    public bool Remove(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        var i = Search(_keys, _count, key);
        if (i < 0)
        {
            value = default;
            return false;
        }
        value = _values[i];
        _count--;
        Array.Copy(_keys, i + 1, _keys, i, _count - i);
        Array.Copy(_values, i + 1, _values, i, _count - i);
        _keys[_count] = default!;
        _values[_count] = default!;
        _version++;
        return true;
    }

    public void Clear()
    {
        if (_count == 0) return;
        Array.Clear(_keys, 0, _count);
        Array.Clear(_values, 0, _count);
        _count = 0;
        _version++;
    }

    private void Insert(int at, TKey key, TValue value)
    {
        if (_count == _keys.Length)
        {
            var size = Math.Max(4, _count * 2);
            Array.Resize(ref _keys, size);
            Array.Resize(ref _values, size);
        }
        if (at < _count)
        {
            Array.Copy(_keys, at, _keys, at + 1, _count - at);
            Array.Copy(_values, at, _values, at + 1, _count - at);
        }
        _keys[at] = key;
        _values[at] = value;
        _count++;
        _version++;
    }

    public Enumerator GetEnumerator() => new(this);
    IEnumerator<KeyValuePair<TKey, TValue>> IEnumerable<KeyValuePair<TKey, TValue>>.GetEnumerator() => GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    ICollection<TKey> IDictionary<TKey, TValue>.Keys => Keys;
    ICollection<TValue> IDictionary<TKey, TValue>.Values => Values;
    IEnumerable<TKey> IReadOnlyDictionary<TKey, TValue>.Keys => Keys;
    IEnumerable<TValue> IReadOnlyDictionary<TKey, TValue>.Values => Values;
    bool ICollection<KeyValuePair<TKey, TValue>>.IsReadOnly => false;
    void ICollection<KeyValuePair<TKey, TValue>>.Add(KeyValuePair<TKey, TValue> item) => Add(item.Key, item.Value);

    bool ICollection<KeyValuePair<TKey, TValue>>.Contains(KeyValuePair<TKey, TValue> item) =>
        TryGetValue(item.Key, out var v) && EqualityComparer<TValue>.Default.Equals(v, item.Value);

    bool ICollection<KeyValuePair<TKey, TValue>>.Remove(KeyValuePair<TKey, TValue> item) =>
        ((ICollection<KeyValuePair<TKey, TValue>>)this).Contains(item) && Remove(item.Key);

    void ICollection<KeyValuePair<TKey, TValue>>.CopyTo(KeyValuePair<TKey, TValue>[] array, int index)
    {
        for (var i = 0; i < _count; i++) array[index + i] = new KeyValuePair<TKey, TValue>(_keys[i], _values[i]);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowChanged() => throw new InvalidOperationException("Collection was modified; enumeration operation may not execute.");

    public struct Enumerator(SortedArrayMap<TKey, TValue> map) : IEnumerator<KeyValuePair<TKey, TValue>>
    {
        private readonly int _version = map._version;
        private int _index = -1;

        public readonly KeyValuePair<TKey, TValue> Current => new(map._keys[_index], map._values[_index]);
        readonly object IEnumerator.Current => Current;

        public bool MoveNext()
        {
            if (_version != map._version) ThrowChanged();
            return ++_index < map._count;
        }

        public void Reset() => _index = -1;
        public readonly void Dispose() { }
    }

    public struct KeyEnumerator(SortedArrayMap<TKey, TValue> map) : IEnumerator<TKey>
    {
        private readonly int _version = map._version;
        private int _index = -1;

        public readonly TKey Current => map._keys[_index];
        readonly object IEnumerator.Current => Current;

        public bool MoveNext()
        {
            if (_version != map._version) ThrowChanged();
            return ++_index < map._count;
        }

        public void Reset() => _index = -1;
        public readonly void Dispose() { }
    }

    public struct ValueEnumerator(SortedArrayMap<TKey, TValue> map) : IEnumerator<TValue>
    {
        private readonly int _version = map._version;
        private int _index = -1;

        public readonly TValue Current => map._values[_index];
        readonly object? IEnumerator.Current => Current;

        public bool MoveNext()
        {
            if (_version != map._version) ThrowChanged();
            return ++_index < map._count;
        }

        public void Reset() => _index = -1;
        public readonly void Dispose() { }
    }

    /// <summary>Live view of the keys in ascending order. A list for LINQ, so Last, Count and ToList take shortcuts.</summary>
    public sealed class KeyCollection(SortedArrayMap<TKey, TValue> map) : IList<TKey>, IReadOnlyList<TKey>
    {
        public int Count => map._count;
        public TKey this[int index] => (uint)index < (uint)map._count ? map._keys[index] : throw new ArgumentOutOfRangeException(nameof(index));
        public KeyEnumerator GetEnumerator() => new(map);
        IEnumerator<TKey> IEnumerable<TKey>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public bool Contains(TKey item) => map.ContainsKey(item);
        public void CopyTo(TKey[] array, int arrayIndex) => Array.Copy(map._keys, 0, array, arrayIndex, map._count);
        public int IndexOf(TKey item) => Math.Max(-1, map.Search(map._keys, map._count, item));
        bool ICollection<TKey>.IsReadOnly => true;
        TKey IList<TKey>.this[int index] { get => this[index]; set => throw new NotSupportedException(); }
        void ICollection<TKey>.Add(TKey item) => throw new NotSupportedException();
        void ICollection<TKey>.Clear() => throw new NotSupportedException();
        bool ICollection<TKey>.Remove(TKey item) => throw new NotSupportedException();
        void IList<TKey>.Insert(int index, TKey item) => throw new NotSupportedException();
        void IList<TKey>.RemoveAt(int index) => throw new NotSupportedException();
    }

    /// <summary>Live view of the values in ascending key order. A list for LINQ, so Last, Count and ToList take shortcuts.</summary>
    public sealed class ValueCollection(SortedArrayMap<TKey, TValue> map) : IList<TValue>, IReadOnlyList<TValue>
    {
        public int Count => map._count;
        public TValue this[int index] => (uint)index < (uint)map._count ? map._values[index] : throw new ArgumentOutOfRangeException(nameof(index));
        public ValueEnumerator GetEnumerator() => new(map);
        IEnumerator<TValue> IEnumerable<TValue>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public bool Contains(TValue item) => IndexOf(item) >= 0;
        public void CopyTo(TValue[] array, int arrayIndex) => Array.Copy(map._values, 0, array, arrayIndex, map._count);
        public int IndexOf(TValue item) => Array.IndexOf(map._values, item, 0, map._count);
        bool ICollection<TValue>.IsReadOnly => true;
        TValue IList<TValue>.this[int index] { get => this[index]; set => throw new NotSupportedException(); }
        void ICollection<TValue>.Add(TValue item) => throw new NotSupportedException();
        void ICollection<TValue>.Clear() => throw new NotSupportedException();
        bool ICollection<TValue>.Remove(TValue item) => throw new NotSupportedException();
        void IList<TValue>.Insert(int index, TValue item) => throw new NotSupportedException();
        void IList<TValue>.RemoveAt(int index) => throw new NotSupportedException();
    }
}

/// <summary>Game objects by id (or tile index) in ascending order. Use this for state collections, not SortedDictionary.</summary>
public sealed class SortedIdMap<TValue> : SortedArrayMap<int, TValue>
{
    protected override int Search(int[] keys, int count, int key)
    {
        // New ids are the highest: check the end first.
        if (count == 0 || key > keys[count - 1]) return ~count;
        int lo = 0, hi = count - 1;
        while (lo <= hi)
        {
            var mid = (lo + hi) >>> 1;
            var k = keys[mid];
            if (k == key) return mid;
            if (k < key) lo = mid + 1;
            else hi = mid - 1;
        }
        return ~lo;
    }
}
