using System;
using TableTop.Multiplayer.Actions;
using TableTop.Multiplayer.Chat;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Connections;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Commands;
using TableTop.Multiplayer.Sessions;
using TableTop.Multiplayer.Synchronization;
using TableTop.Networking.Messages;

namespace TableTop.Networking.Routing;

public sealed class ClientMessageRouter
{
    private readonly MultiplayerClient _client;

    public string? LastErrorMessage { get; private set; }

    public ClientMessageRouter(MultiplayerClient client)
    {
        _client = client
            ?? throw new ArgumentNullException(nameof(client));
    }

    public bool Route(ClientId connectionClientId, object message)
    {
        if (message is null)
            throw new ArgumentNullException(nameof(message));

        switch (message)
        {
            case PlayerJoinResult result:

                LastErrorMessage = result.ErrorMessage;

                return _client.ReceiveJoinResult(result);

            case PlayerReconnectResult result:

                LastErrorMessage = result.ErrorMessage;

                return _client.ReceiveReconnectResult(connectionClientId, result);

            case LobbyCommandResult result:

                LastErrorMessage = result.ErrorMessage;

                return _client.ReceiveLobbyCommandResult(result);

            case LobbyStateMessage state:

                return _client.ReceiveLobbyState(state.State);

            case LobbyChatMessage chatMessage:

                return _client.ReceiveChatMessage(chatMessage);

            case LobbyChatResult chatResult:

                LastErrorMessage = chatResult.ErrorMessage;

                return chatResult.IsSuccess;

            case PlayerKickedMessage kicked:

                LastErrorMessage = kicked.Reason;

                _client.Reset();

                return true;

            case GameStartResult result:

                LastErrorMessage = result.ErrorMessage;

                return _client.ReceiveGameStartResult(result);

            case GameStartedMessage started:

                return _client.ReceiveGameStarted(started.State);

            case ActionResponse response:

                LastErrorMessage = response.Result.ErrorMessage;

                _client.ReceiveActionResponse(response);

                return true;

            case CommittedAction committed:

                _client.ReceiveCommittedAction(committed);

                return true;

            case HistoryResponse response:

                _client.ReceiveHistoryResponse(response);

                return true;

            case SnapshotResponse response:

                _client.ReceiveSnapshotResponse(response);

                return true;

            case SessionLifecycleResult result:

                LastErrorMessage = result.ErrorMessage;

                return _client.ReceiveLifecycleResult(result);

            case SessionLifecycleState state:

                return _client.ReceiveLifecycleState(state);

            case HostClosedMessage closed:

                LastErrorMessage = closed.Reason;

                _client.NotifyHostClosed();

                return true;

            case ProtocolErrorMessage error:

                LastErrorMessage = error.ErrorMessage;

                return false;

            default:

                LastErrorMessage = "The message is not a valid host response.";

                return false;
        }
    }

    public void NotifyDisconnected()
    {
        _client.NotifyDisconnected();
    }

    public void ClearError()
    {
        LastErrorMessage = null;
    }
}
