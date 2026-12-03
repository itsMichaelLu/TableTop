using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
using TableTop.Core.Snapshots;
using TableTop.Persistence;
using TableTop.Persistence.Serialization;

using TicTacToe;
using TicTacToe.Actions;
using TicTacToe.Persistence;
using TicTacToe.Snapshots;
using Xunit;

namespace TicTacToe.Tests;

public sealed class TicTacToeGameControllerTests
{
    private static TicTacToeGameController CreateStartedGame()
    {
        var game = new TicTacToeGameController();
        game.Start();
        return game;
    }

    private static void PlayMove(
        TicTacToeGameController game,
        PlayerId playerId,
        int position)
    {
        var result = game.TryExecuteAction(
            new PlaceMarkAction(
                playerId,
                new PositionId(position)));

        Assert.True(
            result.IsSuccess,
            result.ErrorMessage ?? "Expected the move to succeed.");
    }

    private static void PlayMoves(
        TicTacToeGameController game,
        int[] positions)
    {
        for (var i = 0; i < positions.Length; i++)
        {
            var playerId = i % 2 == 0
                ? game.PlayerOneId
                : game.PlayerTwoId;

            PlayMove(game, playerId, positions[i]);
        }
    }

    private static void AssertMoveRejected(
        TicTacToeGameController game,
        PlayerId playerId,
        int position)
    {
        var result = game.TryExecuteAction(
            new PlaceMarkAction(
                playerId,
                new PositionId(position)));

        Assert.False(result.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    // ---------------------------------------------------------
    // Initialization
    // ---------------------------------------------------------

    [Fact]
    public void Start_InitializesGame()
    {
        var game = CreateStartedGame();

        Assert.Equal(9, game.Board.PositionCount);

        Assert.NotEqual(game.PlayerOneId, game.PlayerTwoId);

        Assert.True(game.State.TryGetPlayer(game.PlayerOneId, out _));
        Assert.True(game.State.TryGetPlayer(game.PlayerTwoId, out _));

        Assert.True(game.State.TryGetGameArea(game.Board.Id, out _));

        Assert.Null(game.WinnerPlayerId);
        Assert.False(game.IsDraw);

        for (var i = 0; i < 9; i++)
        {
            Assert.Null(game.GetMarkAt(new PositionId(i)));
        }
    }

    // ---------------------------------------------------------
    // Valid moves and turn management
    // ---------------------------------------------------------

    [Fact]
    public void PlaceMark_RegistersAndPlacesMark()
    {
        var game = CreateStartedGame();

        PlayMove(game, game.PlayerOneId, 4);

        Assert.Equal(MarkSymbol.X, game.GetMarkAt(new PositionId(4)));

        var position = game.Board.GetPosition(new PositionId(4));

        Assert.Single(position.Objects);

        Assert.True(
            game.State.TryGetGameObject(position.Objects[0], out _));
    }

    [Fact]
    public void PlaceMark_AlternatesPlayers()
    {
        var game = CreateStartedGame();

        PlayMove(game, game.PlayerOneId, 0);

        AssertMoveRejected(game, game.PlayerOneId, 1);

        PlayMove(game, game.PlayerTwoId, 1);

        Assert.Equal(MarkSymbol.X, game.GetMarkAt(new PositionId(0)));
        Assert.Equal(MarkSymbol.O, game.GetMarkAt(new PositionId(1)));
    }

    [Fact]
    public void PlaceMark_GeneratesUniqueObjectIds()
    {
        var game = CreateStartedGame();

        PlayMove(game, game.PlayerOneId, 0);
        PlayMove(game, game.PlayerTwoId, 1);

        var firstObjectId =
            game.Board.GetPosition(new PositionId(0)).Objects[0];

        var secondObjectId =
            game.Board.GetPosition(new PositionId(1)).Objects[0];

        Assert.NotEqual(firstObjectId, secondObjectId);
    }

    // ---------------------------------------------------------
    // Invalid moves
    // ---------------------------------------------------------

    [Fact]
    public void PlaceMark_RejectsUnregisteredPlayer()
    {
        var game = CreateStartedGame();

        var unknownPlayerId = new PlayerId(999);

        AssertMoveRejected(game, unknownPlayerId, 0);

        Assert.Null(game.GetMarkAt(new PositionId(0)));

        // The failed move must not prevent the actual first player
        // from taking their turn.
        PlayMove(game, game.PlayerOneId, 0);
    }

    [Fact]
    public void PlaceMark_RejectsWrongPlayer()
    {
        var game = CreateStartedGame();

        AssertMoveRejected(game, game.PlayerTwoId, 0);

        Assert.Null(game.GetMarkAt(new PositionId(0)));

        PlayMove(game, game.PlayerOneId, 0);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(9)]
    public void PlaceMark_RejectsInvalidPosition(int position)
    {
        var game = CreateStartedGame();

        AssertMoveRejected(game, game.PlayerOneId, position);

        Assert.Null(game.GetMarkAt(new PositionId(0)));

        PlayMove(game, game.PlayerOneId, 0);
    }

    [Fact]
    public void PlaceMark_RejectsOccupiedPosition()
    {
        var game = CreateStartedGame();

        PlayMove(game, game.PlayerOneId, 0);

        AssertMoveRejected(game, game.PlayerTwoId, 0);

        Assert.Equal(MarkSymbol.X, game.GetMarkAt(new PositionId(0)));

        // The second player should still be able to make a valid move.
        PlayMove(game, game.PlayerTwoId, 1);
    }

    // ---------------------------------------------------------
    // Win detection
    // ---------------------------------------------------------

    [Theory]
    // Horizontal rows
    [InlineData(0, 3, 1, 4, 2)]
    [InlineData(3, 0, 4, 1, 5)]
    [InlineData(6, 0, 7, 1, 8)]

    // Vertical columns
    [InlineData(0, 1, 3, 2, 6)]
    [InlineData(1, 0, 4, 2, 7)]
    [InlineData(2, 0, 5, 1, 8)]

    // Diagonals
    [InlineData(0, 1, 4, 2, 8)]
    [InlineData(2, 0, 4, 1, 6)]
    public void PlaceMark_DetectsPlayerOneWin(
        int move1,
        int move2,
        int move3,
        int move4,
        int move5)
    {
        var game = CreateStartedGame();

        PlayMoves(game, [move1, move2, move3, move4, move5]);

        Assert.Equal(game.PlayerOneId, game.WinnerPlayerId);
        Assert.False(game.IsDraw);
    }

    [Fact]
    public void PlaceMark_DetectsPlayerTwoWin()
    {
        var game = CreateStartedGame();

        // Player Two completes the top row.
        PlayMoves(game, [3, 0, 4, 1, 8, 2]);

        Assert.Equal(game.PlayerTwoId, game.WinnerPlayerId);
        Assert.False(game.IsDraw);
    }

    // ---------------------------------------------------------
    // Draw detection
    // ---------------------------------------------------------

    [Fact]
    public void PlaceMark_DetectsDraw()
    {
        var game = CreateStartedGame();

        // This sequence fills the board without creating a winning line.
        PlayMoves(game, [0, 4, 8, 2, 6, 3, 5, 7, 1]);

        Assert.True(game.IsDraw);
        Assert.Null(game.WinnerPlayerId);

        for (var i = 0; i < 9; i++)
        {
            Assert.NotNull(game.GetMarkAt(new PositionId(i)));
        }
    }

    // ---------------------------------------------------------
    // Game completion
    // ---------------------------------------------------------

    [Fact]
    public void PlaceMark_RejectsMovesAfterWinning()
    {
        var game = CreateStartedGame();

        PlayMoves(game, [0, 3, 1, 4, 2]);

        Assert.Equal(game.PlayerOneId, game.WinnerPlayerId);

        // Position 5 is empty, but the game has already finished.
        AssertMoveRejected(game, game.PlayerTwoId, 5);

        Assert.Null(game.GetMarkAt(new PositionId(5)));
        Assert.Equal(game.PlayerOneId, game.WinnerPlayerId);
    }

    [Fact]
    public void PlaceMark_RejectsMovesAfterDraw()
    {
        var game = CreateStartedGame();

        PlayMoves(game, [0, 4, 8, 2, 6, 3, 5, 7, 1]);

        Assert.True(game.IsDraw);

        // The board is full, and the game is finished.
        AssertMoveRejected(game, game.PlayerTwoId, 0);

        Assert.True(game.IsDraw);
    }

    // ---------------------------------------------------------
    // Rematches
    // ---------------------------------------------------------

    [Fact]
    public void Rematch_CreatesFreshGameState()
    {
        var game = CreateStartedGame();

        PlayMoves(game, [0, 3, 1, 4, 2]);

        Assert.Equal(game.PlayerOneId, game.WinnerPlayerId);

        var previousState = game.State;

        game.Rematch();

        Assert.NotSame(previousState, game.State);

        Assert.Null(game.WinnerPlayerId);
        Assert.False(game.IsDraw);

        for (var i = 0; i < 9; i++)
        {
            Assert.Null(game.GetMarkAt(new PositionId(i)));
        }

        // The rematch should be playable again.
        PlayMove(game, game.PlayerOneId, 4);

        Assert.Equal(MarkSymbol.X, game.GetMarkAt(new PositionId(4)));
    }


    // ---------------------------------------------------------
    // History
    // ---------------------------------------------------------

    [Fact]
    public void PlaceMark_AddsActionToHistory()
    {
        var game = CreateStartedGame();

        PlayMove(game, game.PlayerOneId, 4);

        Assert.Equal(1, game.Revision);
        Assert.Single(game.ActionHistory);

        var entry = game.ActionHistory[0];

        Assert.Equal(1, entry.Revision);

        var actionData = Assert.IsType<PlaceMarkActionData>(
            entry.ActionData);

        Assert.Equal(game.PlayerOneId, actionData.ActorPlayerId);
        Assert.Equal(new PositionId(4), actionData.PositionId);
    }

    [Fact]
    public void PlaceMark_InvalidAction_DoesNotChangeHistory()
    {
        var game = CreateStartedGame();

        AssertMoveRejected(game, game.PlayerTwoId, 0);

        Assert.Equal(0, game.Revision);
        Assert.Empty(game.ActionHistory);
    }

    [Fact]
    public void Rematch_ClearsActionHistory()
    {
        var game = CreateStartedGame();

        PlayMoves(game, [0, 3, 1, 4, 2]);

        Assert.Equal(5, game.Revision);
        Assert.Equal(5, game.ActionHistory.Count);

        game.Rematch();

        Assert.Equal(0, game.Revision);
        Assert.Empty(game.ActionHistory);
    }

    [Fact]
    public void ReplayHistory_ReconstructsGame()
    {
        var originalGame = CreateStartedGame();

        PlayMoves(originalGame, [0, 3, 1, 4, 2]);

        var replayedGame = new TicTacToeGameController();

        replayedGame.ReplayHistory(originalGame.ActionHistory);

        Assert.Equal(originalGame.Status, replayedGame.Status);

        Assert.Equal(originalGame.Revision, replayedGame.Revision);

        Assert.Equal(
            originalGame.ActionHistory.Count,
            replayedGame.ActionHistory.Count);

        Assert.Equal(
            originalGame.WinnerPlayerId,
            replayedGame.WinnerPlayerId);

        Assert.Equal(originalGame.IsDraw, replayedGame.IsDraw);

        Assert.Equal(
            originalGame.Turns.CurrentPlayerId,
            replayedGame.Turns.CurrentPlayerId);

        Assert.Equal(
            originalGame.Turns.TurnNumber,
            replayedGame.Turns.TurnNumber);

        for (var i = 0; i < 9; i++)
        {
            var positionId = new PositionId(i);

            Assert.Equal(
                originalGame.GetMarkAt(positionId),
                replayedGame.GetMarkAt(positionId));
        }
    }

    [Fact]
    public void ReplayHistory_ReconstructsInProgressGame()
    {
        var originalGame = CreateStartedGame();

        PlayMoves(originalGame, [0, 4, 8]);

        var replayedGame = new TicTacToeGameController();

        replayedGame.ReplayHistory(originalGame.ActionHistory);

        Assert.Equal(GameStatus.InProgress, replayedGame.Status);

        Assert.Equal(3, replayedGame.Revision);

        Assert.Equal(
            originalGame.Turns.CurrentPlayerId,
            replayedGame.Turns.CurrentPlayerId);

        for (var i = 0; i < 9; i++)
        {
            var positionId = new PositionId(i);

            Assert.Equal(
                originalGame.GetMarkAt(positionId),
                replayedGame.GetMarkAt(positionId));
        }
    }

    [Fact]
    public void ReplayHistory_InvalidRevision_Throws()
    {
        var originalGame = CreateStartedGame();

        PlayMove(originalGame, originalGame.PlayerOneId, 0);

        var invalidHistory = new[]
        {
        new GameActionHistoryEntry(
            2,
            originalGame.ActionHistory[0].ActionData)
    };

        var replayedGame = new TicTacToeGameController();

        Assert.Throws<ArgumentException>(
            () => replayedGame.ReplayHistory(invalidHistory));

        Assert.Equal(GameStatus.NotStarted, replayedGame.Status);
    }

    [Fact]
    public void ReplayHistory_AlreadyStarted_Throws()
    {
        var game = CreateStartedGame();

        Assert.Throws<InvalidOperationException>(
            () => game.ReplayHistory(game.ActionHistory));
    }

    [Fact]
    public void ReplayHistory_InvalidAction_RollsBackEntireReplay()
    {
        var originalGame = CreateStartedGame();

        PlayMove(originalGame, originalGame.PlayerOneId, 0);

        var invalidHistory = new[]
        {
        originalGame.ActionHistory[0],

        new GameActionHistoryEntry(
            2,
            new PlaceMarkActionData(
                originalGame.PlayerOneId,
                new PositionId(1)))
        };

        var replayedGame = new TicTacToeGameController();

        Assert.Throws<InvalidOperationException>(
            () => replayedGame.ReplayHistory(invalidHistory));

        // The controller should remain initialized but have no moves.
        Assert.Equal(GameStatus.InProgress, replayedGame.Status);

        Assert.Equal(0, replayedGame.Revision);
        Assert.Empty(replayedGame.ActionHistory);

        for (var i = 0; i < 9; i++)
        {
            Assert.Null(
                replayedGame.GetMarkAt(new PositionId(i)));
        }
    }

    [Fact]
    public void RestoreSnapshot_InProgressGame_RestoresCompleteState()
    {
        var game = CreateStartedGame();

        PlayMoves(game, [0, 4, 8]);

        var snapshot = game.CaptureSnapshot();

        var restored = new TicTacToeGameController();
        restored.RestoreSnapshot(snapshot);

        Assert.Equal(GameStatus.InProgress, restored.Status);

        Assert.Equal(game.PlayerOneId, restored.PlayerOneId);
        Assert.Equal(game.PlayerTwoId, restored.PlayerTwoId);

        Assert.Equal(game.Board.Id, restored.Board.Id);

        Assert.Equal(game.Turns.CurrentPlayerId, restored.Turns.CurrentPlayerId);
        Assert.Equal(game.Turns.TurnNumber, restored.Turns.TurnNumber);

        Assert.Equal(game.Revision, restored.Revision);
        Assert.Equal(game.ActionHistory.Count, restored.ActionHistory.Count);

        Assert.Equal(MarkSymbol.X, restored.GetMarkAt(new PositionId(0)));
        Assert.Equal(MarkSymbol.O, restored.GetMarkAt(new PositionId(4)));
        Assert.Equal(MarkSymbol.X, restored.GetMarkAt(new PositionId(8)));

        for (var i = 0; i < 9; i++)
        {
            Assert.Equal(
                game.GetMarkAt(new PositionId(i)),
                restored.GetMarkAt(new PositionId(i)));
        }

        // Continue playing after restoration.
        var currentPlayer = restored.Turns.CurrentPlayerId!.Value;

        PlayMove(restored, currentPlayer, 1);

        Assert.Equal(4, restored.Revision);
        Assert.Equal(4, restored.ActionHistory.Count);

        // The ID factory must continue from the saved counter.
        var newMarkId = restored.Board
            .GetPosition(new PositionId(1))
            .Objects[0];

        Assert.Equal(new GameObjectId(4), newMarkId);
    }

    [Fact]
    public void RestoreSnapshot_FinishedGame_RestoresResult()
    {
        var game = CreateStartedGame();

        PlayMoves(game, [0, 3, 1, 4, 2]);

        Assert.Equal(GameStatus.Finished, game.Status);

        var snapshot = game.CaptureSnapshot();

        var restored = new TicTacToeGameController();
        restored.RestoreSnapshot(snapshot);

        Assert.Equal(GameStatus.Finished, restored.Status);

        Assert.Equal(game.PlayerOneId, restored.WinnerPlayerId);
        Assert.False(restored.IsDraw);

        Assert.Equal(5, restored.Revision);
        Assert.Equal(5, restored.ActionHistory.Count);

        Assert.Equal(MarkSymbol.X, restored.GetMarkAt(new PositionId(0)));
        Assert.Equal(MarkSymbol.X, restored.GetMarkAt(new PositionId(1)));
        Assert.Equal(MarkSymbol.X, restored.GetMarkAt(new PositionId(2)));

        Assert.Equal(MarkSymbol.O, restored.GetMarkAt(new PositionId(3)));
        Assert.Equal(MarkSymbol.O, restored.GetMarkAt(new PositionId(4)));

        AssertMoveRejected(
            restored,
            restored.PlayerTwoId,
            5);
    }


    [Fact]
    public void RestoreSnapshot_PausedGame_RestoresPausedState()
    {
        var game = CreateStartedGame();

        PlayMoves(game, [0, 4]);

        game.Pause();

        var snapshot = game.CaptureSnapshot();

        var restored = new TicTacToeGameController();
        restored.RestoreSnapshot(snapshot);

        Assert.Equal(GameStatus.Paused, restored.Status);

        Assert.Equal(
            game.Turns.CurrentPlayerId,
            restored.Turns.CurrentPlayerId);

        Assert.Equal(2, restored.Revision);

        // Resume and continue playing.
        restored.Resume();

        var currentPlayer = restored.Turns.CurrentPlayerId!.Value;

        PlayMove(restored, currentPlayer, 8);

        Assert.Equal(GameStatus.InProgress, restored.Status);
        Assert.Equal(3, restored.Revision);
        Assert.Equal(MarkSymbol.X, restored.GetMarkAt(new PositionId(8)));
    }

    [Fact]
    public void RestoreSnapshot_WrongGameType_Throws()
    {
        var game = CreateStartedGame();

        PlayMove(game, game.PlayerOneId, 0);

        var snapshot = game.CaptureSnapshot();

        var invalidSnapshot = new GameSnapshot(
            "some-other-game",
            snapshot.GameVersion,
            snapshot.Status,
            snapshot.Revision,
            snapshot.Turns,
            snapshot.IdFactory,
            snapshot.ActionHistory,
            snapshot.Phases,
            snapshot.GameData,
            snapshot.FormatVersion);

        var restored = new TicTacToeGameController();

        Assert.Throws<ArgumentException>(
            () => restored.RestoreSnapshot(invalidSnapshot));

        Assert.Equal(GameStatus.NotStarted, restored.Status);
        Assert.Equal(0, restored.State.GameObjectCount);
    }

    [Fact]
    public void RestoreSnapshot_InvalidIdCounters_RollsBackCompletely()
    {
        var game = CreateStartedGame();

        PlayMove(game, game.PlayerOneId, 0);

        var snapshot = game.CaptureSnapshot();

        var invalidSnapshot = new GameSnapshot(
            snapshot.GameTypeId,
            snapshot.GameVersion,
            snapshot.Status,
            snapshot.Revision,
            snapshot.Turns,
            new GameIdFactorySnapshot(
                NextGameObjectId: 0,
                NextGameAreaId: snapshot.IdFactory.NextGameAreaId,
                NextPlayerId: snapshot.IdFactory.NextPlayerId),
            snapshot.ActionHistory,
            snapshot.Phases,
            snapshot.GameData,
            snapshot.FormatVersion);

        var restored = new TicTacToeGameController();

        Assert.Throws<ArgumentException>(
            () => restored.RestoreSnapshot(invalidSnapshot));

        // The failed restoration must leave the controller untouched.
        Assert.Equal(GameStatus.NotStarted, restored.Status);
        Assert.Equal(0, restored.Revision);
        Assert.Empty(restored.ActionHistory);

        Assert.Equal(0, restored.State.GameObjectCount);
        Assert.Equal(0, restored.State.GameAreaCount);
        Assert.Equal(0, restored.State.PlayerCount);
    }


    [Fact]
    public void SnapshotHistory_Replay_ReconstructsSameGameState()
    {
        var original = CreateStartedGame();

        PlayMoves(original, [0, 4, 8, 1]);

        var snapshot = original.CaptureSnapshot();

        var replayed = new TicTacToeGameController();

        replayed.ReplayHistory(snapshot.ActionHistory);

        Assert.Equal(snapshot.Revision, replayed.Revision);
        Assert.Equal(snapshot.Status, replayed.Status);

        Assert.Equal(
            original.Turns.CurrentPlayerId,
            replayed.Turns.CurrentPlayerId);

        Assert.Equal(
            original.Turns.TurnNumber,
            replayed.Turns.TurnNumber);

        Assert.Equal(original.WinnerPlayerId, replayed.WinnerPlayerId);
        Assert.Equal(original.IsDraw, replayed.IsDraw);

        for (var i = 0; i < 9; i++)
        {
            var positionId = new PositionId(i);

            Assert.Equal(
                original.GetMarkAt(positionId),
                replayed.GetMarkAt(positionId));
        }
    }

    // ---------------------------------------------------------
    // Persistence
    // ---------------------------------------------------------


    [Fact]
    public async Task Persistence_SaveAndLoad_RestoresEquivalentGame()
    {
        var original = CreateStartedGame();

        PlayMoves(original, [0, 4, 8, 1]);

        var originalSnapshot = original.CaptureSnapshot();

        var registry = new GameDataTypeRegistry();
        TicTacToePersistenceRegistration.Register(registry);

        var serializer = new GameSnapshotSerializer(
            registry,
            writeIndented: true);

        using var stream = new MemoryStream();

        await serializer.SaveAsync(stream, originalSnapshot);

        Assert.True(stream.CanWrite);
        Assert.True(stream.Length > 0);

        stream.Position = 0;

        var loadedSnapshot = await serializer.LoadAsync(stream);

        Assert.True(stream.CanRead);

        var restored = new TicTacToeGameController();
        restored.RestoreSnapshot(loadedSnapshot);

        Assert.Equal(original.Status, restored.Status);
        Assert.Equal(original.Revision, restored.Revision);

        Assert.Equal(
            original.Turns.CurrentPlayerId,
            restored.Turns.CurrentPlayerId);

        Assert.Equal(
            original.Turns.TurnNumber,
            restored.Turns.TurnNumber);

        Assert.Equal(original.WinnerPlayerId, restored.WinnerPlayerId);
        Assert.Equal(original.IsDraw, restored.IsDraw);

        Assert.Equal(
            original.ActionHistory.Count,
            restored.ActionHistory.Count);

        for (var i = 0; i < 9; i++)
        {
            var positionId = new PositionId(i);

            Assert.Equal(
                original.GetMarkAt(positionId),
                restored.GetMarkAt(positionId));
        }
    }


    [Fact]
    public async Task Persistence_LoadWithUnknownActionType_ThrowsJsonException()
    {
        var game = CreateStartedGame();

        PlayMoves(game, [0]);

        var registry = new GameDataTypeRegistry();
        TicTacToePersistenceRegistration.Register(registry);

        var serializer = new GameSnapshotSerializer(registry);

        using var stream = new MemoryStream();

        await serializer.SaveAsync(stream, game.CaptureSnapshot());

        var json = System.Text.Encoding.UTF8.GetString(stream.ToArray());

        json = json.Replace(
            "tictactoe.place-mark",
            "unknown.action",
            StringComparison.Ordinal);

        using var modifiedStream = new MemoryStream(
            System.Text.Encoding.UTF8.GetBytes(json));

        await Assert.ThrowsAsync<JsonException>(
            () => serializer.LoadAsync(modifiedStream));
    }


    [Fact]
    public async Task Persistence_LoadEmptyStream_ThrowsJsonException()
    {
        var registry = new GameDataTypeRegistry();
        TicTacToePersistenceRegistration.Register(registry);

        var serializer = new GameSnapshotSerializer(registry);

        using var stream = new MemoryStream();

        await Assert.ThrowsAsync<JsonException>(
            () => serializer.LoadAsync(stream));
    }

    [Fact]
    public async Task Persistence_LoadMalformedJson_ThrowsJsonException()
    {
        var registry = new GameDataTypeRegistry();
        TicTacToePersistenceRegistration.Register(registry);

        var serializer = new GameSnapshotSerializer(registry);

        using var stream = new MemoryStream(
            System.Text.Encoding.UTF8.GetBytes("{ invalid json"));

        await Assert.ThrowsAsync<JsonException>(
            () => serializer.LoadAsync(stream));
    }

    [Fact]
    public void Registry_DuplicateSnapshotIdentifier_Throws()
    {
        var registry = new GameDataTypeRegistry();

        registry.RegisterSnapshotData<TicTacToeSnapshotData>(
            "tictactoe.snapshot");

        Assert.Throws<InvalidOperationException>(
            () => registry.RegisterSnapshotData<TicTacToeSnapshotData>(
                "another.snapshot"));
    }

    [Fact]
    public void Registry_DuplicateActionType_Throws()
    {
        var registry = new GameDataTypeRegistry();

        registry.RegisterActionData<PlaceMarkActionData>(
            "tictactoe.place-mark");

        Assert.Throws<InvalidOperationException>(
            () => registry.RegisterActionData<PlaceMarkActionData>(
                "another.place-mark"));
    }

    [Fact]
    public async Task Persistence_LoadOversizedSave_ThrowsJsonException()
    {
        var registry = new GameDataTypeRegistry();
        TicTacToePersistenceRegistration.Register(registry);

        var serializer = new GameSnapshotSerializer(
            registry,
            maximumLoadSizeBytes: 32);

        using var stream = new MemoryStream(
            new byte[33]);

        await Assert.ThrowsAsync<JsonException>(
            () => serializer.LoadAsync(stream));
    }

    [Fact]
    public async Task Persistence_LoadOversizedSave_LeavesSourceOpen()
    {
        var registry = new GameDataTypeRegistry();
        TicTacToePersistenceRegistration.Register(registry);

        var serializer = new GameSnapshotSerializer(
            registry,
            maximumLoadSizeBytes: 32);

        using var stream = new MemoryStream(
            new byte[33]);

        await Assert.ThrowsAsync<JsonException>(
            () => serializer.LoadAsync(stream));

        Assert.True(stream.CanRead);
    }


    [Fact]
    public async Task Persistence_LoadUnsupportedFormatVersion_ThrowsJsonException()
    {
        var game = CreateStartedGame();
        var snapshot = game.CaptureSnapshot();

        var unsupportedSnapshot = new GameSnapshot(
            snapshot.GameTypeId,
            snapshot.GameVersion,
            snapshot.Status,
            snapshot.Revision,
            snapshot.Turns,
            snapshot.IdFactory,
            snapshot.ActionHistory,
            snapshot.Phases,
            snapshot.GameData,
            formatVersion: 999);

        var registry = new GameDataTypeRegistry();
        TicTacToePersistenceRegistration.Register(registry);

        var serializer = new GameSnapshotSerializer(registry);

        using var stream = new MemoryStream();

        await serializer.SaveAsync(stream, unsupportedSnapshot);

        stream.Position = 0;

        await Assert.ThrowsAsync<JsonException>(
            () => serializer.LoadAsync(stream));
    }


}
