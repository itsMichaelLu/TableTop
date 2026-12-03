namespace TableTop.Networking.Protocol;

public static class MultiplayerMessageTypes
{
    // Connection

    public const string JoinRequest = "connection.join.request";

    public const string JoinResult = "connection.join.result";

    public const string ReconnectRequest = "connection.reconnect.request";

    public const string ReconnectResult = "connection.reconnect.result";

    public const string HostClosed = "connection.host-closed";

    public const string ConnectionAccepted = "connection.accepted";

    public const string ReconnectSlotsRequest = "connection.reconnect.slots.request";

    public const string ReconnectSlotsResult = "connection.reconnect.slots.result";

    // Lobby

    public const string LobbyCommandRequest = "lobby.command.request";

    public const string LobbyCommandResult = "lobby.command.result";

    public const string LobbyState = "lobby.state";

    public const string PlayerKicked = "lobby.player.kicked";

    public const string LobbyChatRequest = "lobby.chat.request";

    public const string LobbyChatMessage = "lobby.chat.message";

    public const string LobbyChatResult = "lobby.chat.result";

    // Game initialization

    public const string GameStartRequest = "game.start.request";

    public const string GameStartResult = "game.start.result";

    public const string GameStarted = "game.started";

    // Actions

    public const string ActionRequest = "game.action.request";

    public const string ActionResponse = "game.action.response";

    public const string CommittedAction = "game.action.committed";

    // Synchronization

    public const string HistoryRequest = "game.history.request";

    public const string HistoryResponse = "game.history.response";

    public const string SnapshotRequest = "game.snapshot.request";

    public const string SnapshotResponse = "game.snapshot.response";

    // Lifecycle

    public const string LifecycleRequest = "game.lifecycle.request";

    public const string LifecycleResult = "game.lifecycle.result";

    public const string LifecycleState = "game.lifecycle.state";

    // Protocol

    public const string ProtocolError = "protocol.error";
}
