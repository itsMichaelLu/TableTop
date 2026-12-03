using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using TableTop.Core;
using TableTop.Core.Identifiers;
using TableTop.Multiplayer.Chat;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Connections;
using TableTop.Multiplayer.Hosting;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Commands;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Multiplayer.Sessions;
using TableTop.Networking.Clients;
using TableTop.Networking.Discovery;
using TableTop.Networking.LiteNetLib;
using TableTop.Networking.Messages;
using TableTop.Networking.Protocol;
using TableTop.Networking.Serialization;
using TableTop.Networking.Servers;
using TableTop.Networking.Transports;
using TableTop.Persistence.Serialization;
using TicTacToe.Actions;
using TicTacToe.Multiplayer.Adapters;
using TicTacToe.Persistence;
using Xunit;

namespace TicTacToe.Tests;

public sealed class TicTacToeNetworkIntegrationTests
{
    private sealed class TestContext : IDisposable
    {
        public MultiplayerServer Server { get; }

        public NetworkedGameClient Guest { get; }

        public MultiplayerClient HostClient
            => Server.LocalClient;

        public MultiplayerClient GuestClient
            => Guest.Client;

        public TicTacToeGameController HostConfirmed
            => (TicTacToeGameController)
                HostClient.ConfirmedController!;

        public TicTacToeGameController GuestConfirmed
            => (TicTacToeGameController)
                GuestClient.ConfirmedController!;

        public TestContext(
            TimeSpan? admissionTimeout = null,
            string? password = null)
        {
            var hostClient =
                CreateClient();

            var configuration = new LobbyConfiguration(
                [
                    new PlayerSlotDefinition(
                    new PlayerSlotId(0),
                    "Player One"),

                new PlayerSlotDefinition(
                    new PlayerSlotId(1),
                    "Player Two")
                ],
                password: password);

            var host =
                new MultiplayerHost(
                    configuration,
                    "Host",
                    hostClient.ClientId,
                    () => new TicTacToeGameController(),
                    (controller, lobby) =>
                        new TicTacToeMultiplayerAdapter(
                            (TicTacToeGameController)controller,
                            lobby));

            Server =
                new MultiplayerServer(
                    host,
                    hostClient,
                    CreateSerializer(),
                    new LiteNetLibHostTransport(),
                    admissionTimeout);

            Guest =
                new NetworkedGameClient(
                    CreateClient(),
                    CreateSerializer(),
                    new LiteNetLibClientTransport());

            Server.Start(0);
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

        public static MultiplayerMessageSerializer
            CreateSerializer()
        {
            var registry =
                new GameDataTypeRegistry();

            TicTacToePersistenceRegistration.Register(
                registry);

            return new MultiplayerMessageSerializer(
                MultiplayerMessageRegistration.CreateRegistry(),
                registry);
        }

        public void Pump()
        {
            Server.Update();

            Guest.Update();
        }

        public void PumpUntil(
            Func<bool> condition,
            int timeoutMilliseconds = 10000)
        {
            var stopwatch =
                Stopwatch.StartNew();

            while (true)
            {
                Pump();

                if (condition())
                    return;

                if (stopwatch.ElapsedMilliseconds
                    >= timeoutMilliseconds)
                {
                    throw new TimeoutException(
                        "The expected multiplayer state " +
                        "was not reached. " +
                        $"Guest error: {Guest.LastErrorMessage}");
                }

                Thread.Sleep(5);
            }
        }

        public void Join(string? password = null)
        {
            Guest.Join(
                "127.0.0.1",
                Server.LocalPort,
                "Guest",
                password);

            PumpUntil(
                () => Guest.IsConnected
                    && HostClient.LobbyState?.Players.Count == 2
                    && GuestClient.LobbyState?.Players.Count == 2);
        }

        public void PrepareLobby()
        {
            Server.SendLocal(
                HostClient.CreateAssignSlotRequest(
                    new PlayerSlotId(0)));

            Guest.Send(
                GuestClient.CreateAssignSlotRequest(
                    new PlayerSlotId(1)));

            PumpUntil(
                () =>
                    HostClient.LobbyState!.Players.All(
                        player => player.AssignedSlotId
                            is not null)
                    && GuestClient.LobbyState!.Players.All(
                        player => player.AssignedSlotId
                            is not null));

            Server.SendLocal(
                HostClient.CreateSetReadyRequest(true));

            Guest.Send(
                GuestClient.CreateSetReadyRequest(true));

            PumpUntil(
                () => HostClient.CanStart
                    && GuestClient.LobbyState!.CanStart);
        }

        public void StartGame()
        {
            PrepareLobby();

            Server.SendLocal(
                HostClient.CreateStartGameRequest());

            PumpUntil(
                () => HostClient.HasActiveGame
                    && GuestClient.HasActiveGame
                    && HostClient.IsSynchronized
                    && GuestClient.IsSynchronized);
        }

        public void PlayHost(int position)
        {
            var expectedRevision =
                HostClient.ConfirmedRevision!.Value + 1;

            var result =
                HostClient.SubmitAction(
                    new PlaceMarkAction(
                        HostClient.LocalGamePlayerId!.Value,
                        new PositionId(position)));

            Assert.True(
                result.IsSuccess,
                result.ErrorMessage);

            Server.SendLocal(
                result.Request!);

            WaitForRevision(expectedRevision);
        }

        public void PlayGuest(int position)
        {
            var expectedRevision =
                GuestClient.ConfirmedRevision!.Value + 1;

            var result =
                Guest.SubmitAction(
                    new PlaceMarkAction(
                        GuestClient.LocalGamePlayerId!.Value,
                        new PositionId(position)));

            Assert.True(
                result.IsSuccess,
                result.ErrorMessage);

            WaitForRevision(expectedRevision);
        }

        public void WaitForRevision(long revision)
        {
            PumpUntil(
                () => HostClient.ConfirmedRevision
                        == revision
                    && GuestClient.ConfirmedRevision
                        == revision
                    && !HostClient.HasPendingAction
                    && !GuestClient.HasPendingAction);

            AssertSynchronized();
        }

        public void PlayHostWin()
        {
            PlayHost(0);

            PlayGuest(3);

            PlayHost(1);

            PlayGuest(4);

            PlayHost(2);
        }

        public void Lifecycle(
            SessionLifecycleCommand command)
        {
            Server.SendLocal(
                HostClient.CreateLifecycleRequest(
                    command));
        }

        public void AssertSynchronized()
        {
            var state =
                Server.Host.CaptureGameState(
                    HostClient.ClientId);

            var authoritative =
                new TicTacToeGameController();

            authoritative.RestoreSnapshot(
                state.Snapshot);

            foreach (var client in new[]
            {
                HostClient,
                GuestClient
            })
            {
                Assert.True(
                    client.IsSynchronized);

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
                    authoritative.Status,
                    predicted.Status);

                Assert.Equal(
                    authoritative.WinnerPlayerId,
                    confirmed.WinnerPlayerId);

                Assert.Equal(
                    authoritative.IsDraw,
                    confirmed.IsDraw);

                for (var i = 0; i < 9; i++)
                {
                    var position =
                        new PositionId(i);

                    Assert.Equal(
                        authoritative.GetMarkAt(position),
                        confirmed.GetMarkAt(position));

                    Assert.Equal(
                        authoritative.GetMarkAt(position),
                        predicted.GetMarkAt(position));
                }
            }
        }

