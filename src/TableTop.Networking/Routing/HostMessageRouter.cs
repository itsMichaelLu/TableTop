using System;
using System.Collections.Generic;
using TableTop.Multiplayer.Actions;
using TableTop.Multiplayer.Chat;
using TableTop.Multiplayer.Connections;
using TableTop.Multiplayer.Hosting;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Commands;
using TableTop.Multiplayer.Sessions;
using TableTop.Multiplayer.Synchronization;
using TableTop.Networking.Messages;

namespace TableTop.Networking.Routing;

public sealed class HostMessageRouter
{
    private readonly MultiplayerHost _host;

    private readonly object _sync = new();

    public HostMessageRouter(MultiplayerHost host)
    {
        _host = host
            ?? throw new ArgumentNullException(nameof(host));
    }

    public IReadOnlyList<OutgoingMessage> Route(ClientId clientId, object message)
    {
        if (message is null)
            throw new ArgumentNullException(nameof(message));

        lock (_sync)
        {
            if (_host.IsClosed)
            {
                return
                [
                    OutgoingMessage.ToClient(clientId, new HostClosedMessage("The host has closed."))
                ];
            }

            return message switch
            {
                JoinRequest request =>
                    RouteJoin(clientId, request),

                PlayerReconnectRequest request =>
                    RouteReconnect(clientId, request),

                LobbyCommandRequest request =>
                    RouteLobbyCommand(clientId, request),

                GameStartRequest request =>
                    RouteGameStart(clientId, request),

                ActionRequest request =>
                    RouteAction(clientId, request),

                HistoryRequest request =>
                    RouteHistory(clientId, request),

                SnapshotRequest request =>
                    RouteSnapshot(clientId, request),

                SessionLifecycleRequest request =>
                    RouteLifecycle(clientId, request),

                LobbyChatRequest request =>
                    RouteChatRequest(clientId, request),

                ReconnectSlotsRequest request =>
                    new[]
                    {
                        OutgoingMessage.ToClient(clientId, _host.GetReconnectableSlots(request))
                    },

                _ =>
                [
                    OutgoingMessage.ToClient(clientId, new ProtocolErrorMessage("The message is not a valid client request."))
                ]
            };
        }
    }

    public IReadOnlyList<OutgoingMessage> Disconnect(ClientId clientId)
    {
        lock (_sync)
        {
            var result = _host.Disconnect(clientId);

            if (!result.IsSuccess)
                return Array.Empty<OutgoingMessage>();

            if (result.WasHost)
            {
                return
                [
                    OutgoingMessage.Broadcast(new HostClosedMessage("The host disconnected."))
                ];
            }

            var lobby = OutgoingMessage.Broadcast(new LobbyStateMessage(_host.CaptureLobbyState()));
            return result.SessionState is { } state
                ? [lobby, OutgoingMessage.Broadcast(state)]
                : [lobby];
        }
    }

    #region Admission and Lobby Routing

    private IReadOnlyList<OutgoingMessage> RouteJoin(ClientId clientId, JoinRequest request)
    {
        var result = _host.Join(clientId, request.DisplayName, request.Password);

        if (!result.IsSuccess)
        {
            return
            [
                OutgoingMessage.ToClient(clientId, result)
            ];
        }

        return
        [
            OutgoingMessage.ToClient(clientId, result),

            OutgoingMessage.BroadcastExcept(clientId, new LobbyStateMessage(_host.CaptureLobbyState()))
        ];
    }

    private IReadOnlyList<OutgoingMessage> RouteReconnect(ClientId clientId, PlayerReconnectRequest request)
    {
        var result = _host.Reconnect(clientId, request);

        if (!result.IsSuccess)
        {
            return
            [
                OutgoingMessage.ToClient(clientId, result)
            ];
        }

        return
        [
            OutgoingMessage.ToClient(clientId, result),

            OutgoingMessage.BroadcastExcept(clientId, new LobbyStateMessage(_host.CaptureLobbyState()))
        ];
    }

