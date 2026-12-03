using System.Diagnostics;
using ChineseCheckers.Actions;
using ChineseCheckers.Multiplayer;
using TableTop.Core;
using TableTop.Core.Identifiers;
using TableTop.Multiplayer.Actions;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Players;
using TableTop.Multiplayer.Sessions;
using TableTop.Networking.Clients;
using TableTop.Networking.Servers;

namespace ChineseCheckers.Tests;

public sealed class ChineseCheckersNetworkIntegrationTests
{
    #region Test Infrastructure

    private sealed class TestContext : IDisposable
    {
        public MultiplayerServer Server { get; }

        public NetworkedGameClient[] Guests { get; }

        public MultiplayerClient HostClient => Server.LocalClient;

        public int PlayerCount => Guests.Length + 1;

        public ChineseCheckersGameController HostConfirmed
            => (ChineseCheckersGameController)HostClient.ConfirmedController!;

        public IEnumerable<MultiplayerClient> Clients
        {
            get
            {
                yield return HostClient;

                foreach (var guest in Guests)
                    yield return guest.Client;
            }
        }

        public TestContext(int playerCount = 2, int armDepth = 2)
        {
            Server = ChineseCheckersMultiplayerFactory.CreateServer(
                new ChineseCheckersConfiguration(playerCount, armDepth),
                "Host");

            Guests = Enumerable.Range(0, playerCount - 1)
                .Select(_ => ChineseCheckersMultiplayerFactory.CreateNetworkedClient())
                .ToArray();

            Server.Start(0);
        }

        public void Pump()
        {
            Server.Update();

            foreach (var guest in Guests)
                guest.Update();
        }

        public void PumpUntil(
            Func<bool> condition,
            int timeoutMilliseconds = 15000)
        {
            var stopwatch = Stopwatch.StartNew();

            while (true)
            {
                Pump();

                if (condition())
                    return;

                if (stopwatch.ElapsedMilliseconds >= timeoutMilliseconds)
                {
                    var errors = string.Join(
                        Environment.NewLine,
                        Guests.Select((guest, index) =>
                            $"Guest {index + 1}: {guest.LastErrorMessage}"));

                    throw new TimeoutException(
                        "Expected multiplayer state was not reached."
                        + Environment.NewLine
                        + errors);
                }

                Thread.Sleep(5);
            }
        }

        public MultiplayerClient GetClient(int clientIndex)
        {
            return clientIndex == 0
                ? HostClient
                : Guests[clientIndex - 1].Client;
        }

        public void Send(int clientIndex, object message)
        {
            if (clientIndex == 0)
                Server.SendLocal(message);
            else
                Guests[clientIndex - 1].Send(message);
        }

        public void JoinAll()
        {
            for (var i = 0; i < Guests.Length; i++)
            {
                Guests[i].Join(
                    "127.0.0.1",
                    Server.LocalPort,
                    $"Guest {i + 1}");
            }

            PumpUntil(() =>
                Guests.All(guest => guest.IsConnected)
                && Clients.All(client =>
                    client.LobbyState?.Players.Count == PlayerCount));
        }

        public void PrepareLobby(bool reverseSlots = false)
        {
            for (var i = 0; i < PlayerCount; i++)
            {
                var slotIndex = reverseSlots
                    ? PlayerCount - 1 - i
                    : i;

                Send(
                    i,
                    GetClient(i).CreateAssignSlotRequest(
                        new PlayerSlotId(slotIndex)));
            }

            PumpUntil(() =>
                Clients.All(client =>
                    client.LobbyState!.Players.All(player =>
                        player.AssignedSlotId is not null)));

            for (var i = 0; i < PlayerCount; i++)
            {
                Send(
                    i,
                    GetClient(i).CreateSetReadyRequest(true));
            }

            PumpUntil(() =>
                HostClient.CanStart
                && Clients.All(client => client.LobbyState!.CanStart));
        }

