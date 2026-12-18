using System.Text.Json;
using System.Text.Json.Serialization;

namespace IslandEconomyRTS.Simulation.Save;

/// <summary>Run-length JSON encoding for large, mostly uniform per-tile int arrays (DD-019 WP-4: the territory array
/// of a 1000×1000 map was ~2 MB of "0," per snapshot and checksum). Writes
/// <c>{"length":N,"runs":[value,count,value,count,...]}</c> (deterministic: maximal runs in index order). Reads that
/// object or a plain JSON int array (save format ≤ 7). Malformed data (non-positive counts, counts not summing to the
/// length, length above <see cref="MaxLength"/>) throws <see cref="JsonException"/> before allocating more than
/// the declared length.</summary>
public sealed class RunLengthIntArrayConverter : JsonConverter<int[]>
{
    /// <summary>Largest accepted array (generated maps are at most 1000×1000; headroom for static maps).</summary>
    public const int MaxLength = 4_000_000;

    public override int[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.StartArray) return ReadPlain(ref reader);
        if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException("Expected an int array or a run-length object.");
        var length = -1;
        int[]? result = null;
        var filled = 0;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName) throw new JsonException("Expected a property name.");
            var name = reader.GetString();
            reader.Read();
            switch (name)
            {
                case "length":
                    length = reader.GetInt32();
                    if (length < 0 || length > MaxLength) throw new JsonException($"Run-length array length {length} out of range.");
                    break;
                case "runs":
                    if (length < 0) throw new JsonException("Run-length 'length' must precede 'runs'.");
                    if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("Expected a runs array.");
                    result = new int[length];
                    while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                    {
                        var value = reader.GetInt32();
                        if (!reader.Read() || reader.TokenType != JsonTokenType.Number) throw new JsonException("Run without a count.");
                        var count = reader.GetInt32();
                        if (count <= 0 || count > length - filled) throw new JsonException("Run count out of range.");
                        if (value != 0) result.AsSpan(filled, count).Fill(value);
                        filled += count;
                    }
                    break;
                default:
                    throw new JsonException($"Unknown run-length property '{name}'.");
            }
        }
        if (length < 0) throw new JsonException("Run-length array without length.");
        result ??= new int[length];
        if (filled != length) throw new JsonException($"Run-length array covers {filled} of {length} entries.");
        return result;
    }

    private static int[] ReadPlain(ref Utf8JsonReader reader)
    {
        var list = new List<int>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            list.Add(reader.GetInt32());
            if (list.Count > MaxLength) throw new JsonException("Int array too long.");
        }
        return [.. list];
    }

    public override void Write(Utf8JsonWriter writer, int[] value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteNumber("length", value.Length);
        writer.WriteStartArray("runs");
        var i = 0;
        while (i < value.Length)
        {
            var v = value[i];
            var j = i + 1;
            while (j < value.Length && value[j] == v) j++;
            writer.WriteNumberValue(v);
            writer.WriteNumberValue(j - i);
            i = j;
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
