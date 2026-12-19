using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Tests.Save;

/// <summary>DD-019 WP-4: run-length territory encoding (save format 8, protocol 11) and loading format-7 saves.</summary>
public sealed class TerritoryRunLengthTests
{
    private static readonly JsonSerializerOptions Options = new() { Converters = { new RunLengthIntArrayConverter() } };

    [Fact]
    public void Round_trips_and_writes_maximal_runs()
    {
        int[] data = [0, 0, 0, 5, 5, 0, 7, 7, 7, 7, 0, 0];
        var json = JsonSerializer.Serialize(data, Options);
        Assert.Equal("""{"length":12,"runs":[0,3,5,2,0,1,7,4,0,2]}""", json);
        Assert.Equal(data, JsonSerializer.Deserialize<int[]>(json, Options));
        Assert.Equal("""{"length":0,"runs":[]}""", JsonSerializer.Serialize(Array.Empty<int>(), Options));
        Assert.Empty(JsonSerializer.Deserialize<int[]>("""{"length":0,"runs":[]}""", Options)!);
    }

    [Fact]
    public void Reads_plain_arrays_of_older_saves()
    {
        Assert.Equal([0, 3, 3, 0], JsonSerializer.Deserialize<int[]>("[0,3,3,0]", Options));
    }

    [Theory]
    [InlineData("""{"length":4,"runs":[0,3]}""")]               // too short
    [InlineData("""{"length":4,"runs":[0,3,1,2]}""")]           // too long
    [InlineData("""{"length":4,"runs":[0,0,1,4]}""")]           // zero count
    [InlineData("""{"length":4,"runs":[0,-1,1,5]}""")]          // negative count
    [InlineData("""{"length":4,"runs":[0]}""")]                 // run without count
    [InlineData("""{"runs":[0,4],"length":4}""")]               // runs before length
    [InlineData("""{"length":999999999,"runs":[0,999999999]}""")] // above the bound
    [InlineData("""{"length":2,"runs":[0,2],"x":1}""")]         // unknown property
    [InlineData("\"abc\"")]
    public void Rejects_malformed_runs(string json)
    {
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<int[]>(json, Options));
    }

    [Fact]
    public void Territory_is_run_length_encoded_in_the_state_json()
    {
        var sim = TestUtil.NewQuickPlay(seed: 5);
        sim.RunTicks(10);
        var node = JsonNode.Parse(SaveGameSerializer.SerializeStateJson(sim.State))!;
        var territory = node["territorySettlement"]!.AsObject();
        Assert.Equal(sim.Map.TileCount, territory["length"]!.GetValue<int>());
        var loaded = SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State));
        Assert.Equal(sim.State.TerritorySettlement, loaded.TerritorySettlement);
    }

    [Fact]
    public void Format_7_save_with_plain_territory_loads_and_continues_identically()
    {
        var sim = MatchFactory.Create(TestUtil.Content, MatchConfigs.AiOnly(2, seed: 11).Calm());
        for (var i = 0; i < 60 && !sim.State.TerritorySettlement.Any(s => s != 0); i++) sim.RunTicks(SimConstants.TicksPerSecond * 10);
        Assert.Contains(sim.State.TerritorySettlement, s => s != 0);

        // Build a format-7 file by hand: same container, territory as a plain JSON array.
        var node = JsonNode.Parse(SaveGameSerializer.SerializeStateJson(sim.State))!;
        node["territorySettlement"] = new JsonArray(sim.State.TerritorySettlement.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());
        var header = SaveGameSerializer.CreateHeader(sim.State, "old", new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        header.FormatVersion = 7;
        using var ms = new MemoryStream();
        var headerBytes = JsonSerializer.SerializeToUtf8Bytes(header, SaveGameSerializer.JsonOptions);
        ms.Write("IERTSSAV"u8);
        var len = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(len, headerBytes.Length);
        ms.Write(len);
        ms.Write(headerBytes);
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
            gz.Write(System.Text.Encoding.UTF8.GetBytes(node.ToJsonString()));
        ms.Position = 0;

        var (h, state) = SaveGameSerializer.Read(ms, TestUtil.Content);
        Assert.Equal(7, h.FormatVersion);
        Assert.Equal(sim.State.TerritorySettlement, state.TerritorySettlement);
        var loaded = GameSimulation.FromState(TestUtil.Content, state);
        sim.RunTicks(400);
        loaded.RunTicks(400);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Format_6_is_still_rejected()
    {
        var sim = TestUtil.NewQuickPlay();
        var header = SaveGameSerializer.CreateHeader(sim.State, "older", new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        header.FormatVersion = SaveGameSerializer.MinReadableFormatVersion - 1;
        using var ms = new MemoryStream();
        SaveGameSerializer.Write(ms, header, sim.State);
        ms.Position = 0;
        Assert.Equal(SaveErrorKind.UnsupportedVersion, Assert.Throws<SaveGameException>(() => SaveGameSerializer.Read(ms, TestUtil.Content)).Kind);
    }
}
