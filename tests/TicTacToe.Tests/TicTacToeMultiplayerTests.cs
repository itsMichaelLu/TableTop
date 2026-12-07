using System;
using System.Linq;
using TableTop.Core;
using TableTop.Core.Identifiers;
using TableTop.Multiplayer.Actions;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Connections;
using TableTop.Multiplayer.Hosting;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Multiplayer.Sessions;
using TicTacToe.Actions;
using TicTacToe.Multiplayer.Adapters;
using Xunit;

namespace TicTacToe.Tests;

public sealed class TicTacToeMultiplayerTests
{
    private sealed class TestContext
    {
        public MultiplayerHost Host { get; }

        public MultiplayerClient FirstClient { get; }

        public MultiplayerClient SecondClient { get; }

        public TicTacToeGameController FirstConfirmed
            => (TicTacToeGameController)
                FirstClient.ConfirmedController!;

        public TicTacToeGameController SecondConfirmed
            => (TicTacToeGameController)
                SecondClient.ConfirmedController!;

        public TicTacToeGameController FirstPredicted
            => (TicTacToeGameController)
                FirstClient.PredictedController!;

        public TicTacToeGameController SecondPredicted
            => (TicTacToeGameController)
                SecondClient.PredictedController!;

        public TestContext()
        {
            var configuration = new LobbyConfiguration(
            [
                new PlayerSlotDefinition(
                    new PlayerSlotId(0),
                    "Player One"),

                new PlayerSlotDefinition(
                    new PlayerSlotId(1),
                    "Player Two")
            ]);

            FirstClient = CreateClient();
            SecondClient = CreateClient();

            Host = new MultiplayerHost(
                configuration,
                "Host",
                FirstClient.ClientId,
                () => new TicTacToeGameController(),
                (controller, lobby) =>
                    new TicTacToeMultiplayerAdapter(
                        (TicTacToeGameController)controller,
                        lobby));

            FirstClient.EnterLobby(
                Host.HostPlayerId,
                Host.CaptureLobbyState());

            var join = Host.Join(
                SecondClient.ClientId,
                "Guest");

            Assert.True(join.IsSuccess);

            Assert.True(
                SecondClient.ReceiveJoinResult(join));

            BroadcastLobby();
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

        public void BroadcastLobby()
        {
            var state = Host.CaptureLobbyState();

            FirstClient.ReceiveLobbyState(state);

            SecondClient.ReceiveLobbyState(state);
        }

        public void AssignSlot(
            MultiplayerClient client,
            int slot)
        {
            var result = Host.ReceiveLobbyCommand(
                client.ClientId,
                client.CreateAssignSlotRequest(
                    new PlayerSlotId(slot)));

            Assert.True(result.IsSuccess);

            BroadcastLobby();
        }

        public void SetReady(
            MultiplayerClient client,
            bool isReady = true)
        {
            var result = Host.ReceiveLobbyCommand(
                client.ClientId,
                client.CreateSetReadyRequest(isReady));

            Assert.True(result.IsSuccess);

            BroadcastLobby();
        }

        public void PrepareLobby()
        {
            AssignSlot(FirstClient, 0);
            AssignSlot(SecondClient, 1);

            SetReady(FirstClient);
            SetReady(SecondClient);
        }

        public GameSessionState StartGame()
        {
            PrepareLobby();

            var result = Host.StartGame(
                FirstClient.ClientId,
                FirstClient.CreateStartGameRequest());

            Assert.True(result.IsSuccess);
            Assert.NotNull(result.SessionState);

            Assert.True(
                FirstClient.ReceiveGameStartResult(result));

            Assert.True(
                SecondClient.ReceiveGameStarted(
                    result.SessionState!));

            BroadcastLobby();

            return result.SessionState!;
        }

        public ClientActionSubmissionResult Submit(
            MultiplayerClient client,
            int position)
        {
            return client.SubmitAction(
                new PlaceMarkAction(
                    client.LocalGamePlayerId!.Value,
                    new PositionId(position)));
        }

        public HostActionDispatch Commit(
            MultiplayerClient client,
            ActionRequest request)
        {
            return Host.ReceiveActionRequest(
                client.ClientId,
                request);
        }

        public void Deliver(
            MultiplayerClient sender,
            HostActionDispatch dispatch)
        {
            sender.ReceiveActionResponse(
                dispatch.Response);

            if (dispatch.Broadcast is { } committed)
            {
                FirstClient.ReceiveCommittedAction(
                    committed);

                SecondClient.ReceiveCommittedAction(
                    committed);
            }
        }

        public HostActionDispatch Play(
            MultiplayerClient client,
            int position)
        {
            var submission = Submit(
                client,
                position);

            Assert.True(submission.IsSuccess);
            Assert.NotNull(submission.Request);

            var dispatch = Commit(
                client,
                submission.Request!);

            Assert.True(
                dispatch.Response.Result.IsAccepted);

            Deliver(client, dispatch);

            return dispatch;
        }

        public SessionLifecycleState ExecuteLifecycle(
            SessionLifecycleCommand command)
        {
            var result = Host.ReceiveLifecycleRequest(
                FirstClient.ClientId,
                FirstClient.CreateLifecycleRequest(
                    command));

            Assert.True(result.IsSuccess);
            Assert.NotNull(result.State);

            FirstClient.ReceiveLifecycleResult(result);

            SecondClient.ReceiveLifecycleState(
                result.State!);

            BroadcastLobby();

            return result.State!;
        }

        public void PlayFirstPlayerWin()
        {
            Play(FirstClient, 0);
            Play(SecondClient, 3);
            Play(FirstClient, 1);
            Play(SecondClient, 4);
            Play(FirstClient, 2);
        }

        public void AssertSynchronized()
        {
            var authoritative = Host.CaptureGameState(
                FirstClient.ClientId);

            Assert.True(FirstClient.IsSynchronized);
            Assert.True(SecondClient.IsSynchronized);

            Assert.Equal(
                authoritative.Snapshot.Revision,
                FirstClient.ConfirmedRevision);

            Assert.Equal(
                authoritative.Snapshot.Revision,
                SecondClient.ConfirmedRevision);

            Assert.Equal(
                FirstClient.ConfirmedRevision,
                FirstClient.PredictedRevision);

            Assert.Equal(
                SecondClient.ConfirmedRevision,
                SecondClient.PredictedRevision);

            Assert.Equal(
                authoritative.Snapshot.Status,
                FirstConfirmed.Status);

            Assert.Equal(
                FirstConfirmed.Status,
                SecondConfirmed.Status);

            Assert.Equal(
                FirstConfirmed.WinnerPlayerId,
                SecondConfirmed.WinnerPlayerId);

            Assert.Equal(
                FirstConfirmed.IsDraw,
                SecondConfirmed.IsDraw);

            for (var i = 0; i < 9; i++)
            {
                var position = new PositionId(i);

                Assert.Equal(
                    FirstConfirmed.GetMarkAt(position),
                    SecondConfirmed.GetMarkAt(position));

                Assert.Equal(
                    FirstConfirmed.GetMarkAt(position),
                    FirstPredicted.GetMarkAt(position));

                Assert.Equal(
                    SecondConfirmed.GetMarkAt(position),
                    SecondPredicted.GetMarkAt(position));
            }
        }
    }

