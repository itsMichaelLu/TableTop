using System;

namespace TableTop.Networking.Discovery;

public sealed record LobbyDiscoveryResponse(
    string ProtocolIdentifier,
    int ProtocolVersion,
    Guid RequestId,
    LobbyAdvertisement Advertisement);
