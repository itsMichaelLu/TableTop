using System;

namespace TableTop.Multiplayer.Connections;

public sealed record ReconnectSlotsRequest(
    Guid LobbyId,
    string? Password = null);