    [Fact]
    public void Join_BothClientsReceiveLobbyState()
    {
        var context = new TestContext();

        Assert.True(context.FirstClient.IsInLobby);
        Assert.True(context.SecondClient.IsInLobby);

        Assert.True(context.FirstClient.IsHost);
        Assert.False(context.SecondClient.IsHost);

        Assert.Equal(
            context.FirstClient.LobbyId,
            context.SecondClient.LobbyId);

        Assert.Equal(
            2,
            context.FirstClient.LobbyState!.Players.Count);

        Assert.Equal(
            2,
            context.SecondClient.LobbyState!.Players.Count);
    }

    [Fact]
    public void Ready_AllPlayersReady_HostCanStart()
    {
        var context = new TestContext();

        Assert.False(context.FirstClient.CanStart);

        context.PrepareLobby();

        Assert.True(context.FirstClient.CanStart);
        Assert.False(context.SecondClient.CanStart);
    }

    [Fact]
    public void StartGame_NonHostRequest_IsRejected()
    {
        var context = new TestContext();

        context.PrepareLobby();

        var lobby = context.Host.CaptureLobbyState();

        var result = context.Host.StartGame(
            context.SecondClient.ClientId,
            new GameStartRequest(
                lobby.LobbyId,
                lobby.StateVersion));

        Assert.False(result.IsSuccess);
        Assert.False(context.Host.HasActiveGame);
    }