    private IReadOnlyList<OutgoingMessage> RouteLobbyCommand(ClientId clientId, LobbyCommandRequest request)
    {
        var result = _host.ReceiveLobbyCommand(clientId, request);

        // A payload request is read-only and is addressed only to its requester.
        if (request.Command == LobbyCommand.RequestGameConfiguration)
            return [OutgoingMessage.ToClient(clientId, result)];

        if (!result.IsSuccess)
        {
            return
            [
                OutgoingMessage.ToClient(clientId, result)
            ];
        }

        return
        [
            OutgoingMessage.ToClient(clientId, result),

            OutgoingMessage.BroadcastExcept(clientId, new LobbyStateMessage(_host.CaptureLobbyState()))
        ];
    }

    #endregion

    #region Game and Synchronization Routing

    private IReadOnlyList<OutgoingMessage> RouteGameStart(ClientId clientId, GameStartRequest request)
    {
        var result = _host.StartGame(clientId, request);

        if (!result.IsSuccess)
        {
            return
            [
                OutgoingMessage.ToClient(clientId, result)
            ];
        }

        return
        [
            OutgoingMessage.ToClient(clientId, result),

            OutgoingMessage.BroadcastExcept(clientId, new GameStartedMessage(result.SessionState!)),

            OutgoingMessage.BroadcastExcept(clientId, new LobbyStateMessage(result.LobbyState!))
        ];
    }

    private IReadOnlyList<OutgoingMessage> RouteAction(ClientId clientId, ActionRequest request)
    {
        var dispatch = _host.ReceiveActionRequest(clientId, request);

        if (dispatch.Broadcast is not { } committed)
        {
            return
            [
                OutgoingMessage.ToClient(dispatch.RecipientClientId, dispatch.Response)
            ];
        }

        var response = OutgoingMessage.ToClient(dispatch.RecipientClientId, dispatch.Response);
        var broadcast = OutgoingMessage.Broadcast(committed);
        return dispatch.LifecycleState is { } state
            ? [response, broadcast, OutgoingMessage.Broadcast(state)]
            : [response, broadcast];
    }

    private IReadOnlyList<OutgoingMessage> RouteHistory(ClientId clientId, HistoryRequest request)
    {
        try
        {
            var response = _host.ReceiveHistoryRequest(clientId, request);

            return
            [
                OutgoingMessage.ToClient(clientId, response)
            ];
        }
        catch (Exception exception)
            when (exception is InvalidOperationException
                || exception is ArgumentException)
        {
            return
            [
                OutgoingMessage.ToClient(clientId, new ProtocolErrorMessage("The history request could not be processed."))
            ];
        }
    }

    private IReadOnlyList<OutgoingMessage> RouteSnapshot(ClientId clientId, SnapshotRequest request)
    {
        try
        {
            var response = _host.ReceiveSnapshotRequest(clientId, request);

            return
            [
                OutgoingMessage.ToClient(clientId, response)
            ];
        }
        catch (Exception exception)
            when (exception is InvalidOperationException
                || exception is ArgumentException)
        {
            return
            [
                OutgoingMessage.ToClient(clientId, new ProtocolErrorMessage("The snapshot request could not be processed."))
            ];
        }
    }

    private IReadOnlyList<OutgoingMessage> RouteLifecycle(ClientId clientId, SessionLifecycleRequest request)
    {
        var result = _host.ReceiveLifecycleRequest(clientId, request);

        if (!result.IsSuccess)
        {
            return
            [
                OutgoingMessage.ToClient(clientId, result)
            ];
        }

        return
        [
            OutgoingMessage.ToClient(clientId, result),

            OutgoingMessage.BroadcastExcept(clientId, result.State!),

            OutgoingMessage.Broadcast(new LobbyStateMessage(_host.CaptureLobbyState()))
        ];
    }

    private IReadOnlyList<OutgoingMessage> RouteChatRequest(ClientId clientId, LobbyChatRequest request)
    {
        var result = _host.ReceiveChatRequest(clientId, request);

        if (!result.IsSuccess)
        {
            return new[]
            {
            OutgoingMessage.ToClient(clientId, result)
        };
        }

        return new[]
        {
        OutgoingMessage.Broadcast(result.Message!)
    };
    }

    #endregion
}
