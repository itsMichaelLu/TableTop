using System;
using System.Linq;
using ChineseCheckers.Actions;
using ChineseCheckers.Objects;
using TableTop.Core;
using TableTop.Core.Identifiers;
using Xunit;

namespace ChineseCheckers.Tests;

public sealed class ChineseCheckersMovementTests
{
    private static ChineseCheckersGameController CreateGame(
        int playerCount = 2,
        int armDepth = 4)
    {
        var game = new ChineseCheckersGameController(
            new ChineseCheckersConfiguration(playerCount, armDepth));

        game.Start();

        return game;
    }

    private static ChineseCheckersPiece FindMovablePiece(
        ChineseCheckersGameController game)
    {
        var playerId = game.Turns.CurrentPlayerId!.Value;

        return game.GetPieces(playerId)
            .First(piece => game.GetLegalMoveDestinations(piece).Count > 0);
    }

    private static ChineseCheckersPiece FindJumpablePiece(
        ChineseCheckersGameController game)
    {
        var playerId = game.Turns.CurrentPlayerId!.Value;

        return game.GetPieces(playerId)
            .First(piece => game.GetLegalJumpDestinations(piece).Count > 0);
    }

    [Fact]
    public void MovePiece_ValidStep_MovesPieceAndAdvancesTurn()
    {
        var game = CreateGame();
        var piece = FindMovablePiece(game);

        var destination = game.GetLegalMoveDestinations(piece)[0];

        var action = new MovePieceAction(
            piece.OwnerPlayerId,
            piece.Id,
            [destination]);

        var result = game.TryExecuteAction(action);

        Assert.True(result.IsSuccess, result.ErrorMessage);
        Assert.Equal(destination, game.GetPiecePosition(piece));
        Assert.Equal(game.PlayerOrder[1], game.Turns.CurrentPlayerId);
        Assert.Equal(1L, game.Revision);
        Assert.Single(game.ActionHistory);
    }

    [Fact]
    public void MovePiece_ValidJump_MovesPieceAndAdvancesTurn()
    {
        var game = CreateGame();
        var piece = FindJumpablePiece(game);

        var destination = game.GetLegalJumpDestinations(piece)[0];

        var result = game.TryExecuteAction(
            new MovePieceAction(
                piece.OwnerPlayerId,
                piece.Id,
                [destination]));

        Assert.True(result.IsSuccess, result.ErrorMessage);
        Assert.Equal(destination, game.GetPiecePosition(piece));
        Assert.Equal(game.PlayerOrder[1], game.Turns.CurrentPlayerId);
        Assert.Equal(1L, game.Revision);
    }

    [Fact]
    public void MovePiece_RevisitingPositions_IsAllowed()
    {
        var game = CreateGame();
        var piece = FindJumpablePiece(game);

        var original = game.GetPiecePosition(piece);
        var destination = game.GetLegalJumpDestinations(piece)[0];

        var result = game.TryExecuteAction(
            new MovePieceAction(
                piece.OwnerPlayerId,
                piece.Id,
                [destination, original, destination]));

        Assert.True(result.IsSuccess, result.ErrorMessage);
        Assert.Equal(destination, game.GetPiecePosition(piece));
        Assert.Equal(1L, game.Revision);
        Assert.Single(game.ActionHistory);
    }

    [Fact]
    public void MovePiece_ReturnToOrigin_IsRejected()
    {
        var game = CreateGame();
        var piece = FindJumpablePiece(game);

        var original = game.GetPiecePosition(piece);
        var destination = game.GetLegalJumpDestinations(piece)[0];

        var result = game.TryExecuteAction(
            new MovePieceAction(
                piece.OwnerPlayerId,
                piece.Id,
                [destination, original]));

        Assert.False(result.IsSuccess);
        Assert.Equal(original, game.GetPiecePosition(piece));
        Assert.Equal(0L, game.Revision);
        Assert.Empty(game.ActionHistory);
    }

    [Fact]
    public void MovePiece_EmptyPath_IsRejected()
    {
        var game = CreateGame();
        var piece = FindMovablePiece(game);

        var result = game.TryExecuteAction(
            new MovePieceAction(
                piece.OwnerPlayerId,
                piece.Id,
                []));

        Assert.False(result.IsSuccess);
        Assert.Equal(0L, game.Revision);
    }

    [Fact]
    public void MovePiece_InvalidIntermediatePosition_RejectsEntirePath()
    {
        var game = CreateGame();
        var piece = FindJumpablePiece(game);

        var original = game.GetPiecePosition(piece);
        var destination = game.GetLegalJumpDestinations(piece)[0];

        var invalidPosition = new PositionId(game.Board.PositionCount);

        var result = game.TryExecuteAction(
            new MovePieceAction(
                piece.OwnerPlayerId,
                piece.Id,
                [destination, invalidPosition, original, destination]));

        Assert.False(result.IsSuccess);
        Assert.Equal(original, game.GetPiecePosition(piece));
        Assert.Equal(piece.OwnerPlayerId, game.Turns.CurrentPlayerId);
        Assert.Equal(0L, game.Revision);
        Assert.Empty(game.ActionHistory);
    }

    [Fact]
    public void MovePiece_OccupiedDestination_IsRejected()
    {
        var game = CreateGame();
        var piece = FindMovablePiece(game);

        var occupiedPosition = game.GetPieces(piece.OwnerPlayerId)
            .Where(candidate => candidate.Id != piece.Id)
            .Select(game.GetPiecePosition)
            .First();

        var result = game.TryExecuteAction(
            new MovePieceAction(
                piece.OwnerPlayerId,
                piece.Id,
                [occupiedPosition]));

        Assert.False(result.IsSuccess);
        Assert.Equal(0L, game.Revision);
    }

