using System;
using System.Net;

namespace TableTop.Networking.Discovery;

public sealed record DiscoveredLobby(
    LobbyAdvertisement Advertisement,
    IPAddress Address,
    DateTimeOffset LastSeenUtc)
{
    public Guid LobbyId => Advertisement.LobbyId;

    public IPEndPoint GameEndpoint
        => new(Address, Advertisement.GamePort);
}