        public void StartGame(bool reverseSlots = false)
        {
            JoinAll();
            PrepareLobby(reverseSlots);

            Server.SendLocal(HostClient.CreateStartGameRequest());

            PumpUntil(() =>
                Clients.All(client =>
                    client.HasActiveGame && client.IsSynchronized));

            AssertSynchronized();
        }

        public int GetCurrentClientIndex()
        {
            var currentPlayer = HostConfirmed.Turns.CurrentPlayerId;

            for (var i = 0; i < PlayerCount; i++)
            {
                if (GetClient(i).LocalGamePlayerId == currentPlayer)
                    return i;
            }

            throw new InvalidOperationException(
                "No client controls the current player.");
        }

        public ChineseCheckersGameController GetPredictedGame(int clientIndex)
        {
            return (ChineseCheckersGameController)
                GetClient(clientIndex).PredictedController!;
        }

        public MovePieceAction CreateCurrentMove()
        {
            return CreateLegalStep(
                GetPredictedGame(GetCurrentClientIndex()));
        }

        public ActionRequest SubmitMove(
            int clientIndex,
            MovePieceAction action)
        {
            var result = GetClient(clientIndex).SubmitAction(action);

            Assert.True(result.IsSuccess, result.ErrorMessage);

            var request = result.Request!;

            Send(clientIndex, request);

            return request;
        }

        public void MoveCurrentPlayer()
        {
            var expectedRevision = HostConfirmed.Revision + 1;

            SubmitMove(
                GetCurrentClientIndex(),
                CreateCurrentMove());

            WaitForRevision(expectedRevision);

            AssertSynchronized();
        }

        public void WaitForRevision(long revision)
        {
            PumpUntil(() =>
                Clients.All(client =>
                    client.ConfirmedRevision == revision
                    && client.PredictedRevision == revision
                    && client.IsSynchronized
                    && !client.HasPendingAction));
        }

        public void AssertSynchronized()
        {
            var expected = HostConfirmed;

            foreach (var client in Clients)
            {
                Assert.True(client.IsSynchronized);
                Assert.False(client.HasPendingAction);

                var confirmed =
                    Assert.IsType<ChineseCheckersGameController>(
                        client.ConfirmedController);

                var predicted =
                    Assert.IsType<ChineseCheckersGameController>(
                        client.PredictedController);

                AssertEquivalent(expected, confirmed);
                AssertEquivalent(expected, predicted);
            }
        }

        public void Dispose()
        {
            foreach (var guest in Guests)
                guest.Dispose();

            Server.Dispose();
        }
    }

    private static MovePieceAction CreateLegalStep(
        ChineseCheckersGameController game)
    {
        var playerId = game.Turns.CurrentPlayerId!.Value;

        foreach (var piece in game.GetPieces(playerId))
        {
            var destinations = game.GetLegalMoveDestinations(piece);

            if (destinations.Count > 0)
            {
                return new MovePieceAction(
                    playerId,
                    piece.Id,
                    new[] { destinations[0] });
            }
        }

        throw new InvalidOperationException("No legal step found.");
    }

    private static MovePieceAction CreateMultiJump(
        ChineseCheckersGameController game)
    {
        var playerId = game.Turns.CurrentPlayerId!.Value;

        foreach (var piece in game.GetPieces(playerId))
        {
            var destinations = game.GetLegalJumpDestinations(piece);

            if (destinations.Count == 0)
                continue;

            var origin = game.GetPiecePosition(piece);
            var destination = destinations[0];

            // Revisiting positions is legal.
            // Ending at the original position is not.
            return new MovePieceAction(
                playerId,
                piece.Id,
                new[]
                {
                    destination,
                    origin,
                    destination
                });
        }

        throw new InvalidOperationException("No legal jump found.");
    }