    [Fact]
    public void MovePiece_UnknownPiece_IsRejected()
    {
        var game = CreateGame();

        var result = game.TryExecuteAction(
            new MovePieceAction(
                game.PlayerOrder[0],
                new GameObjectId(int.MaxValue),
                [new PositionId(0)]));

        Assert.False(result.IsSuccess);
        Assert.Equal(0L, game.Revision);
    }

    [Fact]
    public void MovePiece_OpponentsPiece_IsRejected()
    {
        var game = CreateGame();

        var opponentPiece = game.GetPieces(game.PlayerOrder[1])[0];

        var result = game.TryExecuteAction(
            new MovePieceAction(
                game.PlayerOrder[0],
                opponentPiece.Id,
                [new PositionId(0)]));

        Assert.False(result.IsSuccess);
        Assert.Equal(0L, game.Revision);
    }

    [Fact]
    public void MovePiece_OutOfTurn_IsRejected()
    {
        var game = CreateGame();

        var opponentPiece = game.GetPieces(game.PlayerOrder[1])[0];

        var result = game.TryExecuteAction(
            new MovePieceAction(
                game.PlayerOrder[1],
                opponentPiece.Id,
                [new PositionId(0)]));

        Assert.False(result.IsSuccess);
        Assert.Equal(0L, game.Revision);
    }

    [Fact]
    public void MovePiece_AdjacentStepFollowedByAnotherMove_IsRejected()
    {
        var game = CreateGame();
        var piece = FindMovablePiece(game);

        var original = game.GetPiecePosition(piece);
        var destination = game.GetLegalMoveDestinations(piece)[0];

        var result = game.TryExecuteAction(
            new MovePieceAction(
                piece.OwnerPlayerId,
                piece.Id,
                [destination, original, destination]));

        Assert.False(result.IsSuccess);
        Assert.Equal(original, game.GetPiecePosition(piece));
        Assert.Equal(0L, game.Revision);
    }

    [Fact]
    public void MovePiece_DoesNotRemoveJumpedPieces()
    {
        var game = CreateGame();
        var piece = FindJumpablePiece(game);

        var otherPieces = game.PlayerOrder
            .SelectMany(game.GetPieces)
            .Where(candidate => candidate.Id != piece.Id)
            .ToDictionary(
                candidate => candidate,
                game.GetPiecePosition);

        var destination = game.GetLegalJumpDestinations(piece)[0];

        var result = game.TryExecuteAction(
            new MovePieceAction(
                piece.OwnerPlayerId,
                piece.Id,
                [destination]));

        Assert.True(result.IsSuccess, result.ErrorMessage);

        foreach (var entry in otherPieces)
        {
            Assert.Equal(
                entry.Value,
                game.GetPiecePosition(entry.Key));
        }
    }

    [Fact]
    public void PassTurn_WhenLegalMovesExist_IsRejected()
    {
        var game = CreateGame();
        var playerId = game.PlayerOrder[0];

        Assert.True(game.HasLegalMoves(playerId));
        Assert.False(game.CanPassTurn(playerId));

        var result = game.TryExecuteAction(
            new PassTurnAction(playerId));

        Assert.False(result.IsSuccess);
        Assert.Equal(playerId, game.Turns.CurrentPlayerId);
        Assert.Equal(0L, game.Revision);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void MovePiece_TurnOrderCyclesCorrectly(int playerCount)
    {
        var game = CreateGame(playerCount);

        for (var i = 0; i < playerCount; i++)
        {
            Assert.Equal(
                game.PlayerOrder[i],
                game.Turns.CurrentPlayerId);

            var piece = FindMovablePiece(game);
            var destination = game.GetLegalMoveDestinations(piece)[0];

            var result = game.TryExecuteAction(
                new MovePieceAction(
                    piece.OwnerPlayerId,
                    piece.Id,
                    [destination]));

            Assert.True(result.IsSuccess, result.ErrorMessage);
        }

        Assert.Equal(game.PlayerOrder[0], game.Turns.CurrentPlayerId);
        Assert.Equal((long)playerCount, game.Revision);
    }

    [Fact]
    public void ReplayHistory_ReconstructsEquivalentMovementState()
    {
        var original = CreateGame();

        var piece = FindJumpablePiece(original);

        var startingPosition = original.GetPiecePosition(piece);
        var destination = original.GetLegalJumpDestinations(piece)[0];

        var result = original.TryExecuteAction(
            new MovePieceAction(
                piece.OwnerPlayerId,
                piece.Id,
                [destination, startingPosition, destination]));

        Assert.True(result.IsSuccess, result.ErrorMessage);

        var replayed = new ChineseCheckersGameController(
            original.Configuration);

        replayed.ReplayHistory(original.ActionHistory);

        Assert.Equal(original.Revision, replayed.Revision);
        Assert.Equal(original.Status, replayed.Status);

        Assert.Equal(
            original.Turns.CurrentPlayerId,
            replayed.Turns.CurrentPlayerId);

        foreach (var playerId in original.PlayerOrder)
        {
            foreach (var originalPiece in original.GetPieces(playerId))
            {
                var replayedPiece = replayed.GetPiece(originalPiece.Id);

                Assert.Equal(
                    original.GetPiecePosition(originalPiece),
                    replayed.GetPiecePosition(replayedPiece));
            }
        }
    }
}
