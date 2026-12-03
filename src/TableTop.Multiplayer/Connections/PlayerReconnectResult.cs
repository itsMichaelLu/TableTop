using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Sessions;

namespace TableTop.Multiplayer.Connections;

public sealed record PlayerReconnectResult(
    bool IsSuccess,
    LobbyPlayerId? PlayerId,
    LobbyState? LobbyState,
    SessionLifecycleState? SessionState,
    string? ErrorMessage,
    GameSessionState? GameState = null);
