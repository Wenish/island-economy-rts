using System.Text;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Networking;

/// <summary>Outcome of <see cref="ChatRouter.Route"/>: the line to deliver and its human recipients, or a system
/// reply for the sender only (<see cref="Recipients"/> then contains just the sender).</summary>
public sealed record ChatRoute(ChatMessage Message, IReadOnlyList<int> Recipients);

/// <summary>Someone who can chat: a human player (id = player id) or a lobby member / spectator (id = member id,
/// DD-079). <see cref="Team"/> groups the Team channel; spectators share <see cref="ChatParticipant.SpectatorTeam"/>.</summary>
public readonly record struct ChatParticipant(int Id, int Team)
{
    public const int SpectatorTeam = int.MinValue;
}

/// <summary>Host-side chat rules (DD-078): normalizes text, rate-limits each sender and picks recipients for the
/// All, Team and Private channels. The sender always comes from the session, never from the payload. Chat is
/// session data and never touches the simulation.</summary>
public sealed class ChatRouter(Func<double> clock)
{
    public const int RateLimitMessages = 5;
    public const double RateLimitWindowSeconds = 5;

    private readonly Dictionary<int, Queue<double>> _sent = new();

    /// <summary>Trims, replaces control characters (line breaks included) with spaces, collapses runs of
    /// whitespace, drops invisible format characters and cuts to <see cref="ProtocolConstants.MaxChatChars"/>.</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(Math.Min(text.Length, ProtocolConstants.MaxChatChars));
        var space = false;
        foreach (var rune in text.EnumerateRunes())
        {
            // Invisible format characters (bidi overrides, zero-width) could disguise text; drop them.
            if (Rune.GetUnicodeCategory(rune) == System.Globalization.UnicodeCategory.Format) continue;
            if (Rune.IsControl(rune) || Rune.IsWhiteSpace(rune))
            {
                space = sb.Length > 0;
                continue;
            }
            var needed = rune.Utf16SequenceLength + (space ? 1 : 0);
            if (sb.Length + needed > ProtocolConstants.MaxChatChars) break;
            if (space) sb.Append(' ');
            space = false;
            sb.Append(rune.ToString());
        }
        return sb.ToString();
    }

    /// <summary>Routes one line from <paramref name="senderId"/>. Returns null when there is nothing to send
    /// (empty text).</summary>
    public ChatRoute? Route(GameState state, int senderId, ChatChannel channel, int targetId, string? text) =>
        Route(Humans(state), senderId, channel, targetId, text);

    /// <summary>Routes one line among <paramref name="participants"/>. Returns null when there is nothing to send
    /// (empty text) or the sender is not a participant.</summary>
    public ChatRoute? Route(IReadOnlyList<ChatParticipant> participants, int senderId, ChatChannel channel, int targetId, string? text)
    {
        var normalized = Normalize(text);
        if (normalized.Length == 0) return null;
        var senderIndex = IndexOf(participants, senderId);
        if (senderIndex < 0) return null;
        var sender = participants[senderIndex];
        if (!TryConsume(senderId)) return Reply(senderId, "You are sending messages too fast. Wait a moment.");

        switch (channel)
        {
            case ChatChannel.All:
                return new(new ChatMessage(senderId, ChatChannel.All, 0, normalized), participants.Select(p => p.Id).ToList());
            case ChatChannel.Team:
                var team = participants.Where(p => p.Team == sender.Team).Select(p => p.Id).ToList();
                if (team.Count < 2)
                    return Reply(senderId, sender.Team == ChatParticipant.SpectatorTeam
                        ? "There are no other spectators. Use All or a private message."
                        : "You have no teammates. Use All or a private message.");
                return new(new ChatMessage(senderId, ChatChannel.Team, 0, normalized), team);
            case ChatChannel.Private:
                if (targetId == senderId) return Reply(senderId, "You cannot send a private message to yourself.");
                if (IndexOf(participants, targetId) < 0) return Reply(senderId, "Private messages can only go to people in this session.");
                return new(new ChatMessage(senderId, ChatChannel.Private, targetId, normalized), [senderId, targetId]);
            default:
                return Reply(senderId, "Unknown chat channel.");
        }
    }

    /// <summary>A system line (sender 0) for every human player.</summary>
    public static ChatRoute SystemLine(GameState state, string text) => SystemLine(Humans(state), text);

    /// <summary>A system line (sender 0) for every participant.</summary>
    public static ChatRoute SystemLine(IReadOnlyList<ChatParticipant> participants, string text) =>
        new(new ChatMessage(0, ChatChannel.All, 0, Normalize(text)), participants.Select(p => p.Id).ToList());

    /// <summary>Every human player of the match, in id order.</summary>
    public static List<ChatParticipant> Humans(GameState state) =>
        state.Players.Values.Where(p => p.Kind == PlayerKind.Human).OrderBy(p => p.Id).Select(p => new ChatParticipant(p.Id, p.Team)).ToList();

    private static int IndexOf(IReadOnlyList<ChatParticipant> participants, int id)
    {
        for (var i = 0; i < participants.Count; i++)
            if (participants[i].Id == id) return i;
        return -1;
    }

    public void Forget(int playerId) => _sent.Remove(playerId);

    private static ChatRoute Reply(int playerId, string text) =>
        new(new ChatMessage(0, ChatChannel.Private, playerId, text), [playerId]);

    private bool TryConsume(int playerId)
    {
        var now = clock();
        if (!_sent.TryGetValue(playerId, out var times)) _sent[playerId] = times = new Queue<double>();
        while (times.Count > 0 && now - times.Peek() >= RateLimitWindowSeconds) times.Dequeue();
        if (times.Count >= RateLimitMessages) return false;
        times.Enqueue(now);
        return true;
    }
}
