using ChineseCheckers.Actions;
using ChineseCheckers.Multiplayer.Adapters;
using TableTop.Core.Identifiers;
using TableTop.Core.Snapshots;
using TableTop.Multiplayer.Actions;
using TableTop.Multiplayer.Adapters;
using TableTop.Multiplayer.Identifiers;

namespace ChineseCheckers.Tests;

public sealed class ChineseCheckersPredictionTests
{
    private static ClientActionCoordinator CreateCoordinator()
    {
        var game = new ChineseCheckersGameController(
            new ChineseCheckersConfiguration(2, 2));

        game.Start();

        var mappings = game.PlayerOrder
            .Select(playerId => new GamePlayerMapping(
                LobbyPlayerId.New(),
                playerId))
            .ToArray();

        return new ClientActionCoordinator(
            Guid.NewGuid(),
            Guid.NewGuid(),
            mappings[0].LobbyPlayerId,
            game.CaptureSnapshot(),
            () => new ChineseCheckersGameController(),
            controller => new ChineseCheckersMultiplayerAdapter(
                (ChineseCheckersGameController)controller,
                mappings));
    }

    private static MovePieceAction CreateMove(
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

        throw new InvalidOperationException("No legal move found.");
    }

    [Fact]
    public void RejectedPrediction_RestoresOriginalPiecePosition()
    {
        var coordinator = CreateCoordinator();

        var confirmed = (ChineseCheckersGameController)
            coordinator.ConfirmedController;

        var action = CreateMove(confirmed);

        var originalPosition = confirmed.GetPiecePosition(
            confirmed.GetPiece(action.PieceId));

        var result = coordinator.Submit(action);

        Assert.True(result.IsSuccess);
        Assert.True(coordinator.HasPendingAction);

        var predicted = (ChineseCheckersGameController)
            coordinator.PredictedController;

        Assert.Equal(
            action.Path[0],
            predicted.GetPiecePosition(
                predicted.GetPiece(action.PieceId)));

        Assert.Equal(0L, coordinator.ConfirmedRevision);
        Assert.Equal(1L, coordinator.PredictedRevision);

        var request = result.Request!;

        coordinator.ReceiveResponse(
            new ActionResponse(
                request.SessionId,
                request.RoundId,
                request.RequestId,
                ActionSubmissionResult.Rejected(
                    0,
                    "The host rejected the movement.")));

        Assert.False(coordinator.HasPendingAction);
        Assert.True(coordinator.IsSynchronized);

        Assert.Equal(0L, coordinator.ConfirmedRevision);
        Assert.Equal(0L, coordinator.PredictedRevision);

        var restored = (ChineseCheckersGameController)
            coordinator.PredictedController;

        Assert.Equal(
            originalPosition,
            restored.GetPiecePosition(
                restored.GetPiece(action.PieceId)));

        Assert.Empty(restored.ActionHistory);

        Assert.Equal(
            "The host rejected the movement.",
            coordinator.LastRejectionReason);
    }

    [Fact]
    public void RejectedPrediction_CanSubmitAnotherAction()
    {
        var coordinator = CreateCoordinator();

        var game = (ChineseCheckersGameController)
            coordinator.PredictedController;

        var action = CreateMove(game);

        var first = coordinator.Submit(action);

        Assert.True(first.IsSuccess);

        var request = first.Request!;

        coordinator.ReceiveResponse(
            new ActionResponse(
                request.SessionId,
                request.RoundId,
                request.RequestId,
                ActionSubmissionResult.Rejected(0, "Rejected.")));

        var second = coordinator.Submit(action);

        Assert.True(second.IsSuccess);
        Assert.True(coordinator.HasPendingAction);

        Assert.NotEqual(
            request.RequestId,
            second.Request!.RequestId);

        Assert.Null(coordinator.LastRejectionReason);
    }

