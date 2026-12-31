using System.Buffers.Binary;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Save;

public sealed class SaveHeaderPlayer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public bool IsAi { get; set; }
    public ulong? SteamId { get; set; }
    public int SlotIndex { get; set; }

    // Additive header summary for the Load game screen (DD-087, UI rebuild WP-2). Saves written before it read these
    // as null, the menu then shows "unknown". The state format version does not change.

    /// <summary>Player colour as "#RRGGBB".</summary>
    public string? Color { get; set; }
    /// <summary>AI difficulty id of AI players.</summary>
    public string? AiDifficultyId { get; set; }
    /// <summary>Coins when the save was written.</summary>
    public int? Treasury { get; set; }
    /// <summary>Settlements owned when the save was written.</summary>
    public int? Settlements { get; set; }
    /// <summary>Residents per population tier (ordinal by tier id, tiers without residents omitted).</summary>
    public List<SaveHeaderTier>? Population { get; set; }
}

/// <summary>Residents of one population tier in a <see cref="SaveHeaderPlayer"/> summary.</summary>
public sealed class SaveHeaderTier
{
    public string TierId { get; set; } = "";
    public int Residents { get; set; }
}

/// <summary>Metadata readable without loading the full state (save list, compatibility checks).</summary>
public sealed class SaveHeader
{
    public int FormatVersion { get; set; }
    public string GameVersion { get; set; } = "";
    public string ContentHash { get; set; } = "";
    public string MapId { get; set; } = "";
    public long Tick { get; set; }
    public DateTime CreatedUtc { get; set; }
    public string SaveName { get; set; } = "";
    public bool IsMultiplayer { get; set; }
    public List<SaveHeaderPlayer> Players { get; set; } = [];
    /// <summary>Map seed (additive, null in older saves).</summary>
    public ulong? Seed { get; set; }
    /// <summary>Victory condition id (additive, null in older saves).</summary>
    public string? VictoryConditionId { get; set; }
}

public enum SaveErrorKind
{
    Corrupt,
    UnsupportedVersion,
    ContentMismatch,
    UnknownMap,
}

public sealed class SaveGameException(SaveErrorKind kind, string message, Exception? inner = null) : Exception(message, inner)
{
    public SaveErrorKind Kind { get; } = kind;
}

/// <summary>Binary container: magic "IERTSSAV" | int32 LE header length | header JSON (UTF-8) |
/// gzip(state JSON). The header can be read alone. Writes to files are atomic (temp file + rename).
/// The same state encoding (<see cref="SerializeState"/>) is reused for network snapshots.</summary>
public static class SaveGameSerializer
{
    /// <summary>Bump on state layout changes; add migrations for older versions. 8: run-length territory (DD-019).
    /// 9: Trading Post tier per settlement (DD-034). 10: residence downgrade timer (DD-047).
    /// 11: disasters switch, disaster RNG stream, fire, ruin, fire cart and plague state (DD-049);
    /// plague immunity timer (DD-050, optional field added before release, still format 11).
    /// 12: pickup block, utilization and building material lock (DD-055); later economy fields of DD-055..DD-064.
    /// 13: diplomacy relations, offers, reparations, favors and PeacefulMode (DD-068).
    /// 14: building damage, defense cooldown and repair, ship building targets (DD-069); later pirate fields of DD-069.
    /// 15: market carts drive freely (DD-074): rotation and continuous waypoints replace the tile path; older moving
    /// carts load idle at their position (<see cref="Migrate"/>); land units with orders, waypoints, formation and
    /// stance (DD-071, older saves load without units); castle training queues, closed gates, healing units and the
    /// military finance line (DD-071); unit attack targets, chase orders and last hits for land combat (DD-071);
    /// troop transport passengers, embark and landing points and units walking to board (DD-072); Trading Post
    /// capture progress and capturing player, conquered settlements per player (DD-073).
    /// 16: explicit ship targets of land units with shore chase orders (ship position in the chase order), triumphal
    /// arch credits and conquered-from players (DD-077).
    /// 17: lobby option DisconnectPolicy and DisconnectWaitSeconds in the match config (DD-078; older saves pause and wait 90 s).
    /// 18: lobby option NativeMode and native tribes with relations (DD-083; older saves load with NativeMode Off).
    /// Later optional field, still format 18: <c>VictoryState.Continued</c> (Keep playing after victory, older saves
    /// read false).
    /// 19: stone bridges as road kinds PavedBridge and PlazaBridge (DD-093; older saves simply have none).
    /// Later optional field, still format 19: <c>GameState.Market</c> (recent trades per good, DD-100, older saves load with none)
    /// and <c>TradeOfferState.Totals</c> (tons and coins per trade offer, DD-108, older saves start at none).
    /// 20: ship order kind FoundSettlement with its site (DD-109; older saves simply have none).
    /// Later optional fields, still format 20: <c>GameState.TraderRng</c> (older saves seed it from the match seed) and
    /// <c>SettlementState.LastFreeTraderVisitTick</c> (older saves start at 0, DD-125),
    /// <c>BuildingState.FireCartWorkTicks</c> (older saves: no cart is at work, DD-129).
    /// 21: stances Defensive and Passive, unit order kind Return, post, last attacker and ignored target of units (DD-154, native
    /// warriors of older saves become defensive); ship order kinds AttackMove, Pursue and ReturnToPost, stance, post and last
    /// attacker of ships (DD-155, older saves: the default stance of the ship type).
    /// 22: cannonballs in the air and walking speed of units (DD-156, older saves have no balls in the air).
    /// 23: the city gate is 3×2 and gates may stand on roads (DD-161; city gates of older saves become four single gates).</summary>
    public const int CurrentFormatVersion = 23;

