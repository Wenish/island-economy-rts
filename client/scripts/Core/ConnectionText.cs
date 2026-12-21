using IslandEconomyRTS.Networking;

namespace IslandEconomyRTS.Client.Core;

/// <summary>Player-facing explanations for why a guest connection ended (DD-078).</summary>
public static class ConnectionText
{
    public static string Describe(ClientSession client) => client.State switch
    {
        ClientConnectionState.Rejected => client.RejectReason switch
        {
            RejectReason.ProtocolMismatch or RejectReason.GameVersionMismatch =>
                "Your game version differs from the host's. Both players need the same version.",
            RejectReason.ContentMismatch => "Your game data differs from the host's. Both players need the same version.",
            RejectReason.MatchFull => "There is no free player slot in this match (your slot may have been given away).",
            RejectReason.HandshakeTimeout => "The host did not answer in time.",
            _ => "The host refused the connection." + Detail(client),
        },
        ClientConnectionState.Disconnected => client.DisconnectReason switch
        {
            DisconnectReason.HostShutdown => "The host ended the match.",
            DisconnectReason.Kicked => "You were removed from the match by the host.",
            DisconnectReason.ClientLeft => "You left the match.",
            DisconnectReason.ProtocolError => "The connection broke because of a data error." + Detail(client),
            DisconnectReason.Timeout when client.Latest is null => "Could not reach the host.",
            DisconnectReason.Timeout => "The host stopped responding.",
            _ => "The connection to the host was lost.",
        },
        _ => "",
    };

    private static string Detail(ClientSession client) =>
        string.IsNullOrWhiteSpace(client.StatusDetail) ? "" : $" ({client.StatusDetail})";
}