    private static void AssertEquivalent(
        ChineseCheckersGameController expected,
        ChineseCheckersGameController actual)
    {
        Assert.Equal(expected.Configuration, actual.Configuration);
        Assert.Equal(expected.Status, actual.Status);
        Assert.Equal(expected.Revision, actual.Revision);
        Assert.Equal(expected.WinnerPlayerId, actual.WinnerPlayerId);
        Assert.Equal(expected.Board.Id, actual.Board.Id);

        Assert.Equal(
            expected.Board.PositionCount,
            actual.Board.PositionCount);

        Assert.Equal(
            expected.Turns.CurrentPlayerId,
            actual.Turns.CurrentPlayerId);

        Assert.Equal(
            expected.PlayerOrder.ToArray(),
            actual.PlayerOrder.ToArray());

        Assert.Equal(
            expected.ActionHistory.ToArray(),
            actual.ActionHistory.ToArray());

        foreach (var playerId in expected.PlayerOrder)
        {
            Assert.Equal(
                expected.GetStartingRegion(playerId),
                actual.GetStartingRegion(playerId));

            Assert.Equal(
                expected.GetDestinationRegion(playerId),
                actual.GetDestinationRegion(playerId));

            Assert.Equal(
                expected.GetCompletedPieceCount(playerId),
                actual.GetCompletedPieceCount(playerId));

            var expectedPieces = expected.GetPieces(playerId);
            var actualPieces = actual.GetPieces(playerId);

            Assert.Equal(expectedPieces.Count, actualPieces.Count);

            foreach (var expectedPiece in expectedPieces)
            {
                var actualPiece = actual.GetPiece(expectedPiece.Id);

                Assert.Equal(
                    expectedPiece.OwnerPlayerId,
                    actualPiece.OwnerPlayerId);

                Assert.Equal(
                    expected.GetPiecePosition(expectedPiece),
                    actual.GetPiecePosition(actualPiece));
            }
        }

        for (var i = 0; i < expected.Board.PositionCount; i++)
        {
            var positionId = new PositionId(i);

            Assert.Equal(
                expected.Geometry.GetCoordinate(positionId),
                actual.Geometry.GetCoordinate(positionId));

            Assert.Equal(
                expected.Board.GetPosition(positionId).Objects.ToArray(),
                actual.Board.GetPosition(positionId).Objects.ToArray());
        }
    }

    #endregion

    #region Configuration and Player Assignment

    [Theory]
    [InlineData(2, 2)]
    [InlineData(2, 4)]
    [InlineData(3, 3)]
    [InlineData(4, 2)]
    [InlineData(5, 2)]
    [InlineData(6, 4)]
    public void StartGame_AllClientsRestoreConfiguration(
        int playerCount,
        int armDepth)
    {
        using var context = new TestContext(playerCount, armDepth);

        context.StartGame();

        foreach (var client in context.Clients)
        {
            var game = Assert.IsType<ChineseCheckersGameController>(
                client.ConfirmedController);

            Assert.Equal(playerCount, game.Configuration.PlayerCount);
            Assert.Equal(armDepth, game.Configuration.ArmDepth);
            Assert.Equal(playerCount, client.PlayerMappings.Count);

            Assert.Equal(
                6 * armDepth * (armDepth + 1) + 1,
                game.Board.PositionCount);
        }

        context.AssertSynchronized();
    }

    [Fact]
    public void StartGame_EveryClientControlsUniquePlayer()
    {
        using var context = new TestContext(6);

        context.StartGame();

        var playerIds = context.Clients
            .Select(client => client.LocalGamePlayerId)
            .ToArray();

        Assert.All(playerIds, playerId => Assert.NotNull(playerId));
        Assert.Equal(6, playerIds.Distinct().Count());
    }

    [Fact]
    public void StartGame_HostDoesNotNeedFirstSlot()
    {
        using var context = new TestContext(6);

        context.StartGame(reverseSlots: true);

        Assert.Equal(
            context.HostConfirmed.PlayerOrder[5],
            context.HostClient.LocalGamePlayerId);

        Assert.Equal(5, context.GetCurrentClientIndex());

        context.MoveCurrentPlayer();

        Assert.Equal(1L, context.HostConfirmed.Revision);
    }

