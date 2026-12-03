using System;
using System.Linq;
using ChineseCheckers.Actions;
using ChineseCheckers.Snapshots;
using TableTop.Core;
using TableTop.Core.Geometry;
using TableTop.Core.Identifiers;
using TableTop.Core.Snapshots;
using Xunit;

namespace ChineseCheckers.Tests;

public sealed class ChineseCheckersAdvancedMovementTests
{
    private static ChineseCheckersGameController CreateGame(
        int playerCount = 2)
    {
        var game = new ChineseCheckersGameController(
            new ChineseCheckersConfiguration(playerCount, 1));

        game.Start();

        return game;
    }

    private static ChineseCheckersGameController ArrangeGame(
        ChineseCheckersGameController original,
        params (GameObjectId PieceId, HexCoordinate Coordinate)[] placements)
    {
        var snapshot = original.CaptureSnapshot();

        var data = Assert.IsType<ChineseCheckersSnapshotData>(
            snapshot.GameData);

        var pieces = data.Pieces.ToArray();

        foreach (var placement in placements)
        {
            var index = Array.FindIndex(
                pieces,
                piece => piece.Id == placement.PieceId);

            if (index < 0)
                throw new ArgumentException("Unknown piece ID.");

            pieces[index] = pieces[index] with
            {
                PositionId = original.Geometry.GetPositionId(
                    placement.Coordinate)
            };
        }

        var arrangedData = new ChineseCheckersSnapshotData(
            data.Configuration,
            data.BoardId,
            data.PlayerOrder,
            pieces,
            data.WinnerPlayerId);

        var arrangedSnapshot = new GameSnapshot(
            snapshot.GameTypeId,
            snapshot.GameVersion,
            snapshot.Status,
            snapshot.Revision,
            snapshot.Turns,
            snapshot.IdFactory,
            snapshot.ActionHistory,
            snapshot.Phases,
            arrangedData,
            snapshot.FormatVersion);

        var game = new ChineseCheckersGameController();

        game.RestoreSnapshot(arrangedSnapshot);

        return game;
    }

    [Fact]
    public void MovePiece_CanJumpOverOpponent()
    {
        var original = CreateGame();

        var playerId = original.PlayerOrder[0];
        var opponentId = original.PlayerOrder[1];

        var pieceId = original.GetPieces(playerId)[0].Id;
        var opponentPieceId = original.GetPieces(opponentId)[0].Id;

        var game = ArrangeGame(
            original,
            (pieceId, new HexCoordinate(-1, 0)),
            (opponentPieceId, new HexCoordinate(0, 0)));

        var piece = game.GetPiece(pieceId);

        var destination = game.Geometry.GetPositionId(
            new HexCoordinate(1, 0));

        Assert.Contains(
            destination,
            game.GetLegalJumpDestinations(piece));

        var result = game.TryExecuteAction(
            new MovePieceAction(
                playerId,
                pieceId,
                [destination]));

        Assert.True(result.IsSuccess, result.ErrorMessage);

        Assert.Equal(destination, game.GetPiecePosition(piece));

        Assert.Equal(
            new HexCoordinate(0, 0),
            game.Geometry.GetCoordinate(
                game.GetPiecePosition(
                    game.GetPiece(opponentPieceId))));
    }

    [Fact]
    public void MovePiece_CannotJumpOverEmptyPosition()
    {
        var original = CreateGame();

        var playerId = original.PlayerOrder[0];
        var pieceId = original.GetPieces(playerId)[0].Id;

        var game = ArrangeGame(
            original,
            (pieceId, new HexCoordinate(-1, 0)));

        var destination = game.Geometry.GetPositionId(
            new HexCoordinate(1, 0));

        var result = game.TryExecuteAction(
            new MovePieceAction(
                playerId,
                pieceId,
                [destination]));

        Assert.False(result.IsSuccess);
        Assert.Equal(0L, game.Revision);
    }

    [Fact]
    public void MovePiece_EnteringDestination_WinsGame()
    {
        var original = CreateGame();

        var playerId = original.PlayerOrder[0];
        var opponentId = original.PlayerOrder[1];

        var pieceId = original.GetPieces(playerId)[0].Id;
        var opponentPieceId = original.GetPieces(opponentId)[0].Id;

        var game = ArrangeGame(
            original,
            (pieceId, new HexCoordinate(-1, 1)),
            (opponentPieceId, new HexCoordinate(0, 0)));

        var destination = game.GetDestinationPositions(playerId)[0];

        var result = game.TryExecuteAction(
            new MovePieceAction(
                playerId,
                pieceId,
                [destination]));

        Assert.True(result.IsSuccess, result.ErrorMessage);

        Assert.Equal(GameStatus.Finished, game.Status);
        Assert.Equal(playerId, game.WinnerPlayerId);
        Assert.True(game.HasCompletedDestination(playerId));
        Assert.Null(game.Turns.CurrentPlayerId);
        Assert.Equal(1L, game.Revision);
    }

    [Fact]
    public void Preview_EnteringDestination_DoesNotWinUntilSubmitted()
    {
        var original = CreateGame();

        var playerId = original.PlayerOrder[0];
        var opponentId = original.PlayerOrder[1];

        var pieceId = original.GetPieces(playerId)[0].Id;
        var opponentPieceId = original.GetPieces(opponentId)[0].Id;

        var game = ArrangeGame(
            original,
            (pieceId, new HexCoordinate(-1, 1)),
            (opponentPieceId, new HexCoordinate(0, 0)));

        var preview = game.CreateMovePreview(game.GetPiece(pieceId));

        var destination = game.GetDestinationPositions(playerId)[0];

        Assert.True(preview.TryMove(destination));
        Assert.True(preview.CanSubmit);

        Assert.Null(game.WinnerPlayerId);
        Assert.Equal(GameStatus.InProgress, game.Status);
        Assert.False(game.HasCompletedDestination(playerId));

        var result = game.TryExecuteAction(preview.CreateAction());

        Assert.True(result.IsSuccess, result.ErrorMessage);

        Assert.Equal(GameStatus.Finished, game.Status);
        Assert.Equal(playerId, game.WinnerPlayerId);
        Assert.False(preview.IsValid);
    }

