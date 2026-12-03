using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
using TableTop.Core.Randomness;
using SimpleRace.Actions;
using SimpleRace.Snapshots;

namespace SimpleRace.Tests;

public sealed class SimpleRaceGameControllerTests
{
    private sealed class FixedRandomSource : IRandomSource
    {
        private readonly int _value;

        public int CallCount { get; private set; }

        public FixedRandomSource(int value)
        {
            _value = value;
        }

        public int Next(
            int minInclusive,
            int maxExclusive)
        {
            CallCount++;

            return _value;
        }
    }

    private sealed class ThrowingRandomSource : IRandomSource
    {
        public int Next(
            int minInclusive,
            int maxExclusive)
        {
            throw new InvalidOperationException(
                "Randomness must not be used.");
        }
    }

    private static SimpleRaceGameController CreateGame(
        int playerCount = 2,
        IRandomSource? random = null)
    {
        var game = new SimpleRaceGameController(
            new SimpleRaceConfiguration(playerCount),
            random ?? new FixedRandomSource(4));

        game.Start();

        return game;
    }

    private static void RollCurrentPlayer(
        SimpleRaceGameController game)
    {
        var playerId = game.Turns.CurrentPlayerId
            ?? throw new InvalidOperationException(
                "There is no current player.");

        var result = game.TryExecuteAction(
            new RollDiceAction(playerId));

        Assert.True(result.IsSuccess, result.ErrorMessage);
    }

