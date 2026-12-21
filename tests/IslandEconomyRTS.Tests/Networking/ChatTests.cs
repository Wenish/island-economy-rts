using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Tests.Networking;

/// <summary>DD-078 chat: normalization, rate limit, channel routing and delivery through host and client sessions.</summary>
public class ChatTests
{
    private static GameState FourPlayers()
    {
        var state = GameSimulation.CreateNew(TestUtil.Content, TestUtil.TwoHumans(multiplayer: true)).State;
        state.Players[1].Team = 1;
        state.Players[2].Team = 2;
        state.Players[3] = new PlayerState { Id = 3, Name = "Ally", Kind = PlayerKind.Human, Team = 1 };
        state.Players[4] = new PlayerState { Id = 4, Name = "Bot", Kind = PlayerKind.Ai, Team = 1 };
        return state;
    }

    [Fact]
    public void Normalize_trims_strips_controls_and_caps_length()
    {
        Assert.Equal("hello world", ChatRouter.Normalize("  hello\n\t\u0007 world \r\n"));
        Assert.Equal("", ChatRouter.Normalize(" \n\u0000 "));
        Assert.Equal("ab", ChatRouter.Normalize("a\u202Eb"));
        Assert.Equal(ProtocolConstants.MaxChatChars, ChatRouter.Normalize(new string('x', 500)).Length);
        var emoji = ChatRouter.Normalize(new string('x', ProtocolConstants.MaxChatChars - 1) + "😀");
        Assert.Equal(ProtocolConstants.MaxChatChars - 1, emoji.Length);
    }

    [Fact]
    public void All_reaches_every_human_but_not_ai()
    {
        var route = new ChatRouter(() => 0).Route(FourPlayers(), 2, ChatChannel.All, 0, "hi")!;
        Assert.Equal(new ChatMessage(2, ChatChannel.All, 0, "hi"), route.Message);
        Assert.Equal([1, 2, 3], route.Recipients);
    }

    [Fact]
    public void Team_reaches_human_teammates_only()
    {
        var router = new ChatRouter(() => 0);
        var route = router.Route(FourPlayers(), 1, ChatChannel.Team, 0, "attack")!;
        Assert.Equal(ChatChannel.Team, route.Message.Channel);
        Assert.Equal([1, 3], route.Recipients);

        var alone = router.Route(FourPlayers(), 2, ChatChannel.Team, 0, "anyone?")!;
        Assert.Equal(0, alone.Message.SenderPlayerId);
        Assert.Equal([2], alone.Recipients);
        Assert.Contains("no teammates", alone.Message.Text);
    }

    [Fact]
    public void Private_reaches_target_and_sender_and_refuses_invalid_targets()
    {
        var router = new ChatRouter(() => 0);
        var route = router.Route(FourPlayers(), 2, ChatChannel.Private, 3, "psst")!;
        Assert.Equal(new ChatMessage(2, ChatChannel.Private, 3, "psst"), route.Message);
        Assert.Equal([2, 3], route.Recipients);

        foreach (var target in new[] { 2, 4, 99 })
        {
            var refused = router.Route(FourPlayers(), 2, ChatChannel.Private, target, "x")!;
            Assert.Equal(0, refused.Message.SenderPlayerId);
            Assert.Equal([2], refused.Recipients);
        }
    }

    [Fact]
    public void Rate_limit_allows_five_lines_per_five_seconds()
    {
        var now = 0.0;
        var router = new ChatRouter(() => now);
        var state = FourPlayers();
        for (var i = 0; i < ChatRouter.RateLimitMessages; i++)
            Assert.Equal(1, router.Route(state, 1, ChatChannel.All, 0, $"m{i}")!.Message.SenderPlayerId);
        var limited = router.Route(state, 1, ChatChannel.All, 0, "spam")!;
        Assert.Equal(0, limited.Message.SenderPlayerId);
        Assert.Equal([1], limited.Recipients);
        Assert.Equal(2, router.Route(state, 2, ChatChannel.All, 0, "other player")!.Message.SenderPlayerId);
        now = ChatRouter.RateLimitWindowSeconds;
        Assert.Equal(1, router.Route(state, 1, ChatChannel.All, 0, "again")!.Message.SenderPlayerId);
    }

    [Fact]
    public void Empty_text_and_unknown_sender_send_nothing()
    {
        var router = new ChatRouter(() => 0);
        Assert.Null(router.Route(FourPlayers(), 1, ChatChannel.All, 0, "  \n "));
        Assert.Null(router.Route(FourPlayers(), 42, ChatChannel.All, 0, "ghost"));
    }

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Chat_flows_between_host_and_client_with_sender_from_the_session(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var sim = GameSimulation.CreateNew(TestUtil.Content, TestUtil.TwoHumans(multiplayer: true));
        var host = net.NewHost(sim);
        var client = net.Join(host);
        Assert.Equal(2, client.PlayerId);

        Assert.True(client.SendChat(ChatChannel.All, 0, "  hello host \n"));
        var hostLines = new List<ChatMessage>();
        SessionHarness.PumpUntil(() => { hostLines.AddRange(host.DrainLocalChat().Where(c => c.SenderPlayerId != 0)); return hostLines.Count > 0; },
            host.Poll, client.Poll);
        Assert.Equal(new ChatMessage(2, ChatChannel.All, 0, "hello host"), Assert.Single(hostLines));

        host.SendLocalChat(ChatChannel.Private, 2, "just you");
        var clientLines = new List<ChatMessage>();
        SessionHarness.PumpUntil(() => { clientLines.AddRange(client.DrainChat().Where(c => c.SenderPlayerId == 1)); return clientLines.Count > 0; },
            host.Poll, client.Poll);
        Assert.Equal(new ChatMessage(1, ChatChannel.Private, 2, "just you"), Assert.Single(clientLines));
        Assert.Contains(host.DrainLocalChat(), c => c.Text == "just you");

        host.PostSystemChat("Game paused");
        SessionHarness.PumpUntil(() => client.DrainChat().Any(c => c is { SenderPlayerId: 0, Text: "Game paused" }), host.Poll, client.Poll);
    }
}
