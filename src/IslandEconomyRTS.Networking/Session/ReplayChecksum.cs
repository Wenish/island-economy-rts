using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Networking;

/// <summary>SHA256 of the state JSON (<see cref="SaveGameSerializer.SerializeStateJson"/>), hashed while it is written
/// instead of first building the multi-megabyte byte array. A long match takes 35 ms for that, so the host and its guests
/// check one part of the state at a time (<see cref="Compute(GameState, int, int)"/>).</summary>
internal static class ReplayChecksum
{
    /// <summary>Writes the share of one property that belongs to a part.</summary>
    private delegate void PartWriter(Stream output, GameState state, int part, int parts);

    private static readonly PartWriter[] Writers = CreateWriters();

    /// <summary>One writer for every serialized property of the state, also for ones added later.</summary>
    private static PartWriter[] CreateWriters() =>
        SaveGameSerializer.JsonOptions.GetTypeInfo(typeof(GameState)).Properties.Where(p => p.Get is not null).Select(CreateWriter).ToArray();

    private static PartWriter CreateWriter(JsonPropertyInfo property, int index)
    {
        if (property.CustomConverter is null && property.PropertyType != typeof(string))
        {
            var entry = property.PropertyType.GetInterfaces().Append(property.PropertyType)
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                .Select(i => i.GetGenericArguments()[0]).FirstOrDefault();
            if (entry is { IsGenericType: true } && entry.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
                return Create(nameof(MapWriter), entry.GetGenericArguments());
            if (entry is not null) return Create(nameof(ListWriter), entry);
        }
        // A property with a converter of its own is written through options that contain it.
        var options = SaveGameSerializer.JsonOptions;
        if (property.CustomConverter is { } converter)
        {
            options = new JsonSerializerOptions(options);
            options.Converters.Insert(0, converter);
        }
        return (output, state, part, parts) =>
        {
            if (index % parts == part) JsonSerializer.Serialize(output, property.Get!(state), property.PropertyType, options);
        };

        PartWriter Create(string method, params Type[] types) => (PartWriter)typeof(ReplayChecksum)
            .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(types).Invoke(null, [property.Get!])!;
    }

    /// <summary>Keys and values on their own: the save options leave out read-only properties, so a
    /// <see cref="KeyValuePair{TKey, TValue}"/> would be written empty.</summary>
    private static PartWriter MapWriter<TKey, TValue>(Func<object, object?> get) => (output, state, part, parts) =>
    {
        if (get(state) is not IEnumerable<KeyValuePair<TKey, TValue>> map) return;
        var share = Share(map, part, parts);
        JsonSerializer.Serialize(output, share.ConvertAll(e => e.Key), SaveGameSerializer.JsonOptions);
        JsonSerializer.Serialize(output, share.ConvertAll(e => e.Value), SaveGameSerializer.JsonOptions);
    };

    private static PartWriter ListWriter<T>(Func<object, object?> get) => (output, state, part, parts) =>
    {
        if (get(state) is IEnumerable<T> list) JsonSerializer.Serialize(output, Share(list, part, parts), SaveGameSerializer.JsonOptions);
    };

    private static List<T> Share<T>(IEnumerable<T> entries, int part, int parts)
    {
        var share = new List<T>();
        var index = 0;
        foreach (var entry in entries)
            if (index++ % parts == part) share.Add(entry);
        return share;
    }

    /// <summary>Checksum of part <paramref name="part"/> of <paramref name="parts"/>. All parts together cover the whole state:
    /// collections contribute every <paramref name="parts"/>th entry, everything else belongs to one part.</summary>
    public static byte[] Compute(GameState state, int part, int parts)
    {
        if (parts <= 1) return Compute(state);
        using var hash = new HashingStream();
        foreach (var write in Writers) write(hash, state, part, parts);
        return hash.Finish();
    }

    public static byte[] Compute(GameState state)
    {
        using var hash = new HashingStream();
        JsonSerializer.Serialize(hash, state, SaveGameSerializer.JsonOptions);
        return hash.Finish();
    }

    private sealed class HashingStream : Stream
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        public byte[] Finish() => _hash.GetHashAndReset();

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => _hash.AppendData(buffer, offset, count);
        public override void Write(ReadOnlySpan<byte> buffer) => _hash.AppendData(buffer);

        protected override void Dispose(bool disposing)
        {
            if (disposing) _hash.Dispose();
            base.Dispose(disposing);
        }
    }
}
