using System;
using System.Collections.Generic;
using System.Linq;
using TableTop.Core;
using TableTop.Core.Identifiers;
using TableTop.Multiplayer.Actions;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Hosting;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Multiplayer.Sessions;
using TableTop.Networking.Messages;
using TableTop.Networking.Protocol;
using TableTop.Networking.Routing;
using TableTop.Networking.Serialization;
using TableTop.Persistence.Serialization;
using TicTacToe.Actions;
using TicTacToe.Multiplayer.Adapters;
using TicTacToe.Persistence;
using Xunit;

namespace TicTacToe.Tests;

public sealed class TicTacToeNetworkProtocolTests
{
    private sealed class TestNetwork
    {
        private sealed record ClientConnection(
            MultiplayerClient Client,
            ClientMessageRouter Router,
            MultiplayerMessageSerializer Serializer);

        private readonly Dictionary<
            ClientId,
            ClientConnection> _connections = new();

        private readonly MultiplayerMessageSerializer
            _hostSerializer = CreateSerializer();

        private readonly HostMessageRouter _hostRouter;

        public MultiplayerHost Host { get; }

        public MultiplayerClient FirstClient { get; }

        public MultiplayerClient SecondClient { get; }

        public int TransmittedMessageCount
        {
            get;
            private set;
        }

        public TestNetwork()
        {
            FirstClient = CreateClient();

            SecondClient = CreateClient();

            var configuration = new LobbyConfiguration(
            [
                new PlayerSlotDefinition(
                    new PlayerSlotId(0),
                    "Player One"),

                new PlayerSlotDefinition(
                    new PlayerSlotId(1),
                    "Player Two")
            ]);

            Host = new MultiplayerHost(
                configuration,
                "Host",
                FirstClient.ClientId,
                () => new TicTacToeGameController(),
                (controller, lobby) =>
                    new TicTacToeMultiplayerAdapter(
                        (TicTacToeGameController)controller,
                        lobby));

            _hostRouter = new HostMessageRouter(Host);

            FirstClient.EnterLobby(
                Host.HostPlayerId,
                Host.CaptureLobbyState());

            RegisterConnection(
                FirstClient,
                FirstClient.ClientId);

            RegisterConnection(
                SecondClient,
                SecondClient.ClientId);

            Send(
                SecondClient.ClientId,
                new JoinRequest("Guest"));

            Assert.True(SecondClient.IsConnected);
        }

        private static MultiplayerMessageSerializer
            CreateSerializer()
        {
            var registry = new GameDataTypeRegistry();

            TicTacToePersistenceRegistration.Register(
                registry);

            return new MultiplayerMessageSerializer(
                MultiplayerMessageRegistration
                    .CreateRegistry(),
                registry);
        }

        public static MultiplayerClient CreateClient()
        {
            return new MultiplayerClient(
                ClientId.New(),
                () => new TicTacToeGameController(),
                (controller, mappings) =>
                    new TicTacToeMultiplayerAdapter(
                        (TicTacToeGameController)controller,
                        mappings));
        }

        private void RegisterConnection(
            MultiplayerClient client,
            ClientId clientId)
        {
            _connections.Add(
                clientId,
                new ClientConnection(
                    client,
                    new ClientMessageRouter(client),
                    CreateSerializer()));
        }

        public void Send(
            ClientId senderId,
            object message)
        {
            var sender = _connections[senderId];

            // Client serializes its request.

            var bytes = sender.Serializer.Serialize(
                message);

            TransmittedMessageCount++;

            // Host deserializes the request.

            var decoded = _hostSerializer.Deserialize(
                bytes);

            var outgoing = _hostRouter.Route(
                senderId,
                decoded);

            Deliver(outgoing);
        }

        private void Deliver(
            IReadOnlyList<OutgoingMessage> outgoing)
        {
            foreach (var dispatch in outgoing)
            {
                var recipients = _connections
                    .Where(connection =>
                        dispatch.Audience switch
                        {
                            MessageAudience.Client =>
                                connection.Key
                                    == dispatch.ClientId,

                            MessageAudience.AllClients =>
                                connection.Value.Client
                                    .IsConnected,

                            MessageAudience.AllExceptClient =>
                                connection.Key
                                    != dispatch.ClientId
                                && connection.Value.Client
                                    .IsConnected,

                            _ => false
                        })
                    .ToArray();

                var bytes = _hostSerializer.Serialize(
                    dispatch.Message);

                foreach (var recipient in recipients)
                {
                    TransmittedMessageCount++;

                    var decoded =
                        recipient.Value.Serializer
                            .Deserialize(bytes);

                    recipient.Value.Router.Route(
                        recipient.Key,
                        decoded);
                }
            }
        }