    [Fact]
    public void AcceptedPrediction_ReconcilesCompleteAction()
    {
        var coordinator = CreateCoordinator();

        var game = (ChineseCheckersGameController)
            coordinator.ConfirmedController;

        var action = CreateMove(game);

        var authoritative = new ChineseCheckersGameController();

        authoritative.RestoreSnapshot(game.CaptureSnapshot());

        var result = coordinator.Submit(action);

        Assert.True(result.IsSuccess);

        Assert.True(
            authoritative.TryExecuteAction(action).IsSuccess);

        var entry = Assert.Single(authoritative.ActionHistory);

        var request = result.Request!;

        coordinator.ReceiveResponse(
            new ActionResponse(
                request.SessionId,
                request.RoundId,
                request.RequestId,
                ActionSubmissionResult.Accepted(entry)));

        Assert.False(coordinator.HasPendingAction);
        Assert.True(coordinator.IsSynchronized);

        Assert.Equal(1L, coordinator.ConfirmedRevision);
        Assert.Equal(1L, coordinator.PredictedRevision);

        Assert.Equal(
            authoritative.ActionHistory.ToArray(),
            coordinator.ConfirmedController.ActionHistory.ToArray());

        Assert.Equal(
            authoritative.ActionHistory.ToArray(),
            coordinator.PredictedController.ActionHistory.ToArray());
    }

    [Fact]
    public void RejectedPrediction_NewerHostRevision_RequiresHistory()
    {
        var coordinator = CreateCoordinator();

        var game = (ChineseCheckersGameController)
            coordinator.ConfirmedController;

        var result = coordinator.Submit(CreateMove(game));

        Assert.True(result.IsSuccess);

        var request = result.Request!;

        coordinator.ReceiveResponse(
            new ActionResponse(
                request.SessionId,
                request.RoundId,
                request.RequestId,
                ActionSubmissionResult.Rejected(
                    1,
                    "Stale revision.")));

        Assert.False(coordinator.HasPendingAction);
        Assert.False(coordinator.IsSynchronized);
        Assert.True(coordinator.RequiresHistory);

        Assert.Equal(0L, coordinator.ConfirmedRevision);
        Assert.Equal(0L, coordinator.PredictedRevision);

        var historyRequest = coordinator.CreateHistoryRequest();

        Assert.Equal(0L, historyRequest.AfterRevision);
    }

    [Fact]
    public void SnapshotRecovery_DiscardsPendingPrediction()
    {
        var coordinator = CreateCoordinator();

        var game = (ChineseCheckersGameController)
            coordinator.ConfirmedController;

        var snapshot = game.CaptureSnapshot();

        var result = coordinator.Submit(CreateMove(game));

        Assert.True(result.IsSuccess);
        Assert.True(coordinator.HasPendingAction);

        Assert.True(coordinator.ApplySnapshot(
            coordinator.SessionId,
            coordinator.RoundId,
            snapshot));

        Assert.False(coordinator.HasPendingAction);
        Assert.True(coordinator.IsSynchronized);

        Assert.Equal(0L, coordinator.ConfirmedRevision);
        Assert.Equal(0L, coordinator.PredictedRevision);

        Assert.Empty(coordinator.PredictedController.ActionHistory);
    }

