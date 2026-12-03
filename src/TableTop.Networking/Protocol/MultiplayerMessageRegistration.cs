using System;
using TableTop.Multiplayer.Actions;
using TableTop.Multiplayer.Chat;
using TableTop.Multiplayer.Connections;
using TableTop.Multiplayer.Lobbies.Commands;
using TableTop.Multiplayer.Sessions;
using TableTop.Multiplayer.Synchronization;
using TableTop.Networking.Messages;

namespace TableTop.Networking.Protocol;

public static class MultiplayerMessageRegistration
{
    public static MessageTypeRegistry CreateRegistry()
    {
        var registry = new MessageTypeRegistry();

        Register(registry);

        return registry;
    }

    public static void Register(MessageTypeRegistry registry)
    {
        if (registry is null)
            throw new ArgumentNullException(nameof(registry));

        // Connection

        registry.Register<JoinRequest>(MultiplayerMessageTypes.JoinRequest);

        registry.Register<PlayerJoinResult>(MultiplayerMessageTypes.JoinResult);

        registry.Register<PlayerReconnectRequest>(MultiplayerMessageTypes.ReconnectRequest);

        registry.Register<PlayerReconnectResult>(MultiplayerMessageTypes.ReconnectResult);

        registry.Register<HostClosedMessage>(MultiplayerMessageTypes.HostClosed);

        registry.Register<ConnectionAcceptedMessage>(MultiplayerMessageTypes.ConnectionAccepted);

        registry.Register<ReconnectSlotsRequest>(MultiplayerMessageTypes.ReconnectSlotsRequest);

        registry.Register<ReconnectSlotsResult>(MultiplayerMessageTypes.ReconnectSlotsResult);

        // Lobby

        registry.Register<LobbyCommandRequest>(MultiplayerMessageTypes.LobbyCommandRequest);

        registry.Register<LobbyCommandResult>(MultiplayerMessageTypes.LobbyCommandResult);

        registry.Register<LobbyStateMessage>(MultiplayerMessageTypes.LobbyState);

        registry.Register<PlayerKickedMessage>(MultiplayerMessageTypes.PlayerKicked);

        registry.Register<LobbyChatRequest>(MultiplayerMessageTypes.LobbyChatRequest);

        registry.Register<LobbyChatMessage>(MultiplayerMessageTypes.LobbyChatMessage);

        registry.Register<LobbyChatResult>(MultiplayerMessageTypes.LobbyChatResult);

        // Game initialization

        registry.Register<GameStartRequest>(MultiplayerMessageTypes.GameStartRequest);

        registry.Register<GameStartResult>(MultiplayerMessageTypes.GameStartResult);

        registry.Register<GameStartedMessage>(MultiplayerMessageTypes.GameStarted);

        // Actions

        registry.Register<ActionRequest>(MultiplayerMessageTypes.ActionRequest);

        registry.Register<ActionResponse>(MultiplayerMessageTypes.ActionResponse);

        registry.Register<CommittedAction>(MultiplayerMessageTypes.CommittedAction);

        // Synchronization

        registry.Register<HistoryRequest>(MultiplayerMessageTypes.HistoryRequest);

        registry.Register<HistoryResponse>(MultiplayerMessageTypes.HistoryResponse);

        registry.Register<SnapshotRequest>(MultiplayerMessageTypes.SnapshotRequest);

        registry.Register<SnapshotResponse>(MultiplayerMessageTypes.SnapshotResponse);

        // Lifecycle

        registry.Register<SessionLifecycleRequest>(MultiplayerMessageTypes.LifecycleRequest);

        registry.Register<SessionLifecycleResult>(MultiplayerMessageTypes.LifecycleResult);

        registry.Register<SessionLifecycleState>(MultiplayerMessageTypes.LifecycleState);

        // Protocol

        registry.Register<ProtocolErrorMessage>(MultiplayerMessageTypes.ProtocolError);
    }
}