    [Fact]
    public void MovePiece_OpponentBlockingDestination_PreventsVictory()
    {
        var original = CreateGame();

        var playerId = original.PlayerOrder[0];
        var pieceId = original.GetPieces(playerId)[0].Id;

        var game = ArrangeGame(
            original,
            (pieceId, new HexCoordinate(-1, 1)));

        var destination = game.GetDestinationPositions(playerId)[0];

        Assert.True(game.IsPositionOccupied(destination));

        var result = game.TryExecuteAction(
            new MovePieceAction(
                playerId,
                pieceId,
                [destination]));

        Assert.False(result.IsSuccess);
        Assert.Null(game.WinnerPlayerId);
        Assert.False(game.HasCompletedDestination(playerId));
        Assert.Equal(GameStatus.InProgress, game.Status);
    }

    [Fact]
    public void MovePiece_CanEnterUnusedRegion()
    {
        var original = CreateGame();

        var playerId = original.PlayerOrder[0];
        var pieceId = original.GetPieces(playerId)[0].Id;

        var game = ArrangeGame(
            original,
            (pieceId, new HexCoordinate(1, 0)));

        var destination = game.Geometry.GetPositionId(
            new HexCoordinate(2, -1));

        var result = game.TryExecuteAction(
            new MovePieceAction(
                playerId,
                pieceId,
                [destination]));

        Assert.True(result.IsSuccess, result.ErrorMessage);

        Assert.Equal(
            destination,
            game.GetPiecePosition(game.GetPiece(pieceId)));
    }

    [Fact]
    public void PassTurn_WhenNoLegalMovesExist_AdvancesTurn()
    {
        var original = CreateGame(6);

        var playerId = original.PlayerOrder[0];

        var pieces = original.PlayerOrder
            .Select(id => original.GetPieces(id)[0])
            .ToArray();

        var game = ArrangeGame(
            original,
            (pieces[0].Id, new HexCoordinate(1, -2)),
            (pieces[1].Id, new HexCoordinate(0, -1)),
            (pieces[2].Id, new HexCoordinate(1, -1)),
            (pieces[3].Id, new HexCoordinate(-1, 0)),
            (pieces[4].Id, new HexCoordinate(1, 0)),
            (pieces[5].Id, new HexCoordinate(0, 0)));

        Assert.False(game.HasLegalMoves(playerId));
        Assert.True(game.CanPassTurn(playerId));

        var result = game.TryExecuteAction(
            new PassTurnAction(playerId));

        Assert.True(result.IsSuccess, result.ErrorMessage);

        Assert.Equal(game.PlayerOrder[1], game.Turns.CurrentPlayerId);
        Assert.Equal(1L, game.Revision);
        Assert.Single(game.ActionHistory);
    }

    [Fact]
    public void RestoreSnapshot_FinishedGame_PreservesWinner()
    {
        var original = CreateGame();

        var playerId = original.PlayerOrder[0];
        var opponentId = original.PlayerOrder[1];

        var pieceId = original.GetPieces(playerId)[0].Id;
        var opponentPieceId = original.GetPieces(opponentId)[0].Id;

        var game = ArrangeGame(
            original,
            (pieceId, new HexCoordinate(-1, 1)),
            (opponentPieceId, new HexCoordinate(0, 0)));

        var destination = game.GetDestinationPositions(playerId)[0];

        var result = game.TryExecuteAction(
            new MovePieceAction(
                playerId,
                pieceId,
                [destination]));

        Assert.True(result.IsSuccess, result.ErrorMessage);

        var restored = new ChineseCheckersGameController();

        restored.RestoreSnapshot(game.CaptureSnapshot());

        Assert.Equal(GameStatus.Finished, restored.Status);
        Assert.Equal(playerId, restored.WinnerPlayerId);
        Assert.True(restored.HasCompletedDestination(playerId));
        Assert.Equal(game.Revision, restored.Revision);
        Assert.Null(restored.Turns.CurrentPlayerId);
    }

    [Fact]
    public void Rematch_InvalidatesPreviousPreview()
    {
        var original = CreateGame();

        var playerId = original.PlayerOrder[0];
        var opponentId = original.PlayerOrder[1];

        var pieceId = original.GetPieces(playerId)[0].Id;
        var opponentPieceId = original.GetPieces(opponentId)[0].Id;

        var game = ArrangeGame(
            original,
            (pieceId, new HexCoordinate(-1, 1)),
            (opponentPieceId, new HexCoordinate(0, 0)));

        var preview = game.CreateMovePreview(game.GetPiece(pieceId));

        var destination = game.GetDestinationPositions(playerId)[0];

        Assert.True(preview.TryMove(destination));

        var result = game.TryExecuteAction(preview.CreateAction());

        Assert.True(result.IsSuccess, result.ErrorMessage);

        game.Rematch();

        Assert.Equal(GameStatus.InProgress, game.Status);
        Assert.Null(game.WinnerPlayerId);
        Assert.Equal(0L, game.Revision);
        Assert.Empty(game.ActionHistory);

        Assert.False(preview.IsValid);

        Assert.Equal(
            game.GetStartingPositions(playerId)[0],
            game.GetPiecePosition(game.GetPiece(pieceId)));
    }
}