        public void Dispose()
        {
            Guest.Dispose();

            Server.Dispose();
        }
    }

    [Fact]
    public void Server_Start_CreatesLocalHostPlayer()
    {
        using var context =
            new TestContext();

        Assert.True(
            context.Server.IsRunning);

        Assert.True(
            context.HostClient.IsConnected);

        Assert.True(
            context.HostClient.IsHost);

        Assert.True(
            context.HostClient.IsInLobby);

        Assert.Single(
            context.Server.LobbyMembers);

        Assert.Empty(
            context.Server.RemoteConnections);
    }

    [Fact]
    public void Join_ReceivesAuthoritativeConnectionIdentity()
    {
        using var context =
            new TestContext();

        var initialClientId =
            context.GuestClient.ClientId;

        context.Join();

        Assert.NotEqual(
            initialClientId,
            context.GuestClient.ClientId);

        Assert.Equal(
            context.Guest.ConnectionClientId,
            context.GuestClient.ClientId);

        Assert.Contains(
            context.GuestClient.ClientId,
            context.Server.RemoteConnections);

        Assert.Contains(
            context.GuestClient.ClientId,
            context.Server.LobbyMembers);
    }

    [Fact]
    public void Join_BothPlayersReceiveLobbyState()
    {
        using var context =
            new TestContext();

        context.Join();

        Assert.Equal(
            2,
            context.HostClient.LobbyState!.Players.Count);

        Assert.Equal(
            2,
            context.GuestClient.LobbyState!.Players.Count);

        Assert.Equal(
            context.HostClient.LobbyId,
            context.GuestClient.LobbyId);

        Assert.Equal(
            context.HostClient.LobbyState.StateVersion,
            context.GuestClient.LobbyState.StateVersion);
    }

    [Fact]
    public void StartGame_BothPlayersReceiveGameState()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        Assert.Equal(
            context.HostClient.SessionId,
            context.GuestClient.SessionId);

        Assert.Equal(
            context.HostClient.RoundId,
            context.GuestClient.RoundId);

        Assert.NotEqual(
            context.HostClient.LocalGamePlayerId,
            context.GuestClient.LocalGamePlayerId);