    /// <summary>Oldest format that still loads: 7 differs from 8 only in the territory encoding, which
    /// <see cref="RunLengthIntArrayConverter"/> reads in both forms; 7 and 8 lack the Trading Post tier, which then
    /// defaults to tier I (their content hash differs anyway, so they only load with a content mismatch override).
    /// Formats before 10 lack the downgrade timer, which then starts at 0. Formats before 11 lack the DD-049 state:
    /// disasters default on, the disaster stream is seeded from the match seed, nothing burns and nobody is infected.</summary>
    public const int MinReadableFormatVersion = 7;

    private static readonly byte[] Magic = "IERTSSAV"u8.ToArray();

    public static string GameVersion { get; } =
        typeof(SaveGameSerializer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "0.0.0";

    public static JsonSerializerOptions JsonOptions { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
            IgnoreReadOnlyProperties = true,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }

    public static SaveHeader CreateHeader(GameState state, string saveName, DateTime createdUtc) => new()
    {
        FormatVersion = CurrentFormatVersion,
        GameVersion = GameVersion,
        ContentHash = state.ContentHash,
        MapId = state.MapId,
        Tick = state.Tick,
        CreatedUtc = createdUtc,
        SaveName = saveName,
        IsMultiplayer = state.Match.IsMultiplayer,
        Players = state.Players.Values.Select(p => new SaveHeaderPlayer
        {
            Id = p.Id, Name = p.Name, IsAi = p.IsAi, SteamId = p.SteamId, SlotIndex = p.SlotIndex,
            Color = p.Color, AiDifficultyId = p.IsAi ? p.AiDifficultyId : null, Treasury = p.Treasury,
            Settlements = state.Settlements.Values.Count(s => s.OwnerId == p.Id),
            Population = PopulationOf(state, p.Id),
        }).ToList(),
        Seed = state.Match.Seed,
        VictoryConditionId = state.Match.VictoryConditionId,
    };

    /// <summary>Residents per tier of one player, ordinal by tier id (stable for equal states).</summary>
    private static List<SaveHeaderTier> PopulationOf(GameState state, int playerId)
    {
        var tiers = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var b in state.Buildings.Values)
        {
            if (b.OwnerId != playerId || b.Residence is not { Residents: > 0 } r) continue;
            tiers[r.TierId] = tiers.GetValueOrDefault(r.TierId) + r.Residents;
        }
        return tiers.Select(t => new SaveHeaderTier { TierId = t.Key, Residents = t.Value }).ToList();
    }

    /// <summary>Uncompressed UTF-8 JSON of the state (deterministic for equal states).</summary>
    public static byte[] SerializeStateJson(GameState state) => JsonSerializer.SerializeToUtf8Bytes(state, JsonOptions);