    [Fact]
    public void StartGame_BothClientsReceiveSameSession()
    {
        var context = new TestContext();

        var state = context.StartGame();

        Assert.True(context.FirstClient.HasActiveGame);
        Assert.True(context.SecondClient.HasActiveGame);

        Assert.Equal(
            state.SessionId,
            context.FirstClient.SessionId);

        Assert.Equal(
            state.SessionId,
            context.SecondClient.SessionId);

        Assert.Equal(
            context.FirstClient.RoundId,
            context.SecondClient.RoundId);

        context.AssertSynchronized();
    }

    [Fact]
    public void StartGame_PlayersReceiveDifferentGamePlayerIds()
    {
        var context = new TestContext();

        context.StartGame();

        Assert.NotNull(
            context.FirstClient.LocalGamePlayerId);

        Assert.NotNull(
            context.SecondClient.LocalGamePlayerId);

        Assert.NotEqual(
            context.FirstClient.LocalGamePlayerId,
            context.SecondClient.LocalGamePlayerId);

        Assert.Equal(
            context.FirstConfirmed.PlayerOneId,
            context.FirstClient.LocalGamePlayerId);

        Assert.Equal(
            context.SecondConfirmed.PlayerTwoId,
            context.SecondClient.LocalGamePlayerId);
    }

    [Fact]
    public void StartGame_ClientsHaveIndependentControllers()
    {
        var context = new TestContext();

        context.StartGame();

        Assert.NotSame(
            context.FirstConfirmed,
            context.SecondConfirmed);

        Assert.NotSame(
            context.FirstPredicted,
            context.SecondPredicted);

        Assert.NotSame(
            context.FirstConfirmed,
            context.FirstPredicted);

        Assert.NotSame(
            context.SecondConfirmed,
            context.SecondPredicted);

        Assert.NotSame(
            context.FirstConfirmed.Board,
            context.SecondConfirmed.Board);
    }

    [Fact]
    public void StartGame_SwappedSlots_UseAuthoritativeMappings()
    {
        var context = new TestContext();

        context.AssignSlot(context.FirstClient, 1);
        context.AssignSlot(context.SecondClient, 0);

        context.SetReady(context.FirstClient);
        context.SetReady(context.SecondClient);

        var result = context.Host.StartGame(
            context.FirstClient.ClientId,
            context.FirstClient.CreateStartGameRequest());

        Assert.True(result.IsSuccess);

        Assert.True(
            context.FirstClient.ReceiveGameStartResult(
                result));

        Assert.True(
            context.SecondClient.ReceiveGameStarted(
                result.SessionState!));

        Assert.Equal(
            context.FirstConfirmed.PlayerTwoId,
            context.FirstClient.LocalGamePlayerId);

        Assert.Equal(
            context.SecondConfirmed.PlayerOneId,
            context.SecondClient.LocalGamePlayerId);

        context.Play(context.SecondClient, 0);

        context.AssertSynchronized();
    }


    [Fact]
    public void SubmitAction_PredictsBeforeHostReceivesRequest()
    {
        var context = new TestContext();

        context.StartGame();

        var submission = context.Submit(
            context.FirstClient,
            4);

        Assert.True(submission.IsSuccess);

        Assert.True(
            context.FirstClient.HasPendingAction);

        Assert.Equal(
            1L,
            context.FirstClient.PredictedRevision);

        Assert.Equal(
            0L,
            context.FirstClient.ConfirmedRevision);

        Assert.Equal(
            0L,
            context.SecondClient.PredictedRevision);

        Assert.Equal(
            MarkSymbol.X,
            context.FirstPredicted.GetMarkAt(
                new PositionId(4)));

        Assert.Null(
            context.FirstConfirmed.GetMarkAt(
                new PositionId(4)));

        Assert.Null(
            context.SecondConfirmed.GetMarkAt(
                new PositionId(4)));

        var authoritative = context.Host.CaptureGameState(
            context.FirstClient.ClientId);

        Assert.Equal(
            0L,
            authoritative.Snapshot.Revision);
    }

    [Fact]
    public void CommitAction_BothClientsSynchronize()
    {
        var context = new TestContext();

        context.StartGame();

        context.Play(context.FirstClient, 4);

        Assert.False(
            context.FirstClient.HasPendingAction);

        Assert.Equal(
            MarkSymbol.X,
            context.SecondConfirmed.GetMarkAt(
                new PositionId(4)));

        context.AssertSynchronized();
    }

    [Fact]
    public void SubmitAction_OutOfTurn_IsRejectedLocally()
    {
        var context = new TestContext();

        context.StartGame();

        var submission = context.Submit(
            context.SecondClient,
            4);

        Assert.False(submission.IsSuccess);

        Assert.False(
            context.SecondClient.HasPendingAction);

        Assert.Equal(
            0L,
            context.SecondClient.PredictedRevision);
    }