        public void StartGame()
        {
            Send(
                FirstClient.ClientId,
                FirstClient.CreateAssignSlotRequest(
                    new PlayerSlotId(0)));

            Send(
                SecondClient.ClientId,
                SecondClient.CreateAssignSlotRequest(
                    new PlayerSlotId(1)));

            Send(
                FirstClient.ClientId,
                FirstClient.CreateSetReadyRequest(true));

            Send(
                SecondClient.ClientId,
                SecondClient.CreateSetReadyRequest(true));

            Assert.True(FirstClient.CanStart);

            Send(
                FirstClient.ClientId,
                FirstClient.CreateStartGameRequest());

            Assert.True(FirstClient.HasActiveGame);
            Assert.True(SecondClient.HasActiveGame);
        }

        public void Play(
            MultiplayerClient client,
            int position)
        {
            var result = client.SubmitAction(
                new PlaceMarkAction(
                    client.LocalGamePlayerId!.Value,
                    new PositionId(position)));

            Assert.True(result.IsSuccess);

            Send(
                client.ClientId,
                result.Request!);

            Assert.False(client.HasPendingAction);
        }

        public void Lifecycle(
            SessionLifecycleCommand command)
        {
            Send(
                FirstClient.ClientId,
                FirstClient.CreateLifecycleRequest(
                    command));
        }

        public void Disconnect(
            MultiplayerClient client)
        {
            var clientId = client.ClientId;

            var connection = _connections[clientId];

            _connections.Remove(clientId);

            connection.Router.NotifyDisconnected();

            Deliver(
                _hostRouter.Disconnect(clientId));
        }

        public void Reconnect(
            MultiplayerClient client)
        {
            var request =
                client.CreateReconnectRequest();

            var newClientId = ClientId.New();

            RegisterConnection(
                client,
                newClientId);

            Send(
                newClientId,
                request);

            Assert.True(client.IsConnected);
        }

        public void AssertSynchronized()
        {
            var hostState = Host.CaptureGameState(
                FirstClient.ClientId);

            var authoritative =
                new TicTacToeGameController();

            authoritative.RestoreSnapshot(
                hostState.Snapshot);

            foreach (var client in new[]
            {
                FirstClient,
                SecondClient
            })
            {
                Assert.True(client.IsSynchronized);

                var confirmed =
                    (TicTacToeGameController)
                        client.ConfirmedController!;

                var predicted =
                    (TicTacToeGameController)
                        client.PredictedController!;

                Assert.Equal(
                    authoritative.Revision,
                    confirmed.Revision);

                Assert.Equal(
                    authoritative.Revision,
                    predicted.Revision);

                Assert.Equal(
                    authoritative.Status,
                    confirmed.Status);

                Assert.Equal(
                    authoritative.WinnerPlayerId,
                    confirmed.WinnerPlayerId);

                Assert.Equal(
                    authoritative.IsDraw,
                    confirmed.IsDraw);

                for (var i = 0; i < 9; i++)
                {
                    var position = new PositionId(i);

                    Assert.Equal(
                        authoritative.GetMarkAt(position),
                        confirmed.GetMarkAt(position));

                    Assert.Equal(
                        authoritative.GetMarkAt(position),
                        predicted.GetMarkAt(position));
                }
            }
        }
    }

    [Fact]
    public void Protocol_JoinAndStartGame()
    {
        var network = new TestNetwork();

        network.StartGame();

        Assert.NotEqual(
            network.FirstClient.LocalGamePlayerId,
            network.SecondClient.LocalGamePlayerId);

        network.AssertSynchronized();

        Assert.True(
            network.TransmittedMessageCount > 0);
    }