    private static void AssertEquivalent(
        SimpleRaceGameController expected,
        SimpleRaceGameController actual)
    {
        Assert.Equal(
            expected.Configuration,
            actual.Configuration);

        Assert.Equal(expected.Status, actual.Status);
        Assert.Equal(expected.Revision, actual.Revision);

        Assert.Equal(
            expected.WinnerPlayerId,
            actual.WinnerPlayerId);

        Assert.Equal(
            expected.LastDiceResult,
            actual.LastDiceResult);

        Assert.Equal(
            expected.Turns.CurrentPlayerId,
            actual.Turns.CurrentPlayerId);

        Assert.Equal(
            expected.PlayerOrder.ToArray(),
            actual.PlayerOrder.ToArray());

        Assert.Equal(
            expected.ActionHistory.ToArray(),
            actual.ActionHistory.ToArray());

        Assert.Equal(expected.Board.Id, actual.Board.Id);

        foreach (var playerId in expected.PlayerOrder)
        {
            Assert.Equal(
                expected.GetPiece(playerId).Id,
                actual.GetPiece(playerId).Id);

            Assert.Equal(
                expected.GetPiecePosition(playerId),
                actual.GetPiecePosition(playerId));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(100)]
    public void Configuration_InvalidPlayerCount_Throws(
        int playerCount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new SimpleRaceConfiguration(playerCount));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Start_CreatesConfiguredPlayersAndPieces(
        int playerCount)
    {
        var game = CreateGame(playerCount);

        Assert.Equal(GameStatus.InProgress, game.Status);

        Assert.Equal(playerCount, game.State.PlayerCount);
        Assert.Equal(playerCount, game.State.GameObjectCount);
        Assert.Equal(playerCount, game.PlayerOrder.Count);

        Assert.Equal(
            playerCount,
            game.Board.GetPosition(new PositionId(0))
                .Objects.Count);

        Assert.Equal(
            game.PlayerOrder[0],
            game.Turns.CurrentPlayerId);

        Assert.Null(game.WinnerPlayerId);
        Assert.Null(game.LastDiceResult);

        Assert.Equal(0L, game.Revision);
        Assert.Empty(game.ActionHistory);

        foreach (var playerId in game.PlayerOrder)
        {
            Assert.Equal(
                new PositionId(0),
                game.GetPiecePosition(playerId));

            Assert.Equal(
                playerId,
                game.GetPiece(playerId).OwnerPlayerId);
        }
    }

    [Fact]
    public void Start_CreatesLinearBoard()
    {
        var game = CreateGame();

        Assert.Equal(25, game.Board.PositionCount);

        Assert.Equal(
            new[] { new PositionId(1) },
            game.Board.GetPosition(new PositionId(0))
                .Neighbours.ToArray());

        for (var i = 1; i < 24; i++)
        {
            Assert.Equal(
                new[]
                {
                    new PositionId(i - 1),
                    new PositionId(i + 1)
                },
                game.Board.GetPosition(new PositionId(i))
                    .Neighbours.ToArray());
        }

        Assert.Equal(
            new[] { new PositionId(23) },
            game.Board.GetPosition(new PositionId(24))
                .Neighbours.ToArray());
    }

    [Fact]
    public void RollDice_ResolvesAndMovesPiece()
    {
        var random = new FixedRandomSource(4);
        var game = CreateGame(random: random);

        var player = game.PlayerOrder[0];

        var result = game.TryExecuteAction(
            new RollDiceAction(player));

        Assert.True(result.IsSuccess);

        Assert.Equal(1, random.CallCount);

        Assert.Equal(
            new PositionId(4),
            game.GetPiecePosition(player));

        Assert.Equal(4, game.LastDiceResult);
        Assert.Equal(1L, game.Revision);

        Assert.Equal(
            game.PlayerOrder[1],
            game.Turns.CurrentPlayerId);
    }

    [Fact]
    public void RollDice_RecordsResolvedActionInHistory()
    {
        var game = CreateGame();

        var player = game.PlayerOrder[0];

        RollCurrentPlayer(game);

        var entry = Assert.Single(game.ActionHistory);

        Assert.Equal(1L, entry.Revision);

        var data = Assert.IsType<DiceRolledActionData>(
            entry.ActionData);

        Assert.Equal(player, data.ActorPlayerId);
        Assert.Equal(4, data.DiceResult);
    }

    [Fact]
    public void ValidateRollDice_DoesNotGenerateRandomness()
    {
        var random = new FixedRandomSource(4);
        var game = CreateGame(random: random);

        var result = game.TryValidateAction(
            new RollDiceAction(game.PlayerOrder[0]));

        Assert.True(result.IsSuccess);
        Assert.Equal(0, random.CallCount);
        Assert.Equal(0L, game.Revision);
        Assert.Empty(game.ActionHistory);
        Assert.Null(game.LastDiceResult);

        Assert.Equal(
            new PositionId(0),
            game.GetPiecePosition(game.PlayerOrder[0]));
    }

    [Fact]
    public void RollDice_WrongPlayer_IsRejected()
    {
        var random = new FixedRandomSource(4);
        var game = CreateGame(random: random);

        var result = game.TryExecuteAction(
            new RollDiceAction(game.PlayerOrder[1]));

        Assert.False(result.IsSuccess);
        Assert.Equal(0, random.CallCount);
        Assert.Equal(0L, game.Revision);
    }

    [Fact]
    public void RollDice_UnknownPlayer_IsRejected()
    {
        var game = CreateGame();

        var result = game.TryExecuteAction(
            new RollDiceAction(new PlayerId(999)));

        Assert.False(result.IsSuccess);
        Assert.Empty(game.ActionHistory);
    }

    [Fact]
    public void RollDice_PausedGame_IsRejected()
    {
        var random = new FixedRandomSource(4);
        var game = CreateGame(random: random);

        game.Pause();

        var result = game.TryExecuteAction(
            new RollDiceAction(game.PlayerOrder[0]));

        Assert.False(result.IsSuccess);
        Assert.Equal(0, random.CallCount);
    }

    [Fact]
    public void DiceRolled_CannotBeSubmittedAsRequest()
    {
        var game = CreateGame();

        var result = game.TryExecuteAction(
            new DiceRolledAction(
                game.PlayerOrder[0],
                6));

        Assert.False(result.IsSuccess);
        Assert.Equal(0L, game.Revision);
    }

    [Fact]
    public void DiceRolled_CanBeExecutedAsResolvedAction()
    {
        var game = CreateGame(
            random: new ThrowingRandomSource());

        var player = game.PlayerOrder[0];

        var result = game.TryExecuteResolvedAction(
            new DiceRolledAction(player, 5));

        Assert.True(result.IsSuccess);

        Assert.Equal(
            new PositionId(5),
            game.GetPiecePosition(player));

        Assert.Equal(1L, game.Revision);
        Assert.Equal(5, game.LastDiceResult);
    }

    [Fact]
    public void UnresolvedAction_CannotBeExecutedAsResolved()
    {
        var random = new FixedRandomSource(4);
        var game = CreateGame(random: random);

        var result = game.TryExecuteResolvedAction(
            new RollDiceAction(game.PlayerOrder[0]));

        Assert.False(result.IsSuccess);
        Assert.Equal(0, random.CallCount);
        Assert.Equal(0L, game.Revision);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(7)]
    public void DiceRolled_InvalidDiceResult_Throws(
        int diceResult)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new DiceRolledAction(
                new PlayerId(0),
                diceResult));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    public void RollDice_RotatesThroughAllPlayers(
        int playerCount)
    {
        var game = CreateGame(playerCount);

        for (var i = 0; i < playerCount * 2; i++)
        {
            Assert.Equal(
                game.PlayerOrder[i % playerCount],
                game.Turns.CurrentPlayerId);

            RollCurrentPlayer(game);
        }

        Assert.Equal(
            game.PlayerOrder[0],
            game.Turns.CurrentPlayerId);

        foreach (var playerId in game.PlayerOrder)
        {
            Assert.Equal(
                new PositionId(8),
                game.GetPiecePosition(playerId));
        }

        Assert.Equal(
            (long)playerCount * 2,
            game.Revision);
    }