    [Fact]
    public void SubmitAction_OccupiedPosition_IsRejected()
    {
        var context = new TestContext();

        context.StartGame();

        context.Play(context.FirstClient, 4);

        var submission = context.Submit(
            context.SecondClient,
            4);

        Assert.False(submission.IsSuccess);

        context.AssertSynchronized();
    }

    [Fact]
    public void SubmitAction_SecondPendingAction_IsRejected()
    {
        var context = new TestContext();

        context.StartGame();

        var first = context.Submit(
            context.FirstClient,
            0);

        var second = context.Submit(
            context.FirstClient,
            1);

        Assert.True(first.IsSuccess);
        Assert.False(second.IsSuccess);

        Assert.True(
            context.FirstClient.HasPendingAction);
    }

    [Fact]
    public void Host_RejectsActionImpersonatingAnotherPlayer()
    {
        var context = new TestContext();

        var state = context.StartGame();

        var action = new PlaceMarkAction(
            context.FirstClient.LocalGamePlayerId!.Value,
            new PositionId(0));

        var request = new ActionRequest(
            state.SessionId,
            state.RoundId,
            ActionRequestId.New(),
            0,
            action.ToData(),
            state.LifecycleVersion);

        var dispatch = context.Host.ReceiveActionRequest(
            context.SecondClient.ClientId,
            request);

        Assert.False(
            dispatch.Response.Result.IsAccepted);

        Assert.Null(dispatch.Broadcast);

        context.AssertSynchronized();
    }

    [Fact]
    public void Host_RejectsInvalidPosition()
    {
        var context = new TestContext();

        var state = context.StartGame();

        var action = new PlaceMarkAction(
            context.FirstClient.LocalGamePlayerId!.Value,
            new PositionId(99));

        var request = new ActionRequest(
            state.SessionId,
            state.RoundId,
            ActionRequestId.New(),
            0,
            action.ToData(),
            state.LifecycleVersion);

        var dispatch = context.Host.ReceiveActionRequest(
            context.FirstClient.ClientId,
            request);

        Assert.False(
            dispatch.Response.Result.IsAccepted);

        Assert.Null(dispatch.Broadcast);

        context.AssertSynchronized();
    }

    [Fact]
    public void Host_DuplicateRequest_CommitsOnlyOnce()
    {
        var context = new TestContext();

        context.StartGame();

        var submission = context.Submit(
            context.FirstClient,
            0);

        Assert.True(submission.IsSuccess);

        var first = context.Commit(
            context.FirstClient,
            submission.Request!);

        var duplicate = context.Commit(
            context.FirstClient,
            submission.Request!);

        Assert.True(
            first.Response.Result.IsAccepted);

        Assert.True(
            duplicate.Response.Result.IsAccepted);

        Assert.True(
            duplicate.Response.Result.WasDuplicate);

        Assert.Null(duplicate.Broadcast);

        context.Deliver(
            context.FirstClient,
            first);

        context.Deliver(
            context.FirstClient,
            duplicate);

        Assert.Equal(
            1L,
            context.FirstClient.ConfirmedRevision);

        context.AssertSynchronized();
    }

    [Fact]
    public void CompleteGame_FirstPlayerWins()
    {
        var context = new TestContext();

        context.StartGame();

        context.PlayFirstPlayerWin();

        Assert.Equal(
            GameStatus.Finished,
            context.FirstConfirmed.Status);

        Assert.Equal(
            GameStatus.Finished,
            context.SecondConfirmed.Status);

        Assert.Equal(
            context.FirstClient.LocalGamePlayerId,
            context.FirstConfirmed.WinnerPlayerId);

        Assert.False(context.FirstConfirmed.IsDraw);

        Assert.Equal(
            5L,
            context.FirstClient.ConfirmedRevision);

        context.AssertSynchronized();
    }


    [Fact]
    public void CompleteGame_SecondPlayerWins()
    {
        var context = new TestContext();

        context.StartGame();

        context.Play(context.FirstClient, 0);
        context.Play(context.SecondClient, 3);

        context.Play(context.FirstClient, 1);
        context.Play(context.SecondClient, 4);

        context.Play(context.FirstClient, 8);
        context.Play(context.SecondClient, 5);

        Assert.Equal(
            GameStatus.Finished,
            context.FirstConfirmed.Status);

        Assert.Equal(
            context.SecondClient.LocalGamePlayerId,
            context.FirstConfirmed.WinnerPlayerId);

        Assert.Equal(
            6L,
            context.SecondClient.ConfirmedRevision);

        context.AssertSynchronized();
    }

