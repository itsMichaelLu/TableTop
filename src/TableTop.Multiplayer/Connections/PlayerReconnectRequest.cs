using System;
using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Connections;

public sealed record PlayerReconnectRequest(
    Guid LobbyId,
    Guid SessionId,
    LobbyPlayerId PlayerId,
    string? Password = null);