    [Fact]
    public void RollDice_MultiplePiecesCanSharePosition()
    {
        var game = CreateGame(8);

        for (var i = 0; i < 8; i++)
            RollCurrentPlayer(game);

        Assert.Empty(
            game.Board.GetPosition(new PositionId(0))
                .Objects);

        Assert.Equal(
            8,
            game.Board.GetPosition(new PositionId(4))
                .Objects.Count);
    }

    [Fact]
    public void RollDice_SixDoesNotGrantExtraTurn()
    {
        var game = CreateGame(
            random: new FixedRandomSource(6));

        RollCurrentPlayer(game);

        Assert.Equal(
            game.PlayerOrder[1],
            game.Turns.CurrentPlayerId);
    }

    [Theory]
    [InlineData(4, 6)]
    [InlineData(5, 5)]
    [InlineData(6, 4)]
    public void RollDice_ReachingOrExceedingFinish_Wins(
        int diceResult,
        int requiredRolls)
    {
        var game = CreateGame(
            random: new FixedRandomSource(diceResult));

        var firstPlayer = game.PlayerOrder[0];

        for (var i = 0; i < requiredRolls - 1; i++)
        {
            RollCurrentPlayer(game);
            RollCurrentPlayer(game);
        }

        RollCurrentPlayer(game);

        Assert.Equal(GameStatus.Finished, game.Status);
        Assert.Equal(firstPlayer, game.WinnerPlayerId);
        Assert.Null(game.Turns.CurrentPlayerId);

        Assert.Equal(
            new PositionId(24),
            game.GetPiecePosition(firstPlayer));
    }

    [Fact]
    public void RollDice_FinishedGame_RejectsFurtherActions()
    {
        var random = new FixedRandomSource(6);
        var game = CreateGame(random: random);

        while (game.Status == GameStatus.InProgress)
            RollCurrentPlayer(game);

        var calls = random.CallCount;
        var revision = game.Revision;

        var result = game.TryExecuteAction(
            new RollDiceAction(game.PlayerOrder[0]));

        Assert.False(result.IsSuccess);
        Assert.Equal(calls, random.CallCount);
        Assert.Equal(revision, game.Revision);
    }