    [Fact]
    public void CompleteGame_Draw()
    {
        var context = new TestContext();

        context.StartGame();

        context.Play(context.FirstClient, 0);
        context.Play(context.SecondClient, 1);

        context.Play(context.FirstClient, 2);
        context.Play(context.SecondClient, 4);

        context.Play(context.FirstClient, 3);
        context.Play(context.SecondClient, 5);

        context.Play(context.FirstClient, 7);
        context.Play(context.SecondClient, 6);

        context.Play(context.FirstClient, 8);

        Assert.Equal(
            GameStatus.Finished,
            context.FirstConfirmed.Status);

        Assert.True(context.FirstConfirmed.IsDraw);

        Assert.Null(
            context.FirstConfirmed.WinnerPlayerId);

        Assert.Equal(
            9L,
            context.FirstClient.ConfirmedRevision);

        context.AssertSynchronized();
    }

    [Fact]
    public void FinishedGame_AdditionalAction_IsRejected()
    {
        var context = new TestContext();

        context.StartGame();

        context.PlayFirstPlayerWin();

        var submission = context.Submit(
            context.SecondClient,
            8);

        Assert.False(submission.IsSuccess);

        context.AssertSynchronized();
    }

    [Fact]
    public void MissingCommittedAction_HistoryRestoresClient()
    {
        var context = new TestContext();

        context.StartGame();

        // First action reaches only the first client.

        var first = context.Submit(
            context.FirstClient,
            0);

        Assert.True(first.IsSuccess);

        var firstDispatch = context.Commit(
            context.FirstClient,
            first.Request!);

        Assert.True(
            firstDispatch.Response.Result.IsAccepted);

        context.FirstClient.ReceiveActionResponse(
            firstDispatch.Response);

        context.FirstClient.ReceiveCommittedAction(
            firstDispatch.Broadcast!);

        Assert.Equal(
            1L,
            context.FirstClient.ConfirmedRevision);

        Assert.Equal(
            0L,
            context.SecondClient.ConfirmedRevision);

        // Construct the next action directly to simulate
        // another valid request reaching the host.

        var action = new PlaceMarkAction(
            context.SecondClient.LocalGamePlayerId!.Value,
            new PositionId(4));

        var request = new ActionRequest(
            context.SecondClient.SessionId!.Value,
            context.SecondClient.RoundId!.Value,
            ActionRequestId.New(),
            1,
            action.ToData(),
            context.SecondClient.LifecycleVersion!.Value);

        var secondDispatch = context.Host.ReceiveActionRequest(
            context.SecondClient.ClientId,
            request);

        Assert.True(
            secondDispatch.Response.Result.IsAccepted);

        context.FirstClient.ReceiveCommittedAction(
            secondDispatch.Broadcast!);

        context.SecondClient.ReceiveCommittedAction(
            secondDispatch.Broadcast!);

        Assert.True(
            context.SecondClient.RequiresHistory);

        var history = context.Host.ReceiveHistoryRequest(
            context.SecondClient.ClientId,
            context.SecondClient.CreateHistoryRequest());

        context.SecondClient.ReceiveHistoryResponse(
            history);

        Assert.False(
            context.SecondClient.RequiresHistory);

        context.AssertSynchronized();
    }

    [Fact]
    public void SnapshotRequest_RestoresMissingActions()
    {
        var context = new TestContext();

        context.StartGame();

        var submission = context.Submit(
            context.FirstClient,
            0);

        Assert.True(submission.IsSuccess);

        var dispatch = context.Commit(
            context.FirstClient,
            submission.Request!);

        Assert.True(
            dispatch.Response.Result.IsAccepted);

        context.FirstClient.ReceiveActionResponse(
            dispatch.Response);

        // The second client did not receive the commit.

        Assert.Equal(
            0L,
            context.SecondClient.ConfirmedRevision);

        var response = context.Host.ReceiveSnapshotRequest(
            context.SecondClient.ClientId,
            context.SecondClient.CreateSnapshotRequest());

        context.SecondClient.ReceiveSnapshotResponse(
            response);

        Assert.Equal(
            1L,
            context.SecondClient.ConfirmedRevision);

        context.AssertSynchronized();
    }