    /// <summary>Gzip-compressed state JSON (save body, network snapshot payload).</summary>
    public static byte[] SerializeState(GameState state)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        {
            JsonSerializer.Serialize(gz, state, JsonOptions);
        }
        return ms.ToArray();
    }

    public static GameState DeserializeState(ReadOnlySpan<byte> compressed)
    {
        using var ms = new MemoryStream(compressed.ToArray());
        return DeserializeStateFromGzip(ms);
    }

    private static GameState DeserializeStateFromGzip(Stream compressed, int formatVersion = CurrentFormatVersion)
    {
        try
        {
            using var gz = new GZipStream(compressed, CompressionMode.Decompress, leaveOpen: true);
            var state = JsonSerializer.Deserialize<GameState>(gz, JsonOptions) ?? throw new JsonException("null state");
            Migrate(state, formatVersion);
            return state;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or NotSupportedException)
        {
            throw new SaveGameException(SaveErrorKind.Corrupt, "Save game data is corrupt: " + ex.Message, ex);
        }
    }

    /// <summary>Fixes state of older formats whose removed fields were skipped while reading. Format ≤ 14 market carts
    /// lose their tile path and stand idle at their position. Formats before 18 had no natives: NativeMode Off.
    /// Formats before 21 had no defensive stance: native warriors get it. Formats before 23 had 2×2 city gates.</summary>
    private static void Migrate(GameState state, int formatVersion)
    {
        foreach (var cart in state.MarketCarts.Values) Systems.MarketCartRules.MigrateLoaded(cart);
        if (formatVersion < 18) state.Match.NativeMode = NativeMode.Off;
        if (formatVersion < 21)
            foreach (var unit in state.Units.Values)
                if (SimConstants.IsNative(unit.OwnerId)) unit.Stance = UnitStance.Defensive;
        if (formatVersion < 23) SplitCityGates(state);
    }

    /// <summary>DD-161: a city gate was 2×2 before format 23. At its new size it would overlap the walls beside it, so four single
    /// gates take over its tiles, state and share of the damage; the first one keeps its id.</summary>
    private static void SplitCityGates(GameState state)
    {
        foreach (var gate in state.Buildings.Values.Where(b => b.DefId == "city_gate").ToList())
        {
            gate.DefId = "gate";
            gate.Rotation = 0;
            gate.Damage = gate.Damage * 250 / 400; // hit points of both gates in format 22
            gate.RepairHealth = gate.RepairTotalTicks = gate.RepairTicksRemaining = 0;
            for (var i = 1; i < 4; i++)
            {
                var id = state.AllocateEntityId();
                state.Buildings[id] = new BuildingState
                {
                    Id = id, DefId = gate.DefId, OwnerId = gate.OwnerId, SettlementId = gate.SettlementId,
                    Origin = gate.Origin.Offset(i % 2, i / 2), Construction = gate.Construction,
                    ConstructionTicksRemaining = gate.ConstructionTicksRemaining, PlacedTick = gate.PlacedTick, Enabled = gate.Enabled,
                    Status = gate.Status, IsRuin = gate.IsRuin, Damage = gate.Damage, GateClosed = gate.GateClosed,
                };
            }
        }
    }

    public static void Write(Stream output, SaveHeader header, GameState state) =>
        Write(output, header, gz => JsonSerializer.Serialize(gz, state, JsonOptions));

    private static void Write(Stream output, SaveHeader header, Action<Stream> body)
    {
        var headerBytes = JsonSerializer.SerializeToUtf8Bytes(header, JsonOptions);
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(len, headerBytes.Length);
        output.Write(Magic);
        output.Write(len);
        output.Write(headerBytes);
        using var gz = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true);
        body(gz);
    }

    public static SaveHeader ReadHeader(Stream input)
    {
        Span<byte> magic = stackalloc byte[8];
        if (input.ReadAtLeast(magic, 8, throwOnEndOfStream: false) != 8 || !magic.SequenceEqual(Magic))
            throw new SaveGameException(SaveErrorKind.Corrupt, "Not an Island Economy RTS save file.");
        Span<byte> len = stackalloc byte[4];
        if (input.ReadAtLeast(len, 4, throwOnEndOfStream: false) != 4)
            throw new SaveGameException(SaveErrorKind.Corrupt, "Truncated save header.");
        var length = BinaryPrimitives.ReadInt32LittleEndian(len);
        if (length <= 0 || length > 1 << 20) throw new SaveGameException(SaveErrorKind.Corrupt, "Invalid save header length.");
        var buffer = new byte[length];
        if (input.ReadAtLeast(buffer, length, throwOnEndOfStream: false) != length)
            throw new SaveGameException(SaveErrorKind.Corrupt, "Truncated save header.");
        try
        {
            return JsonSerializer.Deserialize<SaveHeader>(buffer, JsonOptions) ?? throw new JsonException("null header");
        }
        catch (JsonException ex)
        {
            throw new SaveGameException(SaveErrorKind.Corrupt, "Save header is corrupt: " + ex.Message, ex);
        }
    }

    /// <summary>Reads header and state and checks compatibility with <paramref name="content"/>.
    /// Throws <see cref="SaveGameException"/> with a user-presentable message on any problem.</summary>
    public static (SaveHeader Header, GameState State) Read(Stream input, ContentDatabase content, bool allowContentMismatch = false)
    {
        var header = ReadHeader(input);
        CheckCompatibility(header, content, allowContentMismatch);
        var state = DeserializeStateFromGzip(input, header.FormatVersion);
        if (state.MapId != header.MapId) throw new SaveGameException(SaveErrorKind.Corrupt, "Save header and state disagree on the map.");
        return (header, state);
    }

    public static void CheckCompatibility(SaveHeader header, ContentDatabase content, bool allowContentMismatch = false)
    {
        if (header.FormatVersion < MinReadableFormatVersion || header.FormatVersion > CurrentFormatVersion)
            throw new SaveGameException(SaveErrorKind.UnsupportedVersion,
                $"Save format version {header.FormatVersion} is not supported by this game version ({GameVersion}, format {CurrentFormatVersion}).");
        if (content.FindMap(header.MapId) is null)
            throw new SaveGameException(SaveErrorKind.UnknownMap, $"The save uses unknown map '{header.MapId}'.");
        if (!allowContentMismatch && header.ContentHash != content.ContentHash)
            throw new SaveGameException(SaveErrorKind.ContentMismatch,
                "The save was created with different game content (balance/map data) and cannot be loaded safely.");
    }

    /// <summary>Writes atomically: temp file in the same directory, flushed to disk, then renamed over the target.</summary>
    public static void WriteFile(string path, SaveHeader header, GameState state) => WriteFile(path, fs => Write(fs, header, state));

    /// <summary>First half of a save during a match: takes the state as it is now. The returned action packs and writes the file and
    /// may run on any thread while the match goes on.</summary>
    public static Action PrepareFile(GameSimulation sim, string path, string saveName, DateTime createdUtc)
    {
        var header = CreateHeader(sim.State, saveName, createdUtc);
        var json = SerializeStateJson(sim.State);
        return () => WriteFile(path, fs => Write(fs, header, gz => gz.Write(json)));
    }

    private static void WriteFile(string path, Action<Stream> write)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                write(fs);
                fs.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public static SaveHeader ReadHeaderFile(string path)
    {
        using var fs = File.OpenRead(path);
        return ReadHeader(fs);
    }

    public static (SaveHeader Header, GameState State) ReadFile(string path, ContentDatabase content, bool allowContentMismatch = false)
    {
        using var fs = File.OpenRead(path);
        return Read(fs, content, allowContentMismatch);
    }

    /// <summary>Convenience: save a running simulation.</summary>
    public static void SaveToFile(GameSimulation sim, string path, string saveName, DateTime createdUtc) =>
        WriteFile(path, CreateHeader(sim.State, saveName, createdUtc), sim.State);

    /// <summary>Convenience: load a file into a new simulation (caches rebuilt by systems).</summary>
    public static GameSimulation LoadFromFile(string path, ContentDatabase content, bool allowContentMismatch = false)
    {
        var (_, state) = ReadFile(path, content, allowContentMismatch);
        return GameSimulation.FromState(content, state);
    }

}