    [Fact]
    public void SnapshotAwareRestorer_ReceivesSnapshotAndCreatesIndependentControllers()
    {
        var game = new ChineseCheckersGameController(
            new ChineseCheckersConfiguration(3, 2));

        game.Start();

        var snapshot = game.CaptureSnapshot();

        var mappings = game.PlayerOrder
            .Select(playerId => new GamePlayerMapping(LobbyPlayerId.New(), playerId))
            .ToArray();

        var receivedSnapshots = new List<GameSnapshot>();

        var coordinator = ClientActionCoordinator.CreateWithSnapshotRestorer(
            Guid.NewGuid(),
            Guid.NewGuid(),
            mappings[0].LobbyPlayerId,
            snapshot,
            received =>
            {
                receivedSnapshots.Add(received);

                var controller = new ChineseCheckersGameController();

                controller.RestoreSnapshot(received);

                return controller;
            },
            controller => new ChineseCheckersMultiplayerAdapter(
                (ChineseCheckersGameController)controller, mappings));

        Assert.Equal(2, receivedSnapshots.Count);
        Assert.All(receivedSnapshots, received => Assert.Same(snapshot, received));

        var confirmed = Assert.IsType<ChineseCheckersGameController>(
            coordinator.ConfirmedController);

        var predicted = Assert.IsType<ChineseCheckersGameController>(
            coordinator.PredictedController);

        Assert.NotSame(game, confirmed);
        Assert.NotSame(confirmed, predicted);

        Assert.Equal(game.Configuration, confirmed.Configuration);
        Assert.Equal(game.Configuration, predicted.Configuration);

        Assert.Equal(0L, coordinator.ConfirmedRevision);
        Assert.Equal(0L, coordinator.PredictedRevision);
    }

    [Fact]
    public void SnapshotAwareRestorer_IsUsedDuringPredictionAndRejection()
    {
        var game = new ChineseCheckersGameController(
            new ChineseCheckersConfiguration(2, 2));

        game.Start();

        var mappings = game.PlayerOrder
            .Select(playerId => new GamePlayerMapping(LobbyPlayerId.New(), playerId))
            .ToArray();

        var restorationCount = 0;

        var coordinator = ClientActionCoordinator.CreateWithSnapshotRestorer(
            Guid.NewGuid(),
            Guid.NewGuid(),
            mappings[0].LobbyPlayerId,
            game.CaptureSnapshot(),
            snapshot =>
            {
                restorationCount++;

                var controller = new ChineseCheckersGameController();

                controller.RestoreSnapshot(snapshot);

                return controller;
            },
            controller => new ChineseCheckersMultiplayerAdapter(
                (ChineseCheckersGameController)controller, mappings));

        var countBeforeSubmission = restorationCount;

        var confirmed = (ChineseCheckersGameController)coordinator.ConfirmedController;
        var result = coordinator.Submit(CreateMove(confirmed));

        Assert.True(result.IsSuccess, result.ErrorMessage);
        Assert.True(restorationCount > countBeforeSubmission);

        Assert.Equal(0L, coordinator.ConfirmedRevision);
        Assert.Equal(1L, coordinator.PredictedRevision);

        var countBeforeRejection = restorationCount;
        var request = result.Request!;

        coordinator.ReceiveResponse(new ActionResponse(
            request.SessionId,
            request.RoundId,
            request.RequestId,
            ActionSubmissionResult.Rejected(0, "Rejected for testing.")));

        Assert.True(restorationCount > countBeforeRejection);

        Assert.False(coordinator.HasPendingAction);
        Assert.True(coordinator.IsSynchronized);

        Assert.Equal(0L, coordinator.ConfirmedRevision);
        Assert.Equal(0L, coordinator.PredictedRevision);
    }

    [Fact]
    public void SnapshotAwareRestorer_RejectsUnrestoredController()
    {
        var game = new ChineseCheckersGameController(
            new ChineseCheckersConfiguration(2, 2));

        game.Start();

        var mappings = game.PlayerOrder
            .Select(playerId => new GamePlayerMapping(LobbyPlayerId.New(), playerId))
            .ToArray();

        Assert.Throws<InvalidOperationException>(() =>
            ClientActionCoordinator.CreateWithSnapshotRestorer(
                Guid.NewGuid(),
                Guid.NewGuid(),
                mappings[0].LobbyPlayerId,
                game.CaptureSnapshot(),
                _ => new ChineseCheckersGameController(),
                controller => new ChineseCheckersMultiplayerAdapter(
                    (ChineseCheckersGameController)controller, mappings)));
    }
}