    [Fact]
    public void Pause_BothClientsRejectActions()
    {
        var context = new TestContext();

        context.StartGame();

        context.ExecuteLifecycle(
            SessionLifecycleCommand.Pause);

        Assert.Equal(
            GameStatus.Paused,
            context.FirstConfirmed.Status);

        Assert.Equal(
            GameStatus.Paused,
            context.SecondConfirmed.Status);

        var submission = context.Submit(
            context.FirstClient,
            0);

        Assert.False(submission.IsSuccess);

        context.AssertSynchronized();
    }

    [Fact]
    public void Resume_AllowsGameplayToContinue()
    {
        var context = new TestContext();

        context.StartGame();

        context.Play(context.FirstClient, 0);

        context.ExecuteLifecycle(
            SessionLifecycleCommand.Pause);

        context.ExecuteLifecycle(
            SessionLifecycleCommand.Resume);

        context.Play(context.SecondClient, 4);

        Assert.Equal(
            2L,
            context.FirstClient.ConfirmedRevision);

        Assert.Equal(
            2L,
            context.FirstClient.LifecycleVersion);

        context.AssertSynchronized();
    }

    [Fact]
    public void Rematch_ResetsBothClients()
    {
        var context = new TestContext();

        var firstRound = context.StartGame();

        context.PlayFirstPlayerWin();

        var rematch = context.ExecuteLifecycle(
            SessionLifecycleCommand.Rematch);

        Assert.Equal(
            firstRound.SessionId,
            rematch.SessionId);

        Assert.NotEqual(
            firstRound.RoundId,
            rematch.RoundId);

        Assert.Equal(
            0L,
            context.FirstClient.ConfirmedRevision);

        Assert.Equal(
            0L,
            context.SecondClient.ConfirmedRevision);

        Assert.Null(
            context.FirstConfirmed.WinnerPlayerId);

        for (var i = 0; i < 9; i++)
        {
            Assert.Null(
                context.FirstConfirmed.GetMarkAt(
                    new PositionId(i)));
        }

        context.AssertSynchronized();

        context.Play(context.FirstClient, 4);

        context.AssertSynchronized();
    }

    [Fact]
    public void ReturnToLobby_PreservesPlayersAndResetsReady()
    {
        var context = new TestContext();

        context.StartGame();

        context.PlayFirstPlayerWin();

        context.ExecuteLifecycle(
            SessionLifecycleCommand.ReturnToLobby);

        Assert.False(context.Host.HasActiveGame);

        Assert.False(context.FirstClient.HasActiveGame);
        Assert.False(context.SecondClient.HasActiveGame);

        Assert.True(context.FirstClient.IsInLobby);
        Assert.True(context.SecondClient.IsInLobby);

        Assert.Null(context.FirstClient.ConfirmedController);
        Assert.Null(context.SecondClient.ConfirmedController);

        Assert.Equal(
            2,
            context.FirstClient.LobbyState!.Players.Count);

        Assert.All(
            context.FirstClient.LobbyState.Players,
            player => Assert.False(player.IsReady));

        Assert.False(context.FirstClient.CanStart);
    }

    [Fact]
    public void CancelGame_CanStartAnotherSession()
    {
        var context = new TestContext();

        var first = context.StartGame();

        context.Play(context.FirstClient, 0);

        context.ExecuteLifecycle(
            SessionLifecycleCommand.CancelGame);

        var second = context.StartGame();

        Assert.NotEqual(
            first.SessionId,
            second.SessionId);

        Assert.Equal(
            0L,
            context.FirstClient.ConfirmedRevision);

        context.AssertSynchronized();
    }

    [Fact]
    public void Disconnect_GuestRetainsGameIdentity()
    {
        var context = new TestContext();

        context.StartGame();

        var playerId = context.SecondClient.LocalPlayerId;

        var gamePlayerId =
            context.SecondClient.LocalGamePlayerId;

        var result = context.Host.Disconnect(
            context.SecondClient.ClientId);

        context.SecondClient.NotifyDisconnected();

        context.BroadcastLobby();

        Assert.True(result.IsSuccess);
        Assert.True(result.CanReconnect);
        Assert.False(result.WasHost);

        Assert.True(context.Host.HasActiveGame);

        Assert.False(context.SecondClient.IsConnected);

        Assert.True(context.SecondClient.HasActiveGame);

        Assert.Equal(
            playerId,
            context.SecondClient.LocalPlayerId);

        Assert.Equal(
            gamePlayerId,
            context.SecondClient.LocalGamePlayerId);

        var disconnectedPlayer =
            context.FirstClient.LobbyState!.Players
                .Single(player => player.Id == playerId);

        Assert.Equal(
            TableTop.Multiplayer.Lobbies.Players
                .LobbyPlayerStatus.Disconnected,
            disconnectedPlayer.Status);

        Assert.NotNull(
            disconnectedPlayer.AssignedSlotId);
    }

