using System;
using System.Collections.Generic;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Areas;
using TableTop.Core.Identifiers;
using TableTop.Core.Players;
using TableTop.Core.Randomness;
using TableTop.Core.Snapshots;
using SimpleRace.Actions;
using SimpleRace.Objects;
using SimpleRace.Snapshots;

namespace SimpleRace;

public sealed class SimpleRaceGameController : GameController
{
    private readonly IRandomSource _random;

    private IReadOnlyList<PlayerId> _playerOrder =
        Array.Empty<PlayerId>();

    private Dictionary<PlayerId, RacePiece> _pieces = new();

    public SimpleRaceConfiguration Configuration
    {
        get;
        private set;
    }

    public Board Board { get; private set; } = null!;

    public IReadOnlyList<PlayerId> PlayerOrder
        => _playerOrder;

    public PlayerId? WinnerPlayerId { get; private set; }

    public int? LastDiceResult { get; private set; }

    public int FinishPosition
        => SimpleRaceConfiguration.BoardPositionCount - 1;

    protected override string SnapshotGameTypeId
        => "simplerace";

    private sealed record TransactionState(
        SimpleRaceConfiguration Configuration,
        Board Board,
        IReadOnlyList<PlayerId> PlayerOrder,
        Dictionary<PlayerId, RacePiece> Pieces,
        PlayerId? WinnerPlayerId,
        int? LastDiceResult);

    public SimpleRaceGameController(
        SimpleRaceConfiguration? configuration = null,
        IRandomSource? random = null)
    {
        Configuration = configuration
            ?? new SimpleRaceConfiguration();

        _random = random
            ?? new SystemRandomSource();
    }

    protected override void InitializeGame()
    {
        WinnerPlayerId = null;
        LastDiceResult = null;

        Board = CreateBoard(
            State.Ids.CreateGameAreaId());

        if (!RegisterGameArea(Board))
        {
            throw new InvalidOperationException(
                "Failed to register the race board.");
        }

        var playerOrder = new List<PlayerId>(
            Configuration.PlayerCount);

        _pieces = new Dictionary<PlayerId, RacePiece>(
            Configuration.PlayerCount);

        for (var i = 0;
             i < Configuration.PlayerCount;
             i++)
        {
            var playerId = State.Ids.CreatePlayerId();

            if (!RegisterPlayer(new Player(playerId)))
            {
                throw new InvalidOperationException(
                    "Failed to register a race player.");
            }

            var piece = new RacePiece(
                State.Ids.CreateGameObjectId(),
                playerId);

            if (!RegisterGameObject(piece))
            {
                throw new InvalidOperationException(
                    "Failed to register a race piece.");
            }

            if (!MoveGameObject(
                    piece.Id,
                    Board.Id,
                    new PositionId(0)))
            {
                throw new InvalidOperationException(
                    "Failed to place a race piece.");
            }

            playerOrder.Add(playerId);
            _pieces.Add(playerId, piece);
        }

        _playerOrder = playerOrder.AsReadOnly();

        StartTurn(_playerOrder[0]);
    }

    private static Board CreateBoard(GameAreaId boardId)
    {
        var count =
            SimpleRaceConfiguration.BoardPositionCount;

        var neighbours = new PositionId[count][];

        for (var i = 0; i < count; i++)
        {
            var adjacent = new List<PositionId>(2);

            if (i > 0)
                adjacent.Add(new PositionId(i - 1));

            if (i < count - 1)
                adjacent.Add(new PositionId(i + 1));

            neighbours[i] = adjacent.ToArray();
        }

        return new Board(boardId, neighbours);
    }

    public RacePiece GetPiece(PlayerId playerId)
    {
        if (!_pieces.TryGetValue(playerId, out var piece))
        {
            throw new ArgumentException(
                "The player does not have a race piece.",
                nameof(playerId));
        }

        return piece;
    }

    public PositionId GetPiecePosition(PlayerId playerId)
    {
        var piece = GetPiece(playerId);

        if (!State.TryGetLocation(
                piece.Id,
                out var location)
            || location.AreaId != Board.Id
            || location.PositionId is not { } positionId)
        {
            throw new InvalidOperationException(
                "The race piece has an invalid location.");
        }

        return positionId;
    }

