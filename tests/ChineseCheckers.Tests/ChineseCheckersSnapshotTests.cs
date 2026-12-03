using System;
using System.Collections.Generic;
using System.Linq;
using ChineseCheckers.Actions;
using ChineseCheckers.Snapshots;
using TableTop.Core;
using TableTop.Core.Identifiers;
using TableTop.Core.Snapshots;
using Xunit;

namespace ChineseCheckers.Tests;

public sealed class ChineseCheckersSnapshotTests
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

    private static ChineseCheckersGameController RestoreGame(
        GameSnapshot snapshot)
    {
        var game = new ChineseCheckersGameController();

        game.RestoreSnapshot(snapshot);

        return game;
    }

    private static GameSnapshot ReplaceGameData(
        GameSnapshot snapshot,
        ChineseCheckersSnapshotData gameData)
    {
        return new GameSnapshot(
            snapshot.GameTypeId,
            snapshot.GameVersion,
            snapshot.Status,
            snapshot.Revision,
            snapshot.Turns,
            snapshot.IdFactory,
            snapshot.ActionHistory,
            snapshot.Phases,
            gameData,
            snapshot.FormatVersion);
    }

    private static GameSnapshot ReplacePieces(
        GameSnapshot snapshot,
        IReadOnlyList<ChineseCheckersPieceSnapshot> pieces)
    {
        var data = Assert.IsType<ChineseCheckersSnapshotData>(
            snapshot.GameData);

        return ReplaceGameData(
            snapshot,
            new ChineseCheckersSnapshotData(
                data.Configuration,
                data.BoardId,
                data.PlayerOrder,
                pieces,
                data.WinnerPlayerId));
    }

    private static void ExecuteLegalMove(
        ChineseCheckersGameController game)
    {
        var playerId = game.Turns.CurrentPlayerId!.Value;

        var piece = game.GetPieces(playerId)
            .First(candidate =>
                game.GetLegalMoveDestinations(candidate).Count > 0);

        var destination = game.GetLegalMoveDestinations(piece)[0];

        var result = game.TryExecuteAction(
            new MovePieceAction(
                playerId,
                piece.Id,
                [destination]));

        Assert.True(result.IsSuccess, result.ErrorMessage);
    }

    private static void AssertEquivalentGames(
        ChineseCheckersGameController expected,
        ChineseCheckersGameController actual)
    {
        Assert.Equal(expected.Configuration, actual.Configuration);
        Assert.Equal(expected.Status, actual.Status);
        Assert.Equal(expected.Revision, actual.Revision);
        Assert.Equal(expected.Board.Id, actual.Board.Id);
        Assert.Equal(expected.Board.PositionCount, actual.Board.PositionCount);
        Assert.Equal(expected.WinnerPlayerId, actual.WinnerPlayerId);

        Assert.Equal(
            expected.PlayerOrder.ToArray(),
            actual.PlayerOrder.ToArray());

        Assert.Equal(
            expected.Turns.CaptureSnapshot(),
            actual.Turns.CaptureSnapshot());

        Assert.Equal(
            expected.State.Ids.CaptureSnapshot(),
            actual.State.Ids.CaptureSnapshot());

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

                Assert.NotSame(expectedPiece, actualPiece);
            }
        }

        for (var i = 0; i < expected.Board.PositionCount; i++)
        {
            var positionId = new PositionId(i);

            Assert.Equal(
                expected.Geometry.GetCoordinate(positionId),
                actual.Geometry.GetCoordinate(positionId));

            Assert.Equal(
                expected.BoardLayout.GetRegion(positionId),
                actual.BoardLayout.GetRegion(positionId));

            Assert.Equal(
                expected.Board.GetPosition(positionId).Objects.ToArray(),
                actual.Board.GetPosition(positionId).Objects.ToArray());
        }
    }

    [Fact]
    public void CaptureSnapshot_BeforeStart_Throws()
    {
        var game = new ChineseCheckersGameController();

        Assert.Throws<InvalidOperationException>(
            () => game.CaptureSnapshot());
    }

    [Fact]
    public void CaptureSnapshot_ContainsExpectedGameData()
    {
        var game = CreateGame();

        var snapshot = game.CaptureSnapshot();

        var data = Assert.IsType<ChineseCheckersSnapshotData>(
            snapshot.GameData);

        Assert.Equal("chinesecheckers", snapshot.GameTypeId);
        Assert.Equal(1, snapshot.GameVersion);
        Assert.Equal(game.Configuration, data.Configuration);
        Assert.Equal(game.Board.Id, data.BoardId);
        Assert.Equal(20, data.Pieces.Count);
        Assert.Null(data.WinnerPlayerId);
        Assert.Empty(snapshot.Phases);
        Assert.Empty(snapshot.ActionHistory);
        Assert.Equal(0L, snapshot.Revision);
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(2, 4)]
    [InlineData(3, 4)]
    [InlineData(4, 3)]
    [InlineData(5, 4)]
    [InlineData(6, 4)]
    [InlineData(6, 8)]
    public void RestoreSnapshot_ReconstructsInitialGame(
        int playerCount,
        int armDepth)
    {
        var original = CreateGame(playerCount, armDepth);

        var restored = RestoreGame(original.CaptureSnapshot());

        AssertEquivalentGames(original, restored);

        Assert.NotSame(original.Board, restored.Board);
        Assert.NotSame(original.State, restored.State);
    }

    [Fact]
    public void RestoreSnapshot_AfterMovement_ReconstructsGame()
    {
        var original = CreateGame();

        ExecuteLegalMove(original);
        ExecuteLegalMove(original);
        ExecuteLegalMove(original);

        var restored = RestoreGame(original.CaptureSnapshot());

        AssertEquivalentGames(original, restored);
        Assert.Equal(3L, restored.Revision);
    }

    [Fact]
    public void RestoreSnapshot_AfterMultiJump_ReconstructsGame()
    {
        var original = CreateGame();

        var playerId = original.Turns.CurrentPlayerId!.Value;

        var piece = original.GetPieces(playerId)
            .First(candidate =>
                original.GetLegalJumpDestinations(candidate).Count > 0);

        var preview = original.CreateMovePreview(piece);

        var destination = original.GetLegalJumpDestinations(piece)[0];

        Assert.True(preview.TryMove(destination));
        Assert.True(preview.TryMove(preview.OriginalPositionId));
        Assert.True(preview.TryMove(destination));

        var result = original.TryExecuteAction(preview.CreateAction());

        Assert.True(result.IsSuccess, result.ErrorMessage);

        var restored = RestoreGame(original.CaptureSnapshot());

        AssertEquivalentGames(original, restored);
    }

    [Fact]
    public void RestoreSnapshot_GameCanContinue()
    {
        var original = CreateGame();

        ExecuteLegalMove(original);

        var restored = RestoreGame(original.CaptureSnapshot());

        ExecuteLegalMove(original);
        ExecuteLegalMove(restored);

        AssertEquivalentGames(original, restored);
    }

    [Fact]
    public void RestoreSnapshot_PausedGame_RemainsPaused()
    {
        var original = CreateGame();

        ExecuteLegalMove(original);

        original.Pause();

        var restored = RestoreGame(original.CaptureSnapshot());

        AssertEquivalentGames(original, restored);
        Assert.Equal(GameStatus.Paused, restored.Status);

        restored.Resume();

        ExecuteLegalMove(restored);

        Assert.Equal(GameStatus.InProgress, restored.Status);
        Assert.Equal(2L, restored.Revision);
    }

    [Fact]
    public void CaptureSnapshot_ExcludesUnsubmittedPreview()
    {
        var original = CreateGame();

        var playerId = original.Turns.CurrentPlayerId!.Value;

        var piece = original.GetPieces(playerId)
            .First(candidate =>
                original.GetLegalJumpDestinations(candidate).Count > 0);

        var preview = original.CreateMovePreview(piece);

        var originalPosition = preview.OriginalPositionId;
        var destination = original.GetLegalJumpDestinations(piece)[0];

        Assert.True(preview.TryMove(destination));

        var restored = RestoreGame(original.CaptureSnapshot());

        AssertEquivalentGames(original, restored);

        var restoredPiece = restored.GetPiece(piece.Id);

        Assert.Equal(
            originalPosition,
            restored.GetPiecePosition(restoredPiece));

        Assert.Equal(0L, restored.Revision);
        Assert.Empty(restored.ActionHistory);

        var restoredPreview = restored.CreateMovePreview(restoredPiece);

        Assert.Empty(restoredPreview.Path);
        Assert.False(restoredPreview.CanSubmit);
    }

    [Fact]
    public void RestoreSnapshot_DuplicatePieceIds_Throws()
    {
        var game = CreateGame();

        var snapshot = game.CaptureSnapshot();

        var data = Assert.IsType<ChineseCheckersSnapshotData>(
            snapshot.GameData);

        var pieces = data.Pieces.ToArray();

        pieces[1] = pieces[1] with
        {
            Id = pieces[0].Id
        };

        var invalidSnapshot = ReplacePieces(snapshot, pieces);

        Assert.Throws<ArgumentException>(
            () => RestoreGame(invalidSnapshot));
    }

    [Fact]
    public void RestoreSnapshot_DuplicatePositions_Throws()
    {
        var game = CreateGame();

        var snapshot = game.CaptureSnapshot();

        var data = Assert.IsType<ChineseCheckersSnapshotData>(
            snapshot.GameData);

        var pieces = data.Pieces.ToArray();

        pieces[1] = pieces[1] with
        {
            PositionId = pieces[0].PositionId
        };

        var invalidSnapshot = ReplacePieces(snapshot, pieces);

        Assert.Throws<ArgumentException>(
            () => RestoreGame(invalidSnapshot));
    }

    [Fact]
    public void RestoreSnapshot_InvalidPosition_Throws()
    {
        var game = CreateGame();

        var snapshot = game.CaptureSnapshot();

        var data = Assert.IsType<ChineseCheckersSnapshotData>(
            snapshot.GameData);

        var pieces = data.Pieces.ToArray();

        pieces[0] = pieces[0] with
        {
            PositionId = new PositionId(int.MaxValue)
        };

        var invalidSnapshot = ReplacePieces(snapshot, pieces);

        Assert.Throws<ArgumentException>(
            () => RestoreGame(invalidSnapshot));
    }

    [Fact]
    public void RestoreSnapshot_UnknownPieceOwner_Throws()
    {
        var game = CreateGame();

        var snapshot = game.CaptureSnapshot();

        var data = Assert.IsType<ChineseCheckersSnapshotData>(
            snapshot.GameData);

        var pieces = data.Pieces.ToArray();

        pieces[0] = pieces[0] with
        {
            OwnerPlayerId = new PlayerId(int.MaxValue)
        };

        var invalidSnapshot = ReplacePieces(snapshot, pieces);

        Assert.Throws<ArgumentException>(
            () => RestoreGame(invalidSnapshot));
    }

    [Fact]
    public void RestoreSnapshot_IncorrectPieceCount_Throws()
    {
        var game = CreateGame();

        var snapshot = game.CaptureSnapshot();

        var data = Assert.IsType<ChineseCheckersSnapshotData>(
            snapshot.GameData);

        var pieces = data.Pieces.Skip(1).ToArray();

        var invalidSnapshot = ReplacePieces(snapshot, pieces);

        Assert.Throws<ArgumentException>(
            () => RestoreGame(invalidSnapshot));
    }

    [Fact]
    public void RestoreSnapshot_IncorrectPieceCountPerPlayer_Throws()
    {
        var game = CreateGame();

        var snapshot = game.CaptureSnapshot();

        var data = Assert.IsType<ChineseCheckersSnapshotData>(
            snapshot.GameData);

        var pieces = data.Pieces.ToArray();

        pieces[0] = pieces[0] with
        {
            OwnerPlayerId = game.PlayerOrder[1]
        };

        var invalidSnapshot = ReplacePieces(snapshot, pieces);

        Assert.Throws<ArgumentException>(
            () => RestoreGame(invalidSnapshot));
    }

    [Fact]
    public void RestoreSnapshot_DuplicatePlayers_Throws()
    {
        var game = CreateGame();

        var snapshot = game.CaptureSnapshot();

        var data = Assert.IsType<ChineseCheckersSnapshotData>(
            snapshot.GameData);

        var invalidData = new ChineseCheckersSnapshotData(
            data.Configuration,
            data.BoardId,
            [data.PlayerOrder[0], data.PlayerOrder[0]],
            data.Pieces,
            data.WinnerPlayerId);

        var invalidSnapshot = ReplaceGameData(snapshot, invalidData);

        Assert.Throws<ArgumentException>(
            () => RestoreGame(invalidSnapshot));
    }

    [Fact]
    public void RestoreSnapshot_WinnerHasNotCompletedDestination_Throws()
    {
        var game = CreateGame();

        var snapshot = game.CaptureSnapshot();

        var data = Assert.IsType<ChineseCheckersSnapshotData>(
            snapshot.GameData);

        var invalidData = new ChineseCheckersSnapshotData(
            data.Configuration,
            data.BoardId,
            data.PlayerOrder,
            data.Pieces,
            data.PlayerOrder[0]);

        var invalidSnapshot = ReplaceGameData(snapshot, invalidData);

        Assert.Throws<ArgumentException>(
            () => RestoreGame(invalidSnapshot));
    }

    [Fact]
    public void RestoreSnapshot_FailedRestoration_CanRetry()
    {
        var original = CreateGame();

        var validSnapshot = original.CaptureSnapshot();

        var invalidSnapshot = ReplacePieces(
            validSnapshot,
            Array.Empty<ChineseCheckersPieceSnapshot>());

        var restored = new ChineseCheckersGameController();

        Assert.Throws<ArgumentException>(
            () => restored.RestoreSnapshot(invalidSnapshot));

        Assert.Equal(GameStatus.NotStarted, restored.Status);

        restored.RestoreSnapshot(validSnapshot);

        AssertEquivalentGames(original, restored);
    }

    [Fact]
    public void RestoreSnapshot_IntoStartedGame_Throws()
    {
        var original = CreateGame();
        var target = CreateGame();

        Assert.Throws<InvalidOperationException>(
            () => target.RestoreSnapshot(original.CaptureSnapshot()));
    }
}
