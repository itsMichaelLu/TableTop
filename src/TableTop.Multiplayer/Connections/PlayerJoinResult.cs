using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies;

namespace TableTop.Multiplayer.Connections;

public sealed record PlayerJoinResult(
    bool IsSuccess,
    LobbyPlayerId? PlayerId,
    LobbyState? LobbyState,
    string? ErrorMessage);