    protected override bool ValidateAction(
        GameAction action,
        out string? errorMessage)
    {
        errorMessage = null;

        if (action is not RollDiceAction
            && action is not DiceRolledAction)
        {
            errorMessage = "Unsupported action.";
            return false;
        }

        if (action.ActorPlayerId is not { } playerId)
        {
            errorMessage = "An acting player is required.";
            return false;
        }

        if (!State.TryGetPlayer(playerId, out _))
        {
            errorMessage = "The player is not registered.";
            return false;
        }

        if (!_pieces.ContainsKey(playerId))
        {
            errorMessage = "The player has no race piece.";
            return false;
        }

        if (Turns.CurrentPlayerId != playerId)
        {
            errorMessage = "It is not this player's turn.";
            return false;
        }

        if (WinnerPlayerId.HasValue)
        {
            errorMessage = "The game already has a winner.";
            return false;
        }

        if (action is DiceRolledAction rolled
            && rolled.DiceResult is < 1
                or > SimpleRaceConfiguration.DiceSides)
        {
            errorMessage = "The dice result is invalid.";
            return false;
        }

        return true;
    }

    protected override GameAction ResolveAction(
        GameAction action)
    {
        if (action is RollDiceAction rollDice)
        {
            var diceResult = _random.Next(
                1,
                SimpleRaceConfiguration.DiceSides + 1);

            return new DiceRolledAction(
                rollDice.ActorPlayerId!.Value,
                diceResult);
        }

        return base.ResolveAction(action);
    }

    protected override void ExecuteAction(
        GameAction action)
    {
        if (action is not DiceRolledAction rolled)
        {
            throw new InvalidOperationException(
                "Only resolved dice actions can be executed.");
        }

        var playerId = rolled.ActorPlayerId!.Value;

        var piece = GetPiece(playerId);

        var currentPosition =
            GetPiecePosition(playerId).ToInt();

        var targetPosition = Math.Min(
            currentPosition + rolled.DiceResult,
            FinishPosition);

        if (!MoveGameObject(
                piece.Id,
                Board.Id,
                new PositionId(targetPosition)))
        {
            throw new InvalidOperationException(
                "Failed to move the race piece.");
        }

        LastDiceResult = rolled.DiceResult;

        EndTurn();

        if (targetPosition == FinishPosition)
        {
            WinnerPlayerId = playerId;
            FinishGame();
            return;
        }

        StartTurn(GetNextPlayer(playerId));
    }

    private PlayerId GetNextPlayer(PlayerId playerId)
    {
        for (var i = 0; i < _playerOrder.Count; i++)
        {
            if (_playerOrder[i] != playerId)
                continue;

            var nextIndex =
                (i + 1) % _playerOrder.Count;

            return _playerOrder[nextIndex];
        }

        throw new InvalidOperationException(
            "The player is missing from the turn order.");
    }

    protected override GameAction CreateActionFromData(
        GameActionData actionData)
    {
        var playerId = actionData.ActorPlayerId
            ?? throw new InvalidOperationException(
                "A race action requires an acting player.");

        return actionData switch
        {
            RollDiceActionData =>
                new RollDiceAction(playerId),

            DiceRolledActionData rolled =>
                new DiceRolledAction(
                    playerId,
                    rolled.DiceResult),

            _ => throw new NotSupportedException(
                $"Unsupported action: {actionData.ActionType}")
        };
    }

    protected override object?
        CaptureGameSpecificTransactionState()
    {
        return new TransactionState(
            Configuration,
            Board,
            _playerOrder,
            new Dictionary<PlayerId, RacePiece>(_pieces),
            WinnerPlayerId,
            LastDiceResult);
    }

    protected override void RestoreGameSpecificTransactionState(
        object? state)
    {
        if (state is not TransactionState snapshot)
        {
            throw new ArgumentException(
                "Invalid Simple Race transaction state.",
                nameof(state));
        }

        Configuration = snapshot.Configuration;
        Board = snapshot.Board;
        _playerOrder = snapshot.PlayerOrder;

        _pieces = new Dictionary<PlayerId, RacePiece>(
            snapshot.Pieces);

        WinnerPlayerId = snapshot.WinnerPlayerId;
        LastDiceResult = snapshot.LastDiceResult;
    }

