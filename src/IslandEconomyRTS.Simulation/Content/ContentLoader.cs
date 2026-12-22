using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Content;

public sealed class ContentValidationException(IReadOnlyList<string> errors)
    : Exception("Content validation failed:\n" + string.Join("\n", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

/// <summary>Loads content from the embedded JSON resources (logical names "Content/Data/*.json" and
/// "Content/Maps/*.json"), validates it and computes the content hash.</summary>
public static class ContentLoader
{
    public const string DataPrefix = "Content/Data/";
    public const string MapPrefix = "Content/Maps/";

    private static readonly Lazy<ContentDatabase> DefaultContent = new(LoadEmbedded, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The embedded content, loaded once per process.</summary>
    public static ContentDatabase Default => DefaultContent.Value;

    public static JsonSerializerOptions JsonOptions { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }

    /// <summary>Reads all embedded content files as (logical name → text), ordinal-sorted.</summary>
    public static SortedDictionary<string, string> ReadEmbeddedFiles()
    {
        var asm = typeof(ContentLoader).Assembly;
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in asm.GetManifestResourceNames())
        {
            if (!name.StartsWith(DataPrefix, StringComparison.Ordinal) && !name.StartsWith(MapPrefix, StringComparison.Ordinal))
                continue;
            using var stream = asm.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            files[name] = reader.ReadToEnd();
        }
        return files;
    }

    public static ContentDatabase LoadEmbedded() => LoadFromFiles(ReadEmbeddedFiles());

    /// <summary>Builds and validates a database from logical file name → JSON text. Throws
    /// <see cref="ContentValidationException"/> if anything is missing, malformed or inconsistent.</summary>
    public static ContentDatabase LoadFromFiles(IReadOnlyDictionary<string, string> files)
    {
        var errors = new List<string>();

        T Read<T>(string file) where T : class
        {
            var key = DataPrefix + file;
            if (!files.TryGetValue(key, out var json))
            {
                errors.Add($"Missing content file '{key}'.");
                return null!;
            }
            try
            {
                return JsonSerializer.Deserialize<T>(json, JsonOptions) ?? throw new JsonException("null document");
            }
            catch (JsonException ex)
            {
                errors.Add($"{key}: {ex.Message}");
                return null!;
            }
        }

        var resources = Read<List<ResourceDefinition>>("resources.json");
        var fertilities = Read<List<FertilityDefinition>>("fertilities.json");
        var naturalResources = Read<List<NaturalResourceDefinition>>("natural_resources.json");
        var crops = Read<List<CropDefinition>>("crops.json");
        var tiers = Read<List<PopulationTierDefinition>>("tiers.json");
        var buildings = Read<List<BuildingDefinition>>("buildings.json");
        var ships = Read<List<ShipDefinition>>("ships.json");
        var traders = Read<List<TraderDefinition>>("traders.json");
        var ai = Read<List<AiDifficultyDefinition>>("ai_difficulties.json");
        var starting = Read<List<StartingConditionsDefinition>>("starting_conditions.json");
        var victory = Read<List<VictoryConditionDefinition>>("victory_conditions.json");
        var balance = Read<BalanceDefinition>("balance.json");
        var pirates = Read<PirateDefinition>("pirates.json");
        var military = Read<MilitaryDefinition>("units.json");
        var natives = Read<NativeDefinition>("natives.json");

        var maps = new List<MapDefinition>();
        foreach (var (name, json) in files)
        {
            if (!name.StartsWith(MapPrefix, StringComparison.Ordinal)) continue;
            try
            {
                maps.Add(JsonSerializer.Deserialize<MapDefinition>(json, JsonOptions) ?? throw new JsonException("null document"));
            }
            catch (JsonException ex)
            {
                errors.Add($"{name}: {ex.Message}");
            }
        }

        if (errors.Count > 0) throw new ContentValidationException(errors);

        var db = new ContentDatabase
        {
            Resources = resources,
            Fertilities = fertilities,
            NaturalResources = naturalResources,
            Crops = crops,
            Tiers = tiers.Where(t => t.FactionOnly is null).ToList(),
            FactionTiers = tiers.Where(t => t.FactionOnly is not null).ToList(),
            Buildings = buildings,
            Ships = ships,
            Traders = traders,
            AiDifficulties = ai,
            StartingConditions = starting,
            VictoryConditions = victory,
            Balance = balance,
            Pirates = pirates,
            Natives = natives,
            Military = military,
            Maps = maps,
            ContentHash = ComputeHash(files),
        };

        errors.AddRange(ContentValidator.Validate(db));
        if (errors.Count > 0) throw new ContentValidationException(errors);
        return db;
    }

    /// <summary>SHA-256 over ordinal-sorted (name, text) pairs with line endings normalized to LF,
    /// so the hash is identical on every OS and git checkout.</summary>
    public static string ComputeHash(IReadOnlyDictionary<string, string> files)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var name in files.Keys.Where(k => k.StartsWith(DataPrefix, StringComparison.Ordinal) || k.StartsWith(MapPrefix, StringComparison.Ordinal))
                     .OrderBy(k => k, StringComparer.Ordinal))
        {
            sha.AppendData(Encoding.UTF8.GetBytes(name));
            sha.AppendData([0]);
            sha.AppendData(Encoding.UTF8.GetBytes(files[name].Replace("\r\n", "\n", StringComparison.Ordinal)));
            sha.AppendData([0]);
        }
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }
}
