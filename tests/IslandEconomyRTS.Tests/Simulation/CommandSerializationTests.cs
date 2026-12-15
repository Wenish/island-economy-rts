using IslandEconomyRTS.Simulation.Commands;

namespace IslandEconomyRTS.Tests.Simulation;

public class CommandSerializationTests
{
    [Fact]
    public void SetGameSpeed_RoundTripsPolymorphically()
    {
        IGameCommand cmd = new SetGameSpeedCommand(4);
        var json = CommandSerializer.Serialize(cmd);
        Assert.Contains("\"$type\":\"setGameSpeed\"", json);
        var back = CommandSerializer.Deserialize(json);
        Assert.Equal(cmd, back);
    }

    [Fact]
    public void UnknownType_Fails()
    {
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => CommandSerializer.Deserialize("{\"$type\":\"nope\"}"));
    }

    [Fact]
    public void AllCommandsHaveUniqueTypeIds()
    {
        var ids = CommandSerializer.CommandTypes.Select(c => c.TypeId).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Contains("setGameSpeed", ids);
    }
}