    protected override GameSnapshotData
        CaptureGameSnapshotData()
    {
        var pieces = new List<RacePieceSnapshot>(
            _playerOrder.Count);

        foreach (var playerId in _playerOrder)
        {
            var piece = GetPiece(playerId);

            pieces.Add(new RacePieceSnapshot(
                piece.Id,
                playerId,
                GetPiecePosition(playerId)));
        }

        return new SimpleRaceSnapshotData(
            Configuration,
            Board.Id,
            _playerOrder,
            pieces,
            WinnerPlayerId,
            LastDiceResult);
    }

    protected override void RestoreGameSnapshotData(
        GameSnapshotData gameData)
    {
        if (gameData is not SimpleRaceSnapshotData snapshot)
        {
            throw new ArgumentException(
                "Invalid Simple Race snapshot data.",
                nameof(gameData));
        }

        ValidateSnapshotData(snapshot);

        var board = CreateBoard(snapshot.BoardId);

        if (!RegisterGameArea(board))
        {
            throw new InvalidOperationException(
                "Failed to restore the race board.");
        }

        foreach (var playerId in snapshot.PlayerOrder)
        {
            if (!RegisterPlayer(new Player(playerId)))
            {
                throw new InvalidOperationException(
                    "Failed to restore a race player.");
            }
        }

        var pieces = new Dictionary<PlayerId, RacePiece>(
            snapshot.Configuration.PlayerCount);

        foreach (var pieceData in snapshot.Pieces)
        {
            var piece = new RacePiece(
                pieceData.Id,
                pieceData.OwnerPlayerId);

            if (!RegisterGameObject(piece))
            {
                throw new InvalidOperationException(
                    "Failed to restore a race piece.");
            }

            if (!MoveGameObject(
                    piece.Id,
                    board.Id,
                    pieceData.PositionId))
            {
                throw new InvalidOperationException(
                    "Failed to restore a race piece location.");
            }

            pieces.Add(piece.OwnerPlayerId, piece);
        }

        Configuration = snapshot.Configuration;
        Board = board;

        _playerOrder = new List<PlayerId>(
            snapshot.PlayerOrder).AsReadOnly();

        _pieces = pieces;

        WinnerPlayerId = snapshot.WinnerPlayerId;
        LastDiceResult = snapshot.LastDiceResult;
    }

    private static void ValidateSnapshotData(
        SimpleRaceSnapshotData snapshot)
    {
        var playerCount =
            snapshot.Configuration.PlayerCount;

        if (snapshot.PlayerOrder.Count != playerCount)
        {
            throw new ArgumentException(
                "Snapshot player count does not match configuration.");
        }

        if (snapshot.Pieces.Count != playerCount)
        {
            throw new ArgumentException(
                "Every player must have exactly one race piece.");
        }

        var players = new HashSet<PlayerId>();

        foreach (var playerId in snapshot.PlayerOrder)
        {
            if (!players.Add(playerId))
            {
                throw new ArgumentException(
                    "The player order contains duplicate players.");
            }
        }

        if (snapshot.WinnerPlayerId is { } winner
            && !players.Contains(winner))
        {
            throw new ArgumentException(
                "The winner is not a registered player.");
        }

        if (snapshot.LastDiceResult is { } diceResult
            && (diceResult is < 1
                or > SimpleRaceConfiguration.DiceSides))
        {
            throw new ArgumentException(
                "The snapshot contains an invalid dice result.");
        }

        var pieceIds = new HashSet<GameObjectId>();
        var pieceOwners = new HashSet<PlayerId>();

        var finishPosition =
            SimpleRaceConfiguration.BoardPositionCount - 1;

        foreach (var piece in snapshot.Pieces)
        {
            if (!pieceIds.Add(piece.Id))
            {
                throw new ArgumentException(
                    "The snapshot contains duplicate piece IDs.");
            }

            if (!players.Contains(piece.OwnerPlayerId))
            {
                throw new ArgumentException(
                    "A race piece belongs to an unknown player.");
            }

            if (!pieceOwners.Add(piece.OwnerPlayerId))
            {
                throw new ArgumentException(
                    "A player owns multiple race pieces.");
            }

            var position = piece.PositionId.ToInt();

            if (position < 0 || position > finishPosition)
            {
                throw new ArgumentException(
                    "A race piece has an invalid position.");
            }

            var isWinner =
                snapshot.WinnerPlayerId == piece.OwnerPlayerId;

            if (isWinner != (position == finishPosition))
            {
                throw new ArgumentException(
                    "The winning player and piece positions disagree.");
            }
        }
    }
}