    #endregion

    #region Private Movement Previews

    [Fact]
    public void Preview_HostMovementDoesNotChangeConfirmedState()
    {
        using var context = new TestContext();

        context.StartGame();

        var game = context.GetPredictedGame(0);
        var action = CreateLegalStep(game);
        var piece = game.GetPiece(action.PieceId);
        var origin = game.GetPiecePosition(piece);

        var preview = game.CreateMovePreview(piece);

        Assert.True(preview.TryMove(action.Path[0]));
        Assert.True(preview.CanSubmit);

        context.Pump();

        Assert.Equal(0L, game.Revision);
        Assert.Empty(game.ActionHistory);
        Assert.False(context.HostClient.HasPendingAction);

        Assert.Equal(origin, game.GetPiecePosition(piece));
        Assert.Equal(action.Path[0], preview.CurrentPositionId);

        context.AssertSynchronized();
    }

    [Fact]
    public void Preview_GuestMovementDoesNotChangeOtherClients()
    {
        using var context = new TestContext();

        context.StartGame();
        context.MoveCurrentPlayer();

        Assert.Equal(1, context.GetCurrentClientIndex());

        var game = context.GetPredictedGame(1);
        var action = CreateLegalStep(game);
        var piece = game.GetPiece(action.PieceId);

        var preview = game.CreateMovePreview(piece);

        Assert.True(preview.TryMove(action.Path[0]));

        context.Pump();

        Assert.Equal(1L, context.HostConfirmed.Revision);
        Assert.Equal(1L, game.Revision);
        Assert.False(context.GetClient(1).HasPendingAction);

        context.AssertSynchronized();
    }

    [Fact]
    public void Preview_UndoAndResetDoNotCreateNetworkActions()
    {
        using var context = new TestContext();

        context.StartGame();

        var game = context.GetPredictedGame(0);
        var action = CreateMultiJump(game);
        var piece = game.GetPiece(action.PieceId);

        var preview = game.CreateMovePreview(piece);

        foreach (var positionId in action.Path)
            Assert.True(preview.TryMove(positionId));

        Assert.True(preview.Undo());
        Assert.Equal(2, preview.Path.Count);

        preview.Reset();

        Assert.Empty(preview.Path);
        Assert.Equal(preview.OriginalPositionId, preview.CurrentPositionId);
        Assert.False(preview.CanSubmit);

        context.Pump();

        Assert.Equal(0L, context.HostConfirmed.Revision);
        Assert.False(context.HostClient.HasPendingAction);

        context.AssertSynchronized();
    }

    [Fact]
    public void Preview_IsNotIncludedInSnapshot()
    {
        using var context = new TestContext();

        context.StartGame();

        var game = context.GetPredictedGame(0);
        var action = CreateLegalStep(game);
        var piece = game.GetPiece(action.PieceId);

        var preview = game.CreateMovePreview(piece);

        Assert.True(preview.TryMove(action.Path[0]));

        var restored = new ChineseCheckersGameController();

        restored.RestoreSnapshot(game.CaptureSnapshot());

        AssertEquivalent(game, restored);

        Assert.Equal(
            preview.OriginalPositionId,
            restored.GetPiecePosition(
                restored.GetPiece(piece.Id)));

        Assert.Empty(restored.ActionHistory);
    }

    #endregion

    #region Prediction and Action Distribution