        context.AssertSynchronized();
    }

    [Fact]
    public void HostAction_IsPredictedBeforeServerUpdate()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        var result =
            context.HostClient.SubmitAction(
                new PlaceMarkAction(
                    context.HostClient.LocalGamePlayerId!.Value,
                    new PositionId(4)));

        Assert.True(result.IsSuccess);

        context.Server.SendLocal(
            result.Request!);

        Assert.Equal(
            0L,
            context.HostClient.ConfirmedRevision);

        Assert.Equal(
            1L,
            context.HostClient.PredictedRevision);

        Assert.Equal(
            0L,
            context.GuestClient.ConfirmedRevision);

        context.WaitForRevision(1);
    }

    [Fact]
    public void GuestAction_IsPredictedBeforeServerResponse()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        context.PlayHost(0);

        var result =
            context.Guest.SubmitAction(
                new PlaceMarkAction(
                    context.GuestClient.LocalGamePlayerId!.Value,
                    new PositionId(4)));

        Assert.True(result.IsSuccess);

        Assert.Equal(
            1L,
            context.GuestClient.ConfirmedRevision);

        Assert.Equal(
            2L,
            context.GuestClient.PredictedRevision);

        Assert.True(
            context.GuestClient.HasPendingAction);

        context.WaitForRevision(2);
    }

    [Fact]
    public void CompleteGame_HostWins()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        context.PlayHostWin();

        Assert.Equal(
            GameStatus.Finished,
            context.HostConfirmed.Status);

        Assert.Equal(
            context.HostClient.LocalGamePlayerId,
            context.HostConfirmed.WinnerPlayerId);

        Assert.Equal(
            context.HostConfirmed.WinnerPlayerId,
            context.GuestConfirmed.WinnerPlayerId);

        context.AssertSynchronized();
    }

    [Fact]
    public void CompleteGame_GuestWins()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        context.PlayHost(0);

        context.PlayGuest(3);

        context.PlayHost(1);

        context.PlayGuest(4);

        context.PlayHost(8);

        context.PlayGuest(5);

        Assert.Equal(
            GameStatus.Finished,
            context.HostConfirmed.Status);

        Assert.Equal(
            context.GuestClient.LocalGamePlayerId,
            context.GuestConfirmed.WinnerPlayerId);

        context.AssertSynchronized();
    }

    [Fact]
    public void CompleteGame_Draw()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        context.PlayHost(0);
        context.PlayGuest(1);
        context.PlayHost(2);
        context.PlayGuest(4);
        context.PlayHost(3);
        context.PlayGuest(5);
        context.PlayHost(7);
        context.PlayGuest(6);
        context.PlayHost(8);

        Assert.True(
            context.HostConfirmed.IsDraw);

        Assert.True(
            context.GuestConfirmed.IsDraw);

        context.AssertSynchronized();
    }

    [Fact]
    public void PauseAndResume_SynchronizesBothPlayers()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        context.PlayHost(0);

        context.Lifecycle(
            SessionLifecycleCommand.Pause);

        context.PumpUntil(
            () => context.HostConfirmed.Status
                    == GameStatus.Paused
                && context.GuestConfirmed.Status
                    == GameStatus.Paused);

        var result =
            context.Guest.SubmitAction(
                new PlaceMarkAction(
                    context.GuestClient.LocalGamePlayerId!.Value,
                    new PositionId(4)));

        Assert.False(result.IsSuccess);

        context.Lifecycle(
            SessionLifecycleCommand.Resume);

        context.PumpUntil(
            () => context.HostConfirmed.Status
                    == GameStatus.InProgress
                && context.GuestConfirmed.Status
                    == GameStatus.InProgress);

        context.PlayGuest(4);
    }

    [Fact]
    public void Rematch_ResetsBothClients()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        context.PlayHostWin();

        var previousRound =
            context.HostClient.RoundId;

        context.Lifecycle(
            SessionLifecycleCommand.Rematch);

        context.PumpUntil(
            () => context.HostClient.RoundId
                    != previousRound
                && context.GuestClient.RoundId
                    == context.HostClient.RoundId
                && context.HostClient.ConfirmedRevision == 0
                && context.GuestClient.ConfirmedRevision == 0);

        context.AssertSynchronized();

        context.PlayHost(4);
    }

    [Fact]
    public void ReturnToLobby_PreservesPlayers()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        context.PlayHostWin();

        context.Lifecycle(
            SessionLifecycleCommand.ReturnToLobby);

        context.PumpUntil(
            () => !context.HostClient.HasActiveGame
                && !context.GuestClient.HasActiveGame
                && context.HostClient.LobbyState!
                    .Players.All(player => !player.IsReady)
                && context.GuestClient.LobbyState!
                    .Players.All(player => !player.IsReady));

        Assert.True(
            context.HostClient.IsInLobby);

        Assert.True(
            context.GuestClient.IsInLobby);

        Assert.Equal(
            2,
            context.Server.LobbyMembers.Count);
    }

    [Fact]
    public void CancelGame_CanStartAnotherGame()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        context.PlayHost(0);

        var previousSession =
            context.HostClient.SessionId;

        context.Lifecycle(
            SessionLifecycleCommand.CancelGame);

        context.PumpUntil(
            () => !context.HostClient.HasActiveGame
                && !context.GuestClient.HasActiveGame
                && !context.HostClient.LobbyState!.HasActiveGame
                && !context.GuestClient.LobbyState!.HasActiveGame);

        context.StartGame();

        Assert.NotEqual(
            previousSession,
            context.HostClient.SessionId);

        context.AssertSynchronized();
    }

    [Fact]
    public void GuestDisconnect_RemovesTransportMembership()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        var clientId =
            context.GuestClient.ClientId;

        var playerId =
            context.GuestClient.LocalPlayerId;

        context.Guest.Disconnect();

        context.PumpUntil(
            () => context.Server.RemoteConnections.Count == 0
                && context.Server.LobbyMembers.Count == 1
                && !context.Guest.IsConnected);

        Assert.DoesNotContain(
            clientId,
            context.Server.LobbyMembers);

        Assert.Equal(
            playerId,
            context.GuestClient.LocalPlayerId);

        Assert.True(
            context.GuestClient.HasActiveGame);

        Assert.True(
            context.HostClient.HasActiveGame);
    }

    [Fact]
    public void GuestReconnect_RestoresPlayerAndGame()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        var previousClientId =
            context.GuestClient.ClientId;

        var previousPlayerId =
            context.GuestClient.LocalPlayerId;

        var previousGamePlayerId =
            context.GuestClient.LocalGamePlayerId;

        var previousSessionId =
            context.GuestClient.SessionId;

        context.Guest.Disconnect();

        context.PumpUntil(
            () => context.Server.RemoteConnections.Count == 0);

        // Host plays while the guest is disconnected.

        var result =
            context.HostClient.SubmitAction(
                new PlaceMarkAction(
                    context.HostClient.LocalGamePlayerId!.Value,
                    new PositionId(0)));

        Assert.True(result.IsSuccess);

        context.Server.SendLocal(
            result.Request!);

        context.PumpUntil(
            () => context.HostClient.ConfirmedRevision == 1);

        context.Guest.Reconnect(
            "127.0.0.1",
            context.Server.LocalPort);

        context.PumpUntil(
            () => context.Guest.IsConnected
                && context.GuestClient.ConfirmedRevision == 1);

        Assert.NotEqual(
            previousClientId,
            context.GuestClient.ClientId);

        Assert.Equal(
            previousPlayerId,
            context.GuestClient.LocalPlayerId);

        Assert.Equal(
            previousGamePlayerId,
            context.GuestClient.LocalGamePlayerId);

        Assert.Equal(
            previousSessionId,
            context.GuestClient.SessionId);

        context.AssertSynchronized();

        context.PlayGuest(4);
    }

    [Fact]
    public void GuestLeave_RemovesLobbyMembership()
    {
        using var context =
            new TestContext();

        context.Join();

        context.Guest.Send(
            context.GuestClient.CreateLeaveRequest());

        context.PumpUntil(
            () => context.Server.LobbyMembers.Count == 1
                && context.Server.RemoteConnections.Count == 0
                && !context.GuestClient.IsInLobby);

        Assert.Single(
            context.HostClient.LobbyState!.Players);

        Assert.False(
            context.Guest.IsConnected);
    }

    [Fact]
    public void HostStop_DisconnectsGuest()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        context.Server.Stop();

        context.PumpUntil(
            () => context.Guest.TransportState
                == TransportConnectionState.Disconnected);

        Assert.False(
            context.Server.IsRunning);

        Assert.True(
            context.Server.Host.IsClosed);

        Assert.False(
            context.HostClient.IsInLobby);

        Assert.False(
            context.Guest.IsConnected);
    }

    [Fact]
    public void UnjoinedConnection_DoesNotReceiveLobbyBroadcasts()
    {
        using var context =
            new TestContext();

        using var unjoined =
            new LiteNetLibClientTransport();

        var serializer =
            TestContext.CreateSerializer();

        var received =
            new List<object>();

        unjoined.MessageReceived +=
            (message, mode) =>
            {
                received.Add(
                    serializer.Deserialize(message));
            };

        unjoined.Connect(
            "127.0.0.1",
            context.Server.LocalPort);

        context.PumpUntil(
            () =>
            {
                unjoined.Update();

                return received.Count == 1;
            });

        Assert.IsType<ConnectionAcceptedMessage>(
            Assert.Single(received));

        context.Join();

        context.StartGame();

        context.PlayHost(0);

        var stopwatch =
            Stopwatch.StartNew();

        while (stopwatch.ElapsedMilliseconds < 250)
        {
            context.Pump();

            unjoined.Update();

            Thread.Sleep(5);
        }

        Assert.Single(received);

        Assert.Equal(
            2,
            context.Server.RemoteConnections.Count);

        Assert.Equal(
            2,
            context.Server.LobbyMembers.Count);
    }

    [Fact]
    public void UnjoinedConnection_LobbyCommandIsRejected()
    {
        using var context =
            new TestContext();

        using var unjoined =
            new LiteNetLibClientTransport();

        var serializer =
            TestContext.CreateSerializer();

        var received =
            new List<object>();

        unjoined.MessageReceived +=
            (message, mode) =>
            {
                received.Add(
                    serializer.Deserialize(message));
            };

        unjoined.Connect(
            "127.0.0.1",
            context.Server.LocalPort);

        context.PumpUntil(
            () =>
            {
                unjoined.Update();

                return received.Count == 1;
            });

        var request =
            context.HostClient.CreateAssignSlotRequest(
                new PlayerSlotId(0));

        unjoined.Send(
            serializer.Serialize(request));

        context.PumpUntil(
            () =>
            {
                unjoined.Update();

                return received.Count == 2;
            });

        Assert.IsType<ProtocolErrorMessage>(
            received[1]);

        Assert.Single(
            context.Server.LobbyMembers);

        Assert.Null(
            context.HostClient.LobbyState!
                .Players.Single().AssignedSlotId);
    }

    [Fact]
    public void InvalidJson_DisconnectsSender()
    {
        using var context =
            new TestContext();

        using var invalidClient =
            new LiteNetLibClientTransport();

        invalidClient.Connect(
            "127.0.0.1",
            context.Server.LocalPort);

        context.PumpUntil(
            () =>
            {
                invalidClient.Update();

                return invalidClient.State
                        == TransportConnectionState.Connected
                    && context.Server.RemoteConnections.Count == 1;
            });

        invalidClient.Send(
            new byte[] { 1, 2, 3, 4 });

        context.PumpUntil(
            () =>
            {
                invalidClient.Update();

                return invalidClient.State
                        == TransportConnectionState.Disconnected
                    && context.Server.RemoteConnections.Count == 0;
            });

        Assert.True(
            context.Server.IsRunning);

        Assert.Single(
            context.Server.LobbyMembers);
    }

    [Fact]
    public void FullLobby_RejectsAdditionalPlayer()
    {
        using var context =
            new TestContext();

        context.Join();

        using var additionalClient =
            new NetworkedGameClient(
                TestContext.CreateClient(),
                TestContext.CreateSerializer(),
                new LiteNetLibClientTransport());

        additionalClient.Join(
            "127.0.0.1",
            context.Server.LocalPort,
            "Additional Guest");

        context.PumpUntil(
            () =>
            {
                additionalClient.Update();

                return !additionalClient.IsJoining
                    && additionalClient.TransportState
                        == TransportConnectionState.Disconnected;
            });

        Assert.False(
            additionalClient.IsConnected);

        Assert.NotNull(
            additionalClient.LastErrorMessage);

        Assert.Equal(
            2,
            context.Server.LobbyMembers.Count);

        Assert.True(
            context.Guest.IsConnected);
    }

    [Fact]
    public void UnjoinedConnection_ExpiresAfterAdmissionTimeout()
    {
        using var context =
            new TestContext(
                TimeSpan.FromSeconds(1));

        using var unjoined =
            new LiteNetLibClientTransport();

        unjoined.Connect(
            "127.0.0.1",
            context.Server.LocalPort);

        context.PumpUntil(
            () =>
            {
                unjoined.Update();

                return unjoined.State
                        == TransportConnectionState.Connected
                    && context.Server.RemoteConnections.Count == 1;
            });

        context.PumpUntil(
            () =>
            {
                unjoined.Update();

                return unjoined.State
                        == TransportConnectionState.Disconnected
                    && context.Server.RemoteConnections.Count == 0;
            });

        Assert.True(
            context.Server.IsRunning);

        Assert.Single(
            context.Server.LobbyMembers);

        context.Join();

        Assert.Equal(
            2,
            context.Server.LobbyMembers.Count);
    }

    [Fact]
    public void AdmittedConnection_DoesNotExpire()
    {
        using var context =
            new TestContext(
                TimeSpan.FromSeconds(1));

        context.Join();

        var stopwatch =
            Stopwatch.StartNew();

        while (stopwatch.ElapsedMilliseconds < 1500)
        {
            context.Pump();

            Thread.Sleep(5);
        }

        Assert.True(
            context.Guest.IsConnected);

        Assert.Equal(
            2,
            context.Server.LobbyMembers.Count);

        Assert.Single(
            context.Server.RemoteConnections);
    }


    [Fact]
    public void PasswordProtectedLobby_CorrectPasswordAllowsJoin()
    {
        using var context =
            new TestContext(password: "secret");

        context.Join("secret");

        Assert.True(context.Guest.IsConnected);

        Assert.True(
            context.GuestClient.LobbyState!.RequiresPassword);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong")]
    public void PasswordProtectedLobby_InvalidPasswordRejectsJoin(
        string? password)
    {
        using var context =
            new TestContext(password: "secret");

        context.Guest.Join(
            "127.0.0.1",
            context.Server.LocalPort,
            "Guest",
            password);

        context.PumpUntil(
            () => !context.Guest.IsJoining
                && context.Guest.TransportState
                    == TransportConnectionState.Disconnected);

        Assert.False(context.Guest.IsConnected);

        Assert.NotNull(context.Guest.LastErrorMessage);

        Assert.Single(context.Server.LobbyMembers);

        Assert.Single(
            context.HostClient.LobbyState!.Players);
    }

    [Fact]
    public void PasswordProtectedLobby_PasswordIsNotInLobbyState()
    {
        using var context =
            new TestContext(password: "secret-test-password");

        var serializer =
            TestContext.CreateSerializer();

        var bytes = serializer.Serialize(
            new LobbyStateMessage(
                context.Server.Host.CaptureLobbyState()));

        var json =
            System.Text.Encoding.UTF8.GetString(bytes);

        Assert.DoesNotContain(
            "secret-test-password",
            json);

        Assert.Contains(
            "\"RequiresPassword\":true",
            json);
    }

    [Fact]
    public void PasswordProtectedLobby_CorrectPasswordAllowsReconnect()
    {
        using var context =
            new TestContext(password: "secret");

        context.Join("secret");

        context.StartGame();

        var playerId =
            context.GuestClient.LocalPlayerId;

        context.Guest.Disconnect();

        context.PumpUntil(
            () => context.Server.RemoteConnections.Count == 0);

        context.Guest.Reconnect(
            "127.0.0.1",
            context.Server.LocalPort,
            password: "secret");

        context.PumpUntil(
            () => context.Guest.IsConnected);

        Assert.Equal(
            playerId,
            context.GuestClient.LocalPlayerId);

        context.AssertSynchronized();
    }

    [Fact]
    public void PasswordProtectedLobby_WrongPasswordRejectsReconnect()
    {
        using var context =
            new TestContext(password: "secret");

        context.Join("secret");

        context.StartGame();

        context.Guest.Disconnect();

        context.PumpUntil(
            () => context.Server.RemoteConnections.Count == 0);

        context.Guest.Reconnect(
            "127.0.0.1",
            context.Server.LocalPort,
            password: "wrong");

        context.PumpUntil(
            () => !context.Guest.IsJoining
                && context.Guest.TransportState
                    == TransportConnectionState.Disconnected);

        Assert.False(context.Guest.IsConnected);

        Assert.NotNull(context.Guest.LastErrorMessage);

        Assert.True(context.Server.Host.HasActiveGame);

        Assert.Single(context.Server.LobbyMembers);
    }

    [Fact]
    public void HostKick_RemovesGuestAndNotifiesClient()
    {
        using var context =
            new TestContext();

        context.Join();

        context.PrepareLobby();

        var playerId =
            context.GuestClient.LocalPlayerId!.Value;

        string? kickReason = null;

        context.Guest.Kicked +=
            reason => kickReason = reason;

        context.Server.SendLocal(
            context.HostClient.CreateKickPlayerRequest(
                playerId));

        context.PumpUntil(
            () => kickReason is not null
                && !context.Guest.IsConnected
                && context.Server.RemoteConnections.Count == 0);

        Assert.False(context.GuestClient.IsInLobby);

        Assert.Single(context.Server.LobbyMembers);

        Assert.Single(
            context.HostClient.LobbyState!.Players);

        Assert.DoesNotContain(
            context.HostClient.LobbyState.Players,
            player => player.Id == playerId);
    }

    [Fact]
    public void GuestKickRequest_IsRejectedByHost()
    {
        using var context =
            new TestContext();

        context.Join();

        var request = new LobbyCommandRequest(
            context.HostClient.LobbyId!.Value,
            LobbyCommand.KickPlayer,
            TargetPlayerId:
                context.HostClient.LocalPlayerId!.Value);

        context.Guest.Send(request);

        context.PumpUntil(
            () => context.Guest.LastErrorMessage is not null);

        Assert.Equal(
            2,
            context.Server.LobbyMembers.Count);

        Assert.True(context.Guest.IsConnected);
    }

    [Fact]
    public void HostKickSelf_IsRejected()
    {
        using var context =
            new TestContext();

        context.Join();

        var result =
            context.Server.Host.ReceiveLobbyCommand(
                context.HostClient.ClientId,
                new LobbyCommandRequest(
                    context.HostClient.LobbyId!.Value,
                    LobbyCommand.KickPlayer,
                    TargetPlayerId:
                        context.HostClient.LocalPlayerId!.Value));

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public void HostKickDuringGame_IsRejected()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        var result =
            context.Server.Host.ReceiveLobbyCommand(
                context.HostClient.ClientId,
                new LobbyCommandRequest(
                    context.HostClient.LobbyId!.Value,
                    LobbyCommand.KickPlayer,
                    TargetPlayerId:
                        context.GuestClient.LocalPlayerId!.Value));

        Assert.False(result.IsSuccess);

        Assert.True(context.Guest.IsConnected);

        Assert.True(context.Server.Host.HasActiveGame);
    }

    [Fact]
    public void HostChat_ReachesBothPlayers()
    {
        using var context =
            new TestContext();

        context.Join();

        var version =
            context.HostClient.LobbyState!.StateVersion;

        context.Server.SendLocal(
            context.HostClient.CreateChatRequest(
                "Hello from host"));

        context.PumpUntil(
            () => context.HostClient.ChatMessages.Count == 1
                && context.GuestClient.ChatMessages.Count == 1);

        var hostMessage =
            Assert.Single(context.HostClient.ChatMessages);

        var guestMessage =
            Assert.Single(context.GuestClient.ChatMessages);

        Assert.Equal(hostMessage, guestMessage);

        Assert.Equal("Hello from host", guestMessage.Text);

        Assert.Equal(
            context.HostClient.LocalPlayerId!.Value,
            guestMessage.SenderPlayerId);

        Assert.Equal("Host", guestMessage.SenderDisplayName);

        Assert.Equal(
            version,
            context.HostClient.LobbyState.StateVersion);
    }

    [Fact]
    public void GuestChat_ReachesBothPlayers()
    {
        using var context =
            new TestContext();

        context.Join();

        context.Guest.Send(
            context.GuestClient.CreateChatRequest(
                "Hello from guest"));

        context.PumpUntil(
            () => context.HostClient.ChatMessages.Count == 1
                && context.GuestClient.ChatMessages.Count == 1);

        var message =
            Assert.Single(context.HostClient.ChatMessages);

        Assert.Equal(
            context.GuestClient.LocalPlayerId!.Value,
            message.SenderPlayerId);

        Assert.Equal("Guest", message.SenderDisplayName);

        Assert.Equal("Hello from guest", message.Text);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void InvalidChatMessage_IsRejectedByHost(
        string text)
    {
        using var context =
            new TestContext();

        context.Join();

        // Bypass the client's convenience validation.

        context.Guest.Send(
            new LobbyChatRequest(
                context.GuestClient.LobbyId!.Value,
                text));

        context.PumpUntil(
            () => context.Guest.LastErrorMessage is not null);

        Assert.Empty(context.HostClient.ChatMessages);

        Assert.Empty(context.GuestClient.ChatMessages);
    }

    [Fact]
    public void OversizedChatMessage_IsRejectedByHost()
    {
        using var context =
            new TestContext();

        context.Join();

        context.Guest.Send(
            new LobbyChatRequest(
                context.GuestClient.LobbyId!.Value,
                new string(
                    'a',
                    HostChatCoordinator.MaximumMessageLength + 1)));

        context.PumpUntil(
            () => context.Guest.LastErrorMessage is not null);

        Assert.Empty(context.HostClient.ChatMessages);

        Assert.Empty(context.GuestClient.ChatMessages);
    }

    [Fact]
    public void DuplicateChatSequence_IsIgnored()
    {
        using var context =
            new TestContext();

        context.Join();

        context.Server.SendLocal(
            context.HostClient.CreateChatRequest("Hello"));

        context.PumpUntil(
            () => context.GuestClient.ChatMessages.Count == 1);

        var message =
            Assert.Single(context.GuestClient.ChatMessages);

        Assert.False(
            context.GuestClient.ReceiveChatMessage(message));

        Assert.Single(context.GuestClient.ChatMessages);
    }

    [Fact]
    public void ChatDuringGame_IsRejectedByHost()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        context.Guest.Send(
            new LobbyChatRequest(
                context.GuestClient.LobbyId!.Value,
                "This should be rejected."));

        context.PumpUntil(
            () => context.Guest.LastErrorMessage is not null);

        Assert.Empty(context.HostClient.ChatMessages);

        Assert.Empty(context.GuestClient.ChatMessages);
    }

    [Fact]
    public void ChatRateLimit_RejectsImmediateSecondMessage()
    {
        using var context =
            new TestContext();

        context.Join();

        var lobbyId =
            context.GuestClient.LobbyId!.Value;

        var first =
            context.Server.Host.ReceiveChatRequest(
                context.GuestClient.ClientId,
                new LobbyChatRequest(
                    lobbyId,
                    "First"));

        var second =
            context.Server.Host.ReceiveChatRequest(
                context.GuestClient.ClientId,
                new LobbyChatRequest(
                    lobbyId,
                    "Second"));

        Assert.True(first.IsSuccess);

        Assert.False(second.IsSuccess);
    }

    [Fact]
    public void ReconnectSlots_ReturnsDisconnectedPlayer()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        var playerId =
            context.GuestClient.LocalPlayerId!.Value;

        context.Guest.Disconnect();

        context.PumpUntil(
            () => context.Server.RemoteConnections.Count == 0);

        var result =
            context.Server.Host.GetReconnectableSlots(
                new ReconnectSlotsRequest(
                    context.Server.Host.LobbyId));

        Assert.True(result.IsSuccess);

        var slot = Assert.Single(result.Slots);

        Assert.Equal(playerId, slot.PlayerId);

        Assert.Equal(
            new PlayerSlotId(1),
            slot.SlotId);

        Assert.Equal("Guest", slot.DisplayName);
    }

    [Fact]
    public void ReconnectSlots_ExcludesConnectedPlayers()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        var result =
            context.Server.Host.GetReconnectableSlots(
                new ReconnectSlotsRequest(
                    context.Server.Host.LobbyId));

        Assert.True(result.IsSuccess);

        Assert.Empty(result.Slots);
    }

    [Fact]
    public void ReconnectSlots_WithoutActiveGame_IsRejected()
    {
        using var context =
            new TestContext();

        context.Join();

        var result =
            context.Server.Host.GetReconnectableSlots(
                new ReconnectSlotsRequest(
                    context.Server.Host.LobbyId));

        Assert.False(result.IsSuccess);

        Assert.Empty(result.Slots);
    }

    [Fact]
    public void ReconnectSlots_WrongPassword_IsRejected()
    {
        using var context =
            new TestContext(password: "secret");

        context.Join("secret");

        context.StartGame();

        context.Guest.Disconnect();

        context.PumpUntil(
            () => context.Server.RemoteConnections.Count == 0);

        var result =
            context.Server.Host.GetReconnectableSlots(
                new ReconnectSlotsRequest(
                    context.Server.Host.LobbyId,
                    "wrong"));

        Assert.False(result.IsSuccess);

        Assert.Empty(result.Slots);

        Assert.Null(result.SessionId);
    }

    [Fact]
    public void FreshClient_CanDiscoverAndReclaimPlayerSlot()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        context.PlayHost(0);

        var previousPlayerId =
            context.GuestClient.LocalPlayerId;

        var previousGamePlayerId =
            context.GuestClient.LocalGamePlayerId;

        context.Guest.Disconnect();

        context.PumpUntil(
            () => context.Server.RemoteConnections.Count == 0);

        using var freshClient =
            new NetworkedGameClient(
                TestContext.CreateClient(),
                TestContext.CreateSerializer(),
                new LiteNetLibClientTransport());

        freshClient.DiscoverReconnectSlots(
            "127.0.0.1",
            context.Server.LocalPort,
            context.Server.Host.LobbyId);

        context.PumpUntil(
            () =>
            {
                freshClient.Update();

                return freshClient.ReconnectSlots is not null
                    && freshClient.TransportState
                        == TransportConnectionState.Disconnected
                    && context.Server.RemoteConnections.Count == 0;
            });

        var result = freshClient.ReconnectSlots!;

        Assert.True(result.IsSuccess);

        var slot = Assert.Single(result.Slots);

        Assert.Equal(previousPlayerId, slot.PlayerId);

        Assert.Single(context.Server.LobbyMembers);

        freshClient.ReconnectToSlot(
            "127.0.0.1",
            context.Server.LocalPort,
            slot.SlotId);

        context.PumpUntil(
            () =>
            {
                freshClient.Update();

                return freshClient.IsConnected
                    && freshClient.Client.IsSynchronized;
            });

        Assert.Equal(
            previousPlayerId,
            freshClient.Client.LocalPlayerId);

        Assert.Equal(
            previousGamePlayerId,
            freshClient.Client.LocalGamePlayerId);

        Assert.Equal(
            1L,
            freshClient.Client.ConfirmedRevision);

        var controller =
            (TicTacToeGameController)
                freshClient.Client.ConfirmedController!;

        Assert.Equal(
            MarkSymbol.X,
            controller.GetMarkAt(new PositionId(0)));

        var submission =
            freshClient.SubmitAction(
                new PlaceMarkAction(
                    freshClient.Client.LocalGamePlayerId!.Value,
                    new PositionId(4)));

        Assert.True(submission.IsSuccess);

        context.PumpUntil(
            () =>
            {
                freshClient.Update();

                return freshClient.Client.ConfirmedRevision == 2
                    && context.HostClient.ConfirmedRevision == 2
                    && !freshClient.Client.HasPendingAction;
            });

        Assert.Equal(
            MarkSymbol.O,
            context.HostConfirmed.GetMarkAt(
                new PositionId(4)));
    }

    [Fact]
    public void Advertisement_ReflectsLobbyConfiguration()
    {
        using var context =
            new TestContext(password: "secret");

        var advertisement =
            LobbyAdvertisementFactory.Create(
                context.Server.Host,
                "tictactoe",
                "litenetlib",
                context.Server.LocalPort);

        Assert.NotNull(advertisement);

        Assert.True(advertisement!.RequiresPassword);

        Assert.Equal("Game Lobby", advertisement.LobbyName);

        Assert.Equal(1, advertisement.ConnectedPlayerCount);

        Assert.Equal(2, advertisement.MaximumPlayerCount);

        Assert.True(advertisement.AllowsJoining);

        context.Join("secret");

        advertisement =
            LobbyAdvertisementFactory.Create(
                context.Server.Host,
                "tictactoe",
                "litenetlib",
                context.Server.LocalPort);

        Assert.NotNull(advertisement);

        Assert.Equal(
            2,
            advertisement!.ConnectedPlayerCount);

        Assert.False(advertisement.AllowsJoining);
    }

    [Fact]
    public void Advertisement_ReflectsReconnectablePlayers()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        context.Guest.Disconnect();

        context.PumpUntil(
            () => context.Server.RemoteConnections.Count == 0);

        var advertisement =
            LobbyAdvertisementFactory.Create(
                context.Server.Host,
                "tictactoe",
                "litenetlib",
                context.Server.LocalPort);

        Assert.NotNull(advertisement);

        Assert.True(advertisement!.HasActiveGame);

        Assert.True(advertisement.AllowsReconnecting);

        Assert.False(advertisement.AllowsJoining);

        Assert.Equal(
            1,
            advertisement.ReconnectablePlayerCount);
    }

    [Fact]
    public void GracefulShutdown_NotifiesGuestBeforeStopping()
    {
        using var context =
            new TestContext();

        context.Join();

        context.StartGame();

        var hostClosedReceived = false;

        var serverStopped = false;

        context.Guest.HostClosed +=
            () => hostClosedReceived = true;

        context.Server.Stopped +=
            () => serverStopped = true;

        context.Server.BeginStop();

        Assert.False(context.Server.IsRunning);

        Assert.True(context.Server.IsStopping);

        context.PumpUntil(
            () => hostClosedReceived
                && serverStopped
                && !context.Server.IsStopping
                && context.Guest.TransportState
                    == TransportConnectionState.Disconnected);

        Assert.True(context.Server.Host.IsClosed);

        Assert.False(context.HostClient.IsInLobby);

        Assert.False(context.GuestClient.IsInLobby);

        Assert.False(context.GuestClient.HasActiveGame);

        Assert.Empty(context.Server.RemoteConnections);
    }

    [Fact]
    public void GracefulShutdown_WithoutGuests_CompletesImmediately()
    {
        using var context =
            new TestContext();

        context.Server.BeginStop();

        Assert.False(context.Server.IsStopping);

        Assert.False(context.Server.IsRunning);

        Assert.True(context.Server.Host.IsClosed);
    }

    [Fact]
    public void GracefulShutdown_CanBeStoppedImmediately()
    {
        using var context =
            new TestContext();

        context.Join();

        context.Server.BeginStop();

        Assert.True(context.Server.IsStopping);

        context.Server.Stop();

        Assert.False(context.Server.IsStopping);

        Assert.False(context.Server.IsRunning);

        Assert.Empty(context.Server.RemoteConnections);
    }

    [Fact]
    public void GracefulShutdown_ExpiresWhenGuestDoesNotRespond()
    {
        using var context =
            new TestContext();

        context.Join();

        context.Server.BeginStop(
            TimeSpan.FromMilliseconds(250));

        var stopwatch = Stopwatch.StartNew();

        // Deliberately do not update the guest.

        while (context.Server.IsStopping)
        {
            context.Server.Update();

            if (stopwatch.ElapsedMilliseconds > 5000)
            {
                throw new TimeoutException(
                    "Graceful shutdown did not complete.");
            }

            Thread.Sleep(5);
        }

        Assert.False(context.Server.IsRunning);

        Assert.False(context.Server.IsStopping);

        Assert.Empty(context.Server.RemoteConnections);
    }

}