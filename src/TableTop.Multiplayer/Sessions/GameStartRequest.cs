using System;

namespace TableTop.Multiplayer.Sessions;

public sealed record GameStartRequest(
    Guid LobbyId,
    long ExpectedLobbyVersion);