    [Fact]
    public void GuestMove_IsPredictedBeforeHostConfirmation()
    {
        using var context = new TestContext();

        context.StartGame();
        context.MoveCurrentPlayer();

        var guest = context.GetClient(1);
        var game = context.GetPredictedGame(1);
        var action = CreateLegalStep(game);

        var result = guest.SubmitAction(action);

        Assert.True(result.IsSuccess, result.ErrorMessage);
        Assert.True(guest.HasPendingAction);

        Assert.Equal(1L, guest.ConfirmedRevision);
        Assert.Equal(2L, guest.PredictedRevision);
        Assert.Equal(1L, context.HostConfirmed.Revision);

        var predicted = context.GetPredictedGame(1);

        Assert.Equal(
            action.Path[0],
            predicted.GetPiecePosition(
                predicted.GetPiece(action.PieceId)));

        context.Send(1, result.Request!);

        context.WaitForRevision(2);
        context.AssertSynchronized();
    }

    [Fact]
    public void MultiJump_IsCommittedAsSingleAction()
    {
        using var context = new TestContext();

        context.StartGame();

        var game = context.GetPredictedGame(0);
        var action = CreateMultiJump(game);
        var piece = game.GetPiece(action.PieceId);

        var preview = game.CreateMovePreview(piece);

        foreach (var positionId in action.Path)
            Assert.True(preview.TryMove(positionId));

        Assert.True(preview.CanSubmit);
        Assert.Equal(0L, game.Revision);

        var submitted = preview.CreateAction();

        context.SubmitMove(0, submitted);

        context.WaitForRevision(1);

        foreach (var client in context.Clients)
        {
            var confirmed = (ChineseCheckersGameController)
                client.ConfirmedController!;

            var entry = Assert.Single(confirmed.ActionHistory);

            var data = Assert.IsType<MovePieceActionData>(
                entry.ActionData);

            Assert.Equal(3, data.Path.Count);
            Assert.Equal(action.Path.ToArray(), data.Path.ToArray());

            Assert.Equal(
                action.Path[^1],
                confirmed.GetPiecePosition(
                    confirmed.GetPiece(action.PieceId)));
        }

        context.AssertSynchronized();
    }