    [Fact]
    public void Disconnect_ClientCannotSubmitAction()
    {
        var context = new TestContext();

        context.StartGame();

        context.Play(context.FirstClient, 0);

        context.Host.Disconnect(
            context.SecondClient.ClientId);

        context.SecondClient.NotifyDisconnected();

        var submission = context.Submit(
            context.SecondClient,
            4);

        Assert.False(submission.IsSuccess);
    }

    [Fact]
    public void Reconnect_GuestRestoresSamePlayerAndGame()
    {
        var context = new TestContext();

        context.StartGame();

        var oldClientId =
            context.SecondClient.ClientId;

        var oldPlayerId =
            context.SecondClient.LocalPlayerId;

        var oldGamePlayerId =
            context.SecondClient.LocalGamePlayerId;

        context.Host.Disconnect(oldClientId);

        context.SecondClient.NotifyDisconnected();

        // The host can continue while the guest
        // is disconnected, unless the game is paused.

        context.Play(context.FirstClient, 0);

        var request =
            context.SecondClient.CreateReconnectRequest();

        var newClientId = ClientId.New();

        var result = context.Host.Reconnect(
            newClientId,
            request);

        Assert.True(result.IsSuccess);

        Assert.True(
            context.SecondClient.ReceiveReconnectResult(
                newClientId,
                result));

        context.BroadcastLobby();

        Assert.True(context.SecondClient.IsConnected);

        Assert.Equal(
            newClientId,
            context.SecondClient.ClientId);

        Assert.Equal(
            oldPlayerId,
            context.SecondClient.LocalPlayerId);

        Assert.Equal(
            oldGamePlayerId,
            context.SecondClient.LocalGamePlayerId);

        Assert.Equal(
            1L,
            context.SecondClient.ConfirmedRevision);

        context.Play(context.SecondClient, 4);

        context.AssertSynchronized();
    }

    [Fact]
    public void Reconnect_PausedGame_RestoresPausedState()
    {
        var context = new TestContext();

        context.StartGame();

        context.Host.Disconnect(
            context.SecondClient.ClientId);

        context.SecondClient.NotifyDisconnected();

        context.ExecuteLifecycle(
            SessionLifecycleCommand.Pause);

        var request =
            context.SecondClient.CreateReconnectRequest();

        var newClientId = ClientId.New();

        var result = context.Host.Reconnect(
            newClientId,
            request);

        Assert.True(result.IsSuccess);

        Assert.True(
            context.SecondClient.ReceiveReconnectResult(
                newClientId,
                result));

        Assert.Equal(
            GameStatus.Paused,
            context.SecondConfirmed.Status);

        Assert.Equal(
            context.FirstClient.LifecycleVersion,
            context.SecondClient.LifecycleVersion);

        context.ExecuteLifecycle(
            SessionLifecycleCommand.Resume);

        context.Play(context.FirstClient, 0);

        context.Play(context.SecondClient, 4);

        context.AssertSynchronized();
    }

    [Fact]
    public void Reconnect_DiscardsUnconfirmedPrediction()
    {
        var context = new TestContext();

        context.StartGame();

        context.Play(context.FirstClient, 0);

        var submission = context.Submit(
            context.SecondClient,
            4);

        Assert.True(submission.IsSuccess);

        Assert.True(
            context.SecondClient.HasPendingAction);

        Assert.Equal(
            MarkSymbol.O,
            context.SecondPredicted.GetMarkAt(
                new PositionId(4)));

        // Disconnect before the request reaches the host.

        context.Host.Disconnect(
            context.SecondClient.ClientId);

        context.SecondClient.NotifyDisconnected();

        var request =
            context.SecondClient.CreateReconnectRequest();

        var newClientId = ClientId.New();

        var result = context.Host.Reconnect(
            newClientId,
            request);

        Assert.True(result.IsSuccess);

        Assert.True(
            context.SecondClient.ReceiveReconnectResult(
                newClientId,
                result));

        Assert.False(
            context.SecondClient.HasPendingAction);

        Assert.Null(
            context.SecondPredicted.GetMarkAt(
                new PositionId(4)));

        Assert.Equal(
            1L,
            context.SecondClient.PredictedRevision);

        context.Play(context.SecondClient, 8);

        context.AssertSynchronized();
    }

