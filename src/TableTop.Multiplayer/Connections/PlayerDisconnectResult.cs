using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Sessions;

namespace TableTop.Multiplayer.Connections;

public sealed record PlayerDisconnectResult(
    bool IsSuccess,
    LobbyPlayerId? PlayerId,
    bool WasHost,
    bool CanReconnect,
    LobbyState? LobbyState,
    SessionLifecycleState? SessionState);