    [Fact]
    public void PendingAction_SecondSubmission_IsRejected()
    {
        using var context = new TestContext();

        context.StartGame();

        var action = context.CreateCurrentMove();

        var first = context.HostClient.SubmitAction(action);

        Assert.True(first.IsSuccess);
        Assert.True(context.HostClient.HasPendingAction);

        var second = context.HostClient.SubmitAction(action);

        Assert.False(second.IsSuccess);

        context.Send(0, first.Request!);

        context.WaitForRevision(1);
        context.AssertSynchronized();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void MultipleTurns_AllClientsRemainSynchronized(int playerCount)
    {
        using var context = new TestContext(playerCount, 4);

        context.StartGame();

        for (var i = 0; i < playerCount * 2; i++)
        {
            Assert.Equal(i % playerCount, context.GetCurrentClientIndex());

            context.MoveCurrentPlayer();
        }

        Assert.Equal(playerCount * 2L, context.HostConfirmed.Revision);

        context.AssertSynchronized();
    }

    #endregion

    #region Permissions and Invalid Requests

    [Fact]
    public void ImpersonatedPlayer_IsRejectedLocally()
    {
        using var context = new TestContext();

        context.StartGame();

        var action = context.CreateCurrentMove();

        var result = context.GetClient(1).SubmitAction(action);

        Assert.False(result.IsSuccess);
        Assert.False(context.GetClient(1).HasPendingAction);

        context.AssertSynchronized();
    }

    [Fact]
    public void IllegalPass_IsRejectedLocally()
    {
        using var context = new TestContext();

        context.StartGame();

        var action = new PassTurnAction(
            context.HostClient.LocalGamePlayerId!.Value);

        var result = context.HostClient.SubmitAction(action);

        Assert.False(result.IsSuccess);
        Assert.False(context.HostClient.HasPendingAction);

        context.AssertSynchronized();
    }

    [Fact]
    public void InvalidMovement_HostRejectsRawRequest()
    {
        using var context = new TestContext();

        context.StartGame();
        context.MoveCurrentPlayer();

        var guest = context.GetClient(1);
        var game = context.GetPredictedGame(1);

        var playerId = guest.LocalGamePlayerId!.Value;
        var piece = game.GetPieces(playerId)[0];

        var request = new ActionRequest(
            guest.SessionId!.Value,
            guest.RoundId!.Value,
            ActionRequestId.New(),
            guest.ConfirmedRevision!.Value,
            new MovePieceActionData(
                playerId,
                piece.Id,
                new[] { new PositionId(999999) }),
            guest.LifecycleVersion!.Value);

        // Bypass local validation.
        context.Send(1, request);

        // A legitimate request follows on the same connection.
        context.MoveCurrentPlayer();

        Assert.Equal(2L, context.HostConfirmed.Revision);

        var committed = Assert.IsType<MovePieceActionData>(
            context.HostConfirmed.ActionHistory[1].ActionData);

        Assert.NotEqual(new PositionId(999999), committed.Path[0]);

        context.AssertSynchronized();
    }

    [Fact]
    public void ImpersonatedPlayer_HostRejectsRawRequest()
    {
        using var context = new TestContext();

        context.StartGame();

        var guest = context.GetClient(1);
        var hostAction = context.CreateCurrentMove();

        var request = new ActionRequest(
            guest.SessionId!.Value,
            guest.RoundId!.Value,
            ActionRequestId.New(),
            guest.ConfirmedRevision!.Value,
            hostAction.ToData(),
            guest.LifecycleVersion!.Value);

        context.Send(1, request);

        context.MoveCurrentPlayer();
        context.MoveCurrentPlayer();

        Assert.Equal(2L, context.HostConfirmed.Revision);

        context.AssertSynchronized();
    }

    [Fact]
    public void DuplicateGuestRequest_DoesNotCommitTwice()
    {
        using var context = new TestContext();

        context.StartGame();
        context.MoveCurrentPlayer();

        var request = context.SubmitMove(
            1,
            context.CreateCurrentMove());

        context.Send(1, request);

        context.WaitForRevision(2);

        // Advance until it is the guest's turn again.
        context.MoveCurrentPlayer();

        context.Send(1, request);

        context.MoveCurrentPlayer();

        Assert.Equal(4L, context.HostConfirmed.Revision);
        Assert.Equal(4, context.HostConfirmed.ActionHistory.Count);

        context.AssertSynchronized();
    }

    [Fact]
    public void DuplicateRequest_EquivalentPath_DoesNotCommitTwice()
    {
        using var context = new TestContext();

        context.StartGame();

        var action = CreateMultiJump(context.GetPredictedGame(0));

        var request = context.SubmitMove(0, action);

        var data = new MovePieceActionData(
            action.ActorPlayerId,
            action.PieceId,
            action.Path.ToArray());

        var duplicate = new ActionRequest(
            request.SessionId,
            request.RoundId,
            request.RequestId,
            request.ExpectedRevision,
            data,
            request.ExpectedLifecycleVersion);

        Assert.Equal(request.ActionData, duplicate.ActionData);
        Assert.NotSame(request.ActionData, duplicate.ActionData);

        context.Send(0, duplicate);

        context.WaitForRevision(1);

        context.MoveCurrentPlayer();
        context.MoveCurrentPlayer();

        Assert.Equal(3L, context.HostConfirmed.Revision);

        context.AssertSynchronized();
    }

    #endregion

    #region Lifecycle and Synchronization

    [Fact]
    public void PauseAndResume_PreservesCommittedState()
    {
        using var context = new TestContext();

        context.StartGame();
        context.MoveCurrentPlayer();

        context.Server.SendLocal(
            context.HostClient.CreateLifecycleRequest(
                SessionLifecycleCommand.Pause));

        context.PumpUntil(() =>
            context.Clients.All(client =>
                client.ConfirmedController?.Status == GameStatus.Paused));

        context.AssertSynchronized();

        Assert.Equal(1L, context.HostConfirmed.Revision);

        context.Server.SendLocal(
            context.HostClient.CreateLifecycleRequest(
                SessionLifecycleCommand.Resume));

        context.PumpUntil(() =>
            context.Clients.All(client =>
                client.ConfirmedController?.Status == GameStatus.InProgress
                && client.IsSynchronized));

        context.MoveCurrentPlayer();

        Assert.Equal(2L, context.HostConfirmed.Revision);
    }

    [Fact]
    public void SnapshotSynchronization_RestoresCompleteBoard()
    {
        using var context = new TestContext(3, 4);

        context.StartGame();

        for (var i = 0; i < 6; i++)
            context.MoveCurrentPlayer();

        var guest = context.GetClient(1);
        var previousController = guest.ConfirmedController;

        context.Send(1, guest.CreateSnapshotRequest());

        context.PumpUntil(() =>
            !ReferenceEquals(
                previousController,
                guest.ConfirmedController)
            && guest.IsSynchronized);

        Assert.Equal(6L, guest.ConfirmedRevision);

        context.AssertSynchronized();
    }

    [Fact]
    public void Reconnection_RestoresPlayerAndBoardState()
    {
        using var context = new TestContext(3, 4);

        context.StartGame();

        for (var i = 0; i < 3; i++)
            context.MoveCurrentPlayer();

        var guest = context.Guests[0];

        var lobbyPlayerId = guest.Client.LocalPlayerId;
        var gamePlayerId = guest.Client.LocalGamePlayerId;

        guest.Disconnect();

        context.PumpUntil(() =>
            context.HostClient.LobbyState!.Players.Any(player =>
                player.Id == lobbyPlayerId
                && player.Status == LobbyPlayerStatus.Disconnected));

        context.Server.SendLocal(
            context.HostClient.CreateLifecycleRequest(
                SessionLifecycleCommand.Pause));

        context.PumpUntil(() =>
            context.HostConfirmed.Status == GameStatus.Paused);

        guest.Reconnect(
            "127.0.0.1",
            context.Server.LocalPort);

        context.PumpUntil(() =>
            guest.IsConnected
            && guest.Client.IsSynchronized
            && context.Clients.All(client =>
                client.ConfirmedController?.Status == GameStatus.Paused));

        Assert.Equal(lobbyPlayerId, guest.Client.LocalPlayerId);
        Assert.Equal(gamePlayerId, guest.Client.LocalGamePlayerId);
        Assert.Equal(3L, guest.Client.ConfirmedRevision);

        context.AssertSynchronized();

        context.Server.SendLocal(
            context.HostClient.CreateLifecycleRequest(
                SessionLifecycleCommand.Resume));

        context.PumpUntil(() =>
            context.Clients.All(client =>
                client.ConfirmedController?.Status == GameStatus.InProgress
                && client.IsSynchronized));

        context.MoveCurrentPlayer();

        Assert.Equal(4L, context.HostConfirmed.Revision);

        context.AssertSynchronized();
    }

    [Fact]
    public void CancelGame_ClearsActiveGame()
    {
        using var context = new TestContext();

        context.StartGame();
        context.MoveCurrentPlayer();

        context.Server.SendLocal(
            context.HostClient.CreateLifecycleRequest(
                SessionLifecycleCommand.CancelGame));

        context.PumpUntil(() =>
            context.Clients.All(client =>
                !client.HasActiveGame && client.IsInLobby));

        foreach (var client in context.Clients)
        {
            Assert.Null(client.ConfirmedController);
            Assert.Null(client.PredictedController);
            Assert.False(client.HasPendingAction);
        }

        context.PrepareLobby();

        context.Server.SendLocal(
            context.HostClient.CreateStartGameRequest());

        context.PumpUntil(() =>
            context.Clients.All(client =>
                client.HasActiveGame && client.IsSynchronized));

        Assert.Equal(0L, context.HostConfirmed.Revision);
        Assert.Empty(context.HostConfirmed.ActionHistory);

        context.AssertSynchronized();
    }

    #endregion
}
