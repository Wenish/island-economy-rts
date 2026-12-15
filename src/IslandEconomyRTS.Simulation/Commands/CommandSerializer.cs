using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Polymorphic JSON for <see cref="IGameCommand"/> using a "$type" discriminator taken from
/// <see cref="GameCommandAttribute"/>. New commands only need the attribute.</summary>
public static class CommandSerializer
{
    /// <summary>All registered command types, ordinal-sorted by type id.</summary>
    public static IReadOnlyList<(string TypeId, Type Type)> CommandTypes { get; } = DiscoverCommandTypes();

    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static List<(string, Type)> DiscoverCommandTypes()
    {
        var list = new List<(string, Type)>();
        foreach (var type in typeof(IGameCommand).Assembly.GetTypes())
        {
            if (type.IsAbstract || type.IsInterface || !typeof(IGameCommand).IsAssignableFrom(type)) continue;
            var attr = type.GetCustomAttribute<GameCommandAttribute>()
                       ?? throw new InvalidOperationException($"Command {type.Name} lacks [GameCommand].");
            list.Add((attr.Id, type));
        }
        list.Sort((a, b) => string.CompareOrdinal(a.Item1, b.Item1));
        for (var i = 1; i < list.Count; i++)
            if (list[i].Item1 == list[i - 1].Item1)
                throw new InvalidOperationException($"Duplicate command type id '{list[i].Item1}'.");
        return list;
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(typeInfo =>
        {
            if (typeInfo.Type != typeof(IGameCommand)) return;
            var poly = new JsonPolymorphismOptions
            {
                TypeDiscriminatorPropertyName = "$type",
                UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization,
            };
            foreach (var (id, type) in CommandTypes) poly.DerivedTypes.Add(new JsonDerivedType(type, id));
            typeInfo.PolymorphismOptions = poly;
        });
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = resolver,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        options.MakeReadOnly();
        return options;
    }

    public static string Serialize(IGameCommand command) => JsonSerializer.Serialize(command, Options);

    public static byte[] SerializeToUtf8(IGameCommand command) => JsonSerializer.SerializeToUtf8Bytes(command, Options);

    public static IGameCommand Deserialize(string json) =>
        JsonSerializer.Deserialize<IGameCommand>(json, Options) ?? throw new JsonException("Null command.");

    public static IGameCommand Deserialize(ReadOnlySpan<byte> utf8) =>
        JsonSerializer.Deserialize<IGameCommand>(utf8, Options) ?? throw new JsonException("Null command.");
}