    [Fact]
    public void Reconnect_AcceptedActionWithLostResponse_IsPreserved()
    {
        var context = new TestContext();

        context.StartGame();

        context.Play(context.FirstClient, 0);

        var submission = context.Submit(
            context.SecondClient,
            4);

        Assert.True(submission.IsSuccess);

        var dispatch = context.Commit(
            context.SecondClient,
            submission.Request!);

        Assert.True(
            dispatch.Response.Result.IsAccepted);

        // Only the first client receives the commit.

        context.FirstClient.ReceiveCommittedAction(
            dispatch.Broadcast!);

        context.Host.Disconnect(
            context.SecondClient.ClientId);

        context.SecondClient.NotifyDisconnected();

        var request =
            context.SecondClient.CreateReconnectRequest();

        var newClientId = ClientId.New();

        var result = context.Host.Reconnect(
            newClientId,
            request);

        Assert.True(result.IsSuccess);

        Assert.True(
            context.SecondClient.ReceiveReconnectResult(
                newClientId,
                result));

        Assert.False(
            context.SecondClient.HasPendingAction);

        Assert.Equal(
            2L,
            context.SecondClient.ConfirmedRevision);

        Assert.Equal(
            MarkSymbol.O,
            context.SecondConfirmed.GetMarkAt(
                new PositionId(4)));

        context.AssertSynchronized();
    }

    [Fact]
    public void Reconnect_NewClientInstance_RestoresGame()
    {
        var context = new TestContext();

        context.StartGame();

        context.Play(context.FirstClient, 0);
        context.Play(context.SecondClient, 4);

        var oldPlayerId =
            context.SecondClient.LocalPlayerId;

        var oldGamePlayerId =
            context.SecondClient.LocalGamePlayerId;

        context.Host.Disconnect(
            context.SecondClient.ClientId);

        context.SecondClient.NotifyDisconnected();

        var request =
            context.SecondClient.CreateReconnectRequest();

        // Simulate a completely new application instance.

        var restartedClient =
            TestContext.CreateClient();

        Assert.False(restartedClient.IsInLobby);
        Assert.False(restartedClient.HasActiveGame);

        var result = context.Host.Reconnect(
            restartedClient.ClientId,
            request);

        Assert.True(result.IsSuccess);

        Assert.True(
            restartedClient.ReceiveReconnectResult(
                restartedClient.ClientId,
                result));

        Assert.True(restartedClient.IsConnected);
        Assert.True(restartedClient.IsInLobby);
        Assert.True(restartedClient.HasActiveGame);

        Assert.Equal(
            oldPlayerId,
            restartedClient.LocalPlayerId);

        Assert.Equal(
            oldGamePlayerId,
            restartedClient.LocalGamePlayerId);

        Assert.Equal(
            2L,
            restartedClient.ConfirmedRevision);

        var controller =
            (TicTacToeGameController)
                restartedClient.ConfirmedController!;

        Assert.Equal(
            MarkSymbol.X,
            controller.GetMarkAt(new PositionId(0)));

        Assert.Equal(
            MarkSymbol.O,
            controller.GetMarkAt(new PositionId(4)));
    }

    [Fact]
    public void Reconnect_CancelledSession_IsRejected()
    {
        var context = new TestContext();

        context.StartGame();

        context.Host.Disconnect(
            context.SecondClient.ClientId);

        context.SecondClient.NotifyDisconnected();

        var request =
            context.SecondClient.CreateReconnectRequest();

        context.ExecuteLifecycle(
            SessionLifecycleCommand.CancelGame);

        var result = context.Host.Reconnect(
            ClientId.New(),
            request);

        Assert.False(result.IsSuccess);

        Assert.Single(
            context.Host.CaptureLobbyState().Players);
    }

    [Fact]
    public void Disconnect_HostClosesEntireSession()
    {
        var context = new TestContext();

        context.StartGame();

        var result = context.Host.Close();

        Assert.True(result.IsSuccess);
        Assert.True(result.WasHost);

        context.FirstClient.NotifyHostClosed();
        context.SecondClient.NotifyHostClosed();

        Assert.True(context.Host.IsClosed);
        Assert.False(context.Host.HasActiveGame);

        Assert.False(context.FirstClient.IsConnected);
        Assert.False(context.SecondClient.IsConnected);

        Assert.False(context.FirstClient.IsInLobby);
        Assert.False(context.SecondClient.IsInLobby);

        Assert.False(context.FirstClient.HasActiveGame);
        Assert.False(context.SecondClient.HasActiveGame);
    }
}
