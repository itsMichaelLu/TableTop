using System;

namespace TableTop.Networking.Discovery;

public sealed record LobbyDiscoveryRequest(
    string ProtocolIdentifier,
    int ProtocolVersion,
    Guid RequestId);