    [Fact]
    public void Rematch_ResetsGameAndPreservesConfiguration()
    {
        var game = CreateGame(
            8,
            new FixedRandomSource(6));

        while (game.Status == GameStatus.InProgress)
            RollCurrentPlayer(game);

        var previousOrder = game.PlayerOrder.ToArray();

        game.Rematch();

        Assert.Equal(GameStatus.InProgress, game.Status);
        Assert.Equal(8, game.Configuration.PlayerCount);
        Assert.Null(game.WinnerPlayerId);
        Assert.Null(game.LastDiceResult);
        Assert.Equal(0L, game.Revision);
        Assert.Empty(game.ActionHistory);

        Assert.Equal(
            previousOrder,
            game.PlayerOrder.ToArray());

        foreach (var playerId in game.PlayerOrder)
        {
            Assert.Equal(
                new PositionId(0),
                game.GetPiecePosition(playerId));
        }
    }

    [Fact]
    public void ResolutionFailure_RestoresGameState()
    {
        var game = CreateGame(
            random: new ThrowingRandomSource());

        var player = game.PlayerOrder[0];

        Assert.Throws<InvalidOperationException>(
            () => game.TryExecuteAction(
                new RollDiceAction(player)));

        Assert.Equal(0L, game.Revision);
        Assert.Empty(game.ActionHistory);
        Assert.Null(game.LastDiceResult);
        Assert.Null(game.WinnerPlayerId);
        Assert.Equal(GameStatus.InProgress, game.Status);

        Assert.Equal(
            player,
            game.Turns.CurrentPlayerId);

        Assert.Equal(
            new PositionId(0),
            game.GetPiecePosition(player));

        // Verify that the controller is no longer busy.
        var result = game.TryExecuteResolvedAction(
            new DiceRolledAction(player, 3));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void Resolution_InvalidRandomResult_RollsBack()
    {
        var game = CreateGame(
            random: new FixedRandomSource(7));

        var player = game.PlayerOrder[0];

        Assert.Throws<ArgumentOutOfRangeException>(
            () => game.TryExecuteAction(
                new RollDiceAction(player)));

        Assert.Equal(0L, game.Revision);
        Assert.Empty(game.ActionHistory);
        Assert.Null(game.LastDiceResult);

        Assert.Equal(
            new PositionId(0),
            game.GetPiecePosition(player));

        Assert.Equal(
            player,
            game.Turns.CurrentPlayerId);
    }

    [Fact]
    public void RollDice_DeclaresAuthoritativeResolution()
    {
        var action = new RollDiceAction(new PlayerId(0));

        Assert.True(action.CanBeRequested);
        Assert.True(action.RequiresResolution);
        Assert.False(action.SupportsPrediction);
    }

    [Fact]
    public void DiceRolled_DeclaresResolvedOutcome()
    {
        var action = new DiceRolledAction(
            new PlayerId(0),
            4);

        Assert.False(action.CanBeRequested);
        Assert.False(action.RequiresResolution);
        Assert.True(action.SupportsPrediction);
    }

    [Fact]
    public void RollDice_MatchesValidResolvedOutcome()
    {
        var player = new PlayerId(0);
        var action = new RollDiceAction(player);

        for (var i = 1; i <= 6; i++)
        {
            Assert.True(action.MatchesResolvedData(
                new DiceRolledActionData(player, i)));
        }
    }

    [Fact]
    public void RollDice_RejectsOutcomeForDifferentPlayer()
    {
        var action = new RollDiceAction(new PlayerId(0));

        Assert.False(action.MatchesResolvedData(
            new DiceRolledActionData(
                new PlayerId(1),
                4)));
    }

    [Fact]
    public void RollDice_RejectsUnresolvedOutcome()
    {
        var action = new RollDiceAction(new PlayerId(0));

        Assert.False(
            action.MatchesResolvedData(action.ToData()));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    public void ReplayHistory_ReconstructsGameWithoutRandomness(
        int playerCount)
    {
        var original = CreateGame(
            playerCount,
            new SystemRandomSource(12345));

        for (var i = 0; i < playerCount * 2; i++)
            RollCurrentPlayer(original);

        var replayed = new SimpleRaceGameController(
            original.Configuration,
            new ThrowingRandomSource());

        replayed.ReplayHistory(original.ActionHistory);

        AssertEquivalent(original, replayed);
    }

    [Fact]
    public void ReplayHistory_ReconstructsFinishedGame()
    {
        var original = CreateGame(
            8,
            new FixedRandomSource(6));

        while (original.Status == GameStatus.InProgress)
            RollCurrentPlayer(original);

        var replayed = new SimpleRaceGameController(
            original.Configuration,
            new ThrowingRandomSource());

        replayed.ReplayHistory(original.ActionHistory);

        AssertEquivalent(original, replayed);
    }

    [Fact]
    public void ReplayHistory_RejectsUnresolvedAction()
    {
        var original = CreateGame();

        var replayed = new SimpleRaceGameController(
            original.Configuration,
            new ThrowingRandomSource());

        var history = new[]
        {
            new GameActionHistoryEntry(
                1,
                new RollDiceActionData(
                    original.PlayerOrder[0]))
        };

        Assert.Throws<InvalidOperationException>(
            () => replayed.ReplayHistory(history));

        Assert.Equal(0L, replayed.Revision);
        Assert.Empty(replayed.ActionHistory);
    }

    [Fact]
    public void Snapshot_RestoresEightPlayerGame()
    {
        var original = CreateGame(
            8,
            new SystemRandomSource(12345));

        for (var i = 0; i < 13; i++)
            RollCurrentPlayer(original);

        var snapshot = original.CaptureSnapshot();

        var restored = new SimpleRaceGameController(
            random: new ThrowingRandomSource());

        restored.RestoreSnapshot(snapshot);

        AssertEquivalent(original, restored);
    }

    [Fact]
    public void Snapshot_RestoresPausedGame()
    {
        var original = CreateGame(4);

        RollCurrentPlayer(original);
        original.Pause();

        var restored = new SimpleRaceGameController();

        restored.RestoreSnapshot(
            original.CaptureSnapshot());

        AssertEquivalent(original, restored);

        restored.Resume();

        Assert.Equal(
            GameStatus.InProgress,
            restored.Status);
    }

    [Fact]
    public void Snapshot_RestoresFinishedGame()
    {
        var original = CreateGame(
            8,
            new FixedRandomSource(6));

        while (original.Status == GameStatus.InProgress)
            RollCurrentPlayer(original);

        var restored = new SimpleRaceGameController();

        restored.RestoreSnapshot(
            original.CaptureSnapshot());

        AssertEquivalent(original, restored);
    }

    [Fact]
    public void Snapshot_CanContinuePlayingAfterRestore()
    {
        var original = CreateGame(8);

        for (var i = 0; i < 11; i++)
            RollCurrentPlayer(original);

        var restored = new SimpleRaceGameController(
            random: new FixedRandomSource(4));

        restored.RestoreSnapshot(
            original.CaptureSnapshot());

        for (var i = 0; i < 10; i++)
        {
            RollCurrentPlayer(original);
            RollCurrentPlayer(restored);
        }

        AssertEquivalent(original, restored);
    }

    [Fact]
    public void Snapshot_IsIndependentOfSubsequentActions()
    {
        var game = CreateGame(8);

        var snapshot = game.CaptureSnapshot();

        RollCurrentPlayer(game);

        var data = Assert.IsType<SimpleRaceSnapshotData>(
            snapshot.GameData);

        Assert.Null(data.LastDiceResult);

        Assert.All(
            data.Pieces,
            piece => Assert.Equal(
                new PositionId(0),
                piece.PositionId));

        Assert.Equal(0L, snapshot.Revision);
        Assert.Empty(snapshot.ActionHistory);
    }
}