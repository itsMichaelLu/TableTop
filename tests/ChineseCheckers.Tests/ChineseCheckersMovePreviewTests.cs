using System;
using System.Linq;
using ChineseCheckers.Movement;
using TableTop.Core;
using TableTop.Core.Identifiers;
using Xunit;

namespace ChineseCheckers.Tests;

public sealed class ChineseCheckersMovePreviewTests
{
    private static ChineseCheckersGameController CreateGame()
    {
        var game = new ChineseCheckersGameController();

        game.Start();

        return game;
    }

    private static ChineseCheckersMovePreview CreateJumpPreview(
        ChineseCheckersGameController game,
        out PositionId destination)
    {
        var playerId = game.Turns.CurrentPlayerId!.Value;

        var piece = game.GetPieces(playerId)
            .First(candidate =>
                game.GetLegalJumpDestinations(candidate).Count > 0);

        destination = game.GetLegalJumpDestinations(piece)[0];

        return game.CreateMovePreview(piece);
    }

    [Fact]
    public void CreatePreview_InitialState_IsCorrect()
    {
        var game = CreateGame();

        var preview = CreateJumpPreview(game, out _);

        Assert.True(preview.IsValid);
        Assert.False(preview.CanUndo);
        Assert.False(preview.CanSubmit);

        Assert.Equal(game.Revision, preview.BaseRevision);
        Assert.Equal(preview.OriginalPositionId, preview.CurrentPositionId);
        Assert.Empty(preview.Path);
    }

    [Fact]
    public void TryMove_DoesNotModifyCommittedGameState()
    {
        var game = CreateGame();

        var preview = CreateJumpPreview(game, out var destination);

        var originalPosition = preview.OriginalPositionId;
        var piece = game.GetPiece(preview.PieceId);

        Assert.True(preview.TryMove(destination));

        Assert.Equal(destination, preview.CurrentPositionId);
        Assert.Equal(originalPosition, game.GetPiecePosition(piece));

        Assert.Equal(0L, game.Revision);
        Assert.Empty(game.ActionHistory);
        Assert.Equal(preview.PlayerId, game.Turns.CurrentPlayerId);
        Assert.Equal(GameStatus.InProgress, game.Status);
        Assert.Null(game.WinnerPlayerId);
    }

    [Fact]
    public void TryMove_VirtualOccupancy_IsCorrect()
    {
        var game = CreateGame();

        var preview = CreateJumpPreview(game, out var destination);

        Assert.True(preview.TryMove(destination));

        Assert.False(
            preview.IsPositionOccupied(preview.OriginalPositionId));

        Assert.True(
            preview.IsPositionOccupied(destination));

        Assert.True(
            game.IsPositionOccupied(preview.OriginalPositionId));

        Assert.False(
            game.IsPositionOccupied(destination));
    }

    [Fact]
    public void TryMove_CanJumpBackToOriginalPosition()
    {
        var game = CreateGame();

        var preview = CreateJumpPreview(game, out var destination);

        Assert.True(preview.TryMove(destination));

        Assert.Contains(
            preview.OriginalPositionId,
            preview.GetLegalDestinations());

        Assert.True(
            preview.TryMove(preview.OriginalPositionId));

        Assert.Equal(
            preview.OriginalPositionId,
            preview.CurrentPositionId);

        Assert.True(
            preview.IsPositionOccupied(preview.OriginalPositionId));

        Assert.False(preview.CanSubmit);
        Assert.True(preview.CanUndo);
        Assert.Equal(2, preview.Path.Count);
    }

    [Fact]
    public void TryMove_CanJumpAgainAfterReturningToOrigin()
    {
        var game = CreateGame();

        var preview = CreateJumpPreview(game, out var destination);

        Assert.True(preview.TryMove(destination));
        Assert.True(preview.TryMove(preview.OriginalPositionId));
        Assert.True(preview.TryMove(destination));

        Assert.True(preview.CanSubmit);
        Assert.Equal(3, preview.Path.Count);
    }

    [Fact]
    public void TryMove_InvalidPosition_DoesNotChangePreview()
    {
        var game = CreateGame();

        var preview = CreateJumpPreview(game, out _);

        Assert.False(
            preview.TryMove(new PositionId(int.MaxValue)));

        Assert.Empty(preview.Path);
        Assert.Equal(preview.OriginalPositionId, preview.CurrentPositionId);
    }

    [Fact]
    public void TryMove_AdjacentStep_PreventsFurtherMovement()
    {
        var game = CreateGame();

        var piece = game.GetPieces(game.PlayerOrder[0])
            .First(candidate =>
                game.GetLegalMoveDestinations(candidate).Count > 0);

        var destination = game.GetLegalMoveDestinations(piece)[0];

        var preview = game.CreateMovePreview(piece);

        Assert.True(preview.TryMove(destination));
        Assert.True(preview.IsAdjacentMove);
        Assert.True(preview.CanSubmit);

        Assert.Empty(preview.GetLegalDestinations());

        Assert.False(
            preview.TryMove(preview.OriginalPositionId));

        Assert.Single(preview.Path);
    }

