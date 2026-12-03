using ChineseCheckers.Actions;
using ChineseCheckers.Multiplayer.Adapters;
using TableTop.Core.Identifiers;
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
}