    [Fact]
    public void Protocol_CompleteGame()
    {
        var network = new TestNetwork();

        network.StartGame();

        network.Play(network.FirstClient, 0);
        network.Play(network.SecondClient, 3);

        network.Play(network.FirstClient, 1);
        network.Play(network.SecondClient, 4);

        network.Play(network.FirstClient, 2);

        Assert.Equal(
            GameStatus.Finished,
            network.FirstClient
                .ConfirmedController!.Status);

        Assert.Equal(
            GameStatus.Finished,
            network.SecondClient
                .ConfirmedController!.Status);

        network.AssertSynchronized();
    }

    [Fact]
    public void Protocol_PauseAndResume()
    {
        var network = new TestNetwork();

        network.StartGame();

        network.Play(network.FirstClient, 0);

        network.Lifecycle(
            SessionLifecycleCommand.Pause);

        Assert.Equal(
            GameStatus.Paused,
            network.FirstClient
                .ConfirmedController!.Status);

        Assert.Equal(
            GameStatus.Paused,
            network.SecondClient
                .ConfirmedController!.Status);

        network.Lifecycle(
            SessionLifecycleCommand.Resume);

        network.Play(network.SecondClient, 4);

        network.AssertSynchronized();
    }

    [Fact]
    public void Protocol_Rematch()
    {
        var network = new TestNetwork();

        network.StartGame();

        network.Play(network.FirstClient, 0);
        network.Play(network.SecondClient, 3);

        network.Play(network.FirstClient, 1);
        network.Play(network.SecondClient, 4);

        network.Play(network.FirstClient, 2);

        var previousRound =
            network.FirstClient.RoundId;

        network.Lifecycle(
            SessionLifecycleCommand.Rematch);

        Assert.NotEqual(
            previousRound,
            network.FirstClient.RoundId);

        Assert.Equal(
            0L,
            network.FirstClient.ConfirmedRevision);

        network.Play(network.FirstClient, 4);

        network.AssertSynchronized();
    }

    [Fact]
    public void Protocol_Reconnect()
    {
        var network = new TestNetwork();

        network.StartGame();

        var originalPlayerId =
            network.SecondClient.LocalPlayerId;

        var originalGamePlayerId =
            network.SecondClient.LocalGamePlayerId;

        network.Disconnect(
            network.SecondClient);

        network.Play(network.FirstClient, 0);

        network.Reconnect(
            network.SecondClient);

        Assert.Equal(
            originalPlayerId,
            network.SecondClient.LocalPlayerId);

        Assert.Equal(
            originalGamePlayerId,
            network.SecondClient.LocalGamePlayerId);

        network.Play(network.SecondClient, 4);

        network.AssertSynchronized();
    }

    [Fact]
    public void Protocol_CancelAndStartNewGame()
    {
        var network = new TestNetwork();

        network.StartGame();

        var previousSession =
            network.FirstClient.SessionId;

        network.Play(network.FirstClient, 0);

        network.Lifecycle(
            SessionLifecycleCommand.CancelGame);

        Assert.False(
            network.FirstClient.HasActiveGame);

        Assert.False(
            network.SecondClient.HasActiveGame);

        Assert.True(network.FirstClient.IsInLobby);
        Assert.True(network.SecondClient.IsInLobby);

        network.StartGame();

        Assert.NotEqual(
            previousSession,
            network.FirstClient.SessionId);

        network.AssertSynchronized();
    }

    [Fact]
    public void Protocol_HostDisconnect()
    {
        var network = new TestNetwork();

        network.StartGame();

        network.Disconnect(
            network.FirstClient);

        Assert.True(network.Host.IsClosed);

        Assert.False(
            network.SecondClient.IsConnected);

        Assert.False(
            network.SecondClient.HasActiveGame);

        Assert.False(
            network.SecondClient.IsInLobby);
    }

    [Fact]
    public void Protocol_InvalidMessageDirection_IsRejected()
    {
        var network = new TestNetwork();

        network.StartGame();

        var router = new HostMessageRouter(
            network.Host);

        var outgoing = router.Route(
            network.SecondClient.ClientId,
            new HostClosedMessage(
                "Invalid client message."));

        var dispatch = Assert.Single(outgoing);

        Assert.Equal(
            MessageAudience.Client,
            dispatch.Audience);

        Assert.IsType<ProtocolErrorMessage>(
            dispatch.Message);

        Assert.False(network.Host.IsClosed);
    }
}