    [Fact]
    public void Undo_RemovesOnlyLastMovement()
    {
        var game = CreateGame();

        var preview = CreateJumpPreview(game, out var destination);

        Assert.True(preview.TryMove(destination));
        Assert.True(preview.TryMove(preview.OriginalPositionId));

        Assert.True(preview.Undo());

        Assert.Equal(destination, preview.CurrentPositionId);
        Assert.Single(preview.Path);
        Assert.True(preview.CanSubmit);
    }

    [Fact]
    public void Undo_AllMovements_RestoresInitialPreview()
    {
        var game = CreateGame();

        var preview = CreateJumpPreview(game, out var destination);

        Assert.True(preview.TryMove(destination));
        Assert.True(preview.TryMove(preview.OriginalPositionId));

        Assert.True(preview.Undo());
        Assert.True(preview.Undo());

        Assert.False(preview.Undo());
        Assert.False(preview.CanSubmit);
        Assert.Empty(preview.Path);

        Assert.Equal(
            preview.OriginalPositionId,
            preview.CurrentPositionId);
    }

    [Fact]
    public void Reset_ClearsEntirePath()
    {
        var game = CreateGame();

        var preview = CreateJumpPreview(game, out var destination);

        Assert.True(preview.TryMove(destination));
        Assert.True(preview.TryMove(preview.OriginalPositionId));
        Assert.True(preview.TryMove(destination));

        preview.Reset();

        Assert.Empty(preview.Path);
        Assert.False(preview.CanSubmit);
        Assert.False(preview.CanUndo);
        Assert.Equal(preview.OriginalPositionId, preview.CurrentPositionId);
    }

    [Fact]
    public void CreateAction_EmptyPreview_Throws()
    {
        var game = CreateGame();

        var preview = CreateJumpPreview(game, out _);

        Assert.Throws<InvalidOperationException>(
            () => preview.CreateAction());
    }

    [Fact]
    public void CreateAction_ReturnToOrigin_Throws()
    {
        var game = CreateGame();

        var preview = CreateJumpPreview(game, out var destination);

        Assert.True(preview.TryMove(destination));
        Assert.True(preview.TryMove(preview.OriginalPositionId));

        Assert.Throws<InvalidOperationException>(
            () => preview.CreateAction());
    }

    [Fact]
    public void CreateAction_CopiesPreviewPath()
    {
        var game = CreateGame();

        var preview = CreateJumpPreview(game, out var destination);

        Assert.True(preview.TryMove(destination));

        var action = preview.CreateAction();

        preview.Reset();

        Assert.Single(action.Path);
        Assert.Equal(destination, action.Path[0]);
        Assert.Empty(preview.Path);
    }

    [Fact]
    public void SubmitPreview_CommitsExactlyOneAction()
    {
        var game = CreateGame();

        var preview = CreateJumpPreview(game, out var destination);

        Assert.True(preview.TryMove(destination));
        Assert.True(preview.TryMove(preview.OriginalPositionId));
        Assert.True(preview.TryMove(destination));

        var result = game.TryExecuteAction(preview.CreateAction());

        Assert.True(result.IsSuccess, result.ErrorMessage);
        Assert.Equal(1L, game.Revision);
        Assert.Single(game.ActionHistory);

        Assert.Equal(
            destination,
            game.GetPiecePosition(game.GetPiece(preview.PieceId)));

        Assert.False(preview.IsValid);
        Assert.False(preview.CanSubmit);
    }

    [Fact]
    public void Preview_GamePaused_IsInvalidated()
    {
        var game = CreateGame();

        var preview = CreateJumpPreview(game, out var destination);

        Assert.True(preview.TryMove(destination));

        game.Pause();

        Assert.False(preview.IsValid);
        Assert.False(preview.CanSubmit);
        Assert.Empty(preview.GetLegalDestinations());

        game.Resume();

        Assert.False(preview.IsValid);
    }

    [Fact]
    public void Preview_ExplicitInvalidation_PreventsFurtherOperations()
    {
        var game = CreateGame();

        var preview = CreateJumpPreview(game, out var destination);

        preview.Invalidate();

        Assert.False(preview.IsValid);
        Assert.False(preview.TryMove(destination));
        Assert.False(preview.CanSubmit);
        Assert.False(preview.Undo());
    }

    [Fact]
    public void Preview_AnotherActionCommitted_IsInvalidated()
    {
        var game = CreateGame();

        var first = CreateJumpPreview(game, out var firstDestination);
        var second = CreateJumpPreview(game, out var secondDestination);

        Assert.True(first.TryMove(firstDestination));
        Assert.True(second.TryMove(secondDestination));

        var result = game.TryExecuteAction(first.CreateAction());

        Assert.True(result.IsSuccess, result.ErrorMessage);

        Assert.False(first.IsValid);
        Assert.False(second.IsValid);
    }

    [Fact]
    public void CreatePreview_OpponentsPiece_Throws()
    {
        var game = CreateGame();

        var piece = game.GetPieces(game.PlayerOrder[1])[0];

        Assert.Throws<InvalidOperationException>(
            () => game.CreateMovePreview(piece));
    }

    [Fact]
    public void CreatePreview_PieceFromAnotherGame_Throws()
    {
        var first = CreateGame();
        var second = CreateGame();

        var piece = second.GetPieces(second.PlayerOrder[0])[0];

        Assert.Throws<InvalidOperationException>(
            () => first.CreateMovePreview(piece));
    }
}
