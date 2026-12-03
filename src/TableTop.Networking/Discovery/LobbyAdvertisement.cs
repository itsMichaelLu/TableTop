using System;

namespace TableTop.Networking.Discovery;

public sealed record LobbyAdvertisement(
    Guid LobbyId,
    string LobbyName,
    string GameTypeId,
    string HostDisplayName,
    string TransportId,
    int GamePort,
    int GameProtocolVersion,
    int ConnectedPlayerCount,
    int MaximumPlayerCount,
    bool HasActiveGame,
    bool RequiresPassword,
    bool AllowsJoining,
    bool AllowsReconnecting,
    int ReconnectablePlayerCount)
{
    public bool IsValid()
    {
        return LobbyId != Guid.Empty

            && IsValidText(LobbyName, 64)

            && IsValidText(GameTypeId, 64)

            && IsValidText(HostDisplayName, 64)

            && IsValidText(TransportId, 32)

            && GamePort is >= 1 and <= 65535

            && GameProtocolVersion >= 1

            && MaximumPlayerCount >= 1

            && ConnectedPlayerCount >= 1

            && ConnectedPlayerCount <= MaximumPlayerCount

            && ReconnectablePlayerCount >= 0

            && ReconnectablePlayerCount
                <= MaximumPlayerCount - ConnectedPlayerCount

            && (!AllowsJoining
                || (!HasActiveGame
                    && ConnectedPlayerCount < MaximumPlayerCount))

            && AllowsReconnecting
                == (HasActiveGame
                    && ReconnectablePlayerCount > 0)

            && (HasActiveGame
                || ReconnectablePlayerCount == 0);
    }

    private static bool IsValidText(string? value, int maximumLength)
    {
        return !string.IsNullOrWhiteSpace(value)
            && value.Length <= maximumLength;
    }
}
