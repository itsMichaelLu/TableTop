using System;
using System.Collections.Generic;
using System.Data;
using System.Runtime.CompilerServices;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Areas;
using TableTop.Core.Identifiers;
using TableTop.Core.Players;
using TableTop.Core.Snapshots;
using TicTacToe.Actions;
using TicTacToe.Objects;
using TicTacToe.Snapshots;

namespace TicTacToe;

public sealed class TicTacToeGameController : GameController
{
    public PlayerId PlayerOneId { get; private set; }

    public PlayerId PlayerTwoId { get; private set; }

    public Board Board { get; private set; } = null!;

    public PlayerId? WinnerPlayerId { get; private set; }

    public bool IsDraw { get; private set; }
    private sealed record TicTacToeTransactionState(
    PlayerId? WinnerPlayerId,
    bool IsDraw);
    protected override string SnapshotGameTypeId
    => "tictactoe";

    private static readonly int[][] WinningLines =
    [
        // Rows
        [0, 1, 2],
        [3, 4, 5],
        [6, 7, 8],

        // Columns
        [0, 3, 6],
        [1, 4, 7],
        [2, 5, 8],

        // Diagonals
        [0, 4, 8],
        [2, 4, 6]
    ];

    protected override void InitializeGame()
    {
        WinnerPlayerId = null;
        IsDraw = false;

        Board = CreateBoard(State.Ids.CreateGameAreaId());

        RegisterGameArea(Board);

        PlayerOneId = State.Ids.CreatePlayerId();
        PlayerTwoId = State.Ids.CreatePlayerId();

        RegisterPlayer(new Player(PlayerOneId));
        RegisterPlayer(new Player(PlayerTwoId));

        StartTurn(PlayerOneId);
    }

    private static Board CreateBoard(GameAreaId boardId)
    {
        return new Board(
            boardId,

            // Row 1
            [new(1), new(3), new(4)],
            [new(0), new(2), new(3), new(4), new(5)],
            [new(1), new(4), new(5)],

            // Row 2
            [new(0), new(1), new(4), new(6), new(7)],
            [new(0), new(1), new(2), new(3), new(5), new(6), new(7), new(8)],
            [new(1), new(2), new(4), new(7), new(8)],

            // Row 3
            [new(3), new(4), new(7)],
            [new(3), new(4), new(5), new(6), new(8)],
            [new(4), new(5), new(7)]
        );
    }

    protected override bool ValidateAction(
        GameAction action,
        out string? errorMessage)
    {
        errorMessage = null;

        if (action is not PlaceMarkAction placeMark)
        {
            errorMessage = "Unsupported action.";
            return false;
        }

        if (placeMark.ActorPlayerId is not { } actorPlayerId)
        {
            errorMessage = "An acting player is required.";
            return false;
        }

        if (!State.TryGetPlayer(actorPlayerId, out _))
        {
            errorMessage = "The specified player is not registered.";
            return false;
        }

        if (actorPlayerId != Turns.CurrentPlayerId)
        {
            errorMessage = "It is not this player's turn.";
            return false;
        }

        var positionIndex = placeMark.PositionId.ToInt();

        if ((uint)positionIndex >= (uint)Board.PositionCount)
        {
            errorMessage = "The specified position does not exist.";
            return false;
        }

        if (Board.GetPosition(placeMark.PositionId).Objects.Count > 0)
        {
            errorMessage = "The specified position is already occupied.";
            return false;
        }

        return true;
    }

    protected override void ExecuteAction(GameAction action)
    {
        var placeMark = (PlaceMarkAction)action;
        var playerId = placeMark.ActorPlayerId!.Value;

        var symbol = playerId == PlayerOneId
            ? MarkSymbol.X
            : MarkSymbol.O;

        var mark = new TicTacToeMark(
            new GameObjectId(State.Ids.CreateGameObjectId()),
            playerId,
            symbol);

        if (!RegisterGameObject(mark))
            throw new InvalidOperationException(
                "Failed to register the mark.");

        if (!MoveGameObject(
                mark.Id,
                Board.Id,
                placeMark.PositionId))
        {
            throw new InvalidOperationException(
                "Failed to place the mark.");
        }

        if (TryFindWinner(out var winnerPlayerId))
        {
            WinnerPlayerId = winnerPlayerId;
        }
        else if (Board.Count == Board.PositionCount)
        {
            IsDraw = true;
        }

        EndTurn();

        if (WinnerPlayerId.HasValue || IsDraw)
        {
            FinishGame();
            return;
        }

        var nextPlayerId = playerId == PlayerOneId
            ? PlayerTwoId
            : PlayerOneId;

        StartTurn(nextPlayerId);
    }

    private bool TryFindWinner(out PlayerId winnerPlayerId)
    {
        foreach (var line in WinningLines)
        {
            var firstMark = GetMark(new PositionId(line[0]));

            if (firstMark is null)
                continue;

            var isWinningLine = true;

            for (var i = 1; i < line.Length; i++)
            {
                var mark = GetMark(new PositionId(line[i]));

                if (mark?.OwnerPlayerId != firstMark.OwnerPlayerId)
                {
                    isWinningLine = false;
                    break;
                }
            }

            if (!isWinningLine)
                continue;

            winnerPlayerId = firstMark.OwnerPlayerId;
            return true;
        }

        winnerPlayerId = default;
        return false;
    }

    private TicTacToeMark? GetMark(PositionId positionId)
    {
        var position = Board.GetPosition(positionId);

        if (position.Objects.Count == 0)
            return null;

        if (position.Objects.Count != 1)
            throw new InvalidOperationException(
                "A TicTacToe position contains multiple marks.");

        var objectId = position.Objects[0];

        if (!State.TryGetGameObject(objectId, out var gameObject))
        {
            throw new InvalidOperationException(
                "A board position references an unregistered object.");
        }

        return gameObject as TicTacToeMark
            ?? throw new InvalidOperationException(
                "A board position contains an invalid game object.");
    }

    public MarkSymbol? GetMarkAt(PositionId positionId)
    {
        return GetMark(positionId)?.Symbol;
    }

    protected override object? CaptureGameSpecificTransactionState()
    {
        return new TicTacToeTransactionState(
            WinnerPlayerId,
            IsDraw);
    }

    protected override void RestoreGameSpecificTransactionState(
        object? state)
    {
        if (state is not TicTacToeTransactionState snapshot)
            throw new ArgumentException(
                "Invalid TicTacToe transaction state.",
                nameof(state));

        WinnerPlayerId = snapshot.WinnerPlayerId;
        IsDraw = snapshot.IsDraw;
    }


    protected override GameAction CreateActionFromData(
    GameActionData actionData)
    {
        if (actionData is PlaceMarkActionData placeMarkData)
        {
            var playerId = placeMarkData.ActorPlayerId
                ?? throw new InvalidOperationException(
                    "A PlaceMarkAction requires an acting player.");

            return new PlaceMarkAction(
                playerId,
                placeMarkData.PositionId);
        }

        throw new NotSupportedException(
            $"Unsupported TicTacToe action data type: " +
            $"{actionData.ActionType}");
    }

    protected override GameSnapshotData CaptureGameSnapshotData()
    {
        var marks = new List<TicTacToeMarkSnapshot>();

        foreach (var gameObject in State.GameObjects)
        {
            if (gameObject is not TicTacToeMark mark)
            {
                throw new InvalidOperationException(
                    "TicTacToe contains an unsupported game object.");
            }

            if (!State.TryGetLocation(mark.Id, out var location)
                || location.AreaId != Board.Id
                || location.PositionId is not { } positionId)
            {
                throw new InvalidOperationException(
                    "A TicTacToe mark has an invalid board location.");
            }

            marks.Add(new TicTacToeMarkSnapshot(
                mark.Id,
                mark.OwnerPlayerId,
                mark.Symbol,
                positionId));
        }

        // Keep snapshots deterministic regardless of dictionary enumeration order.
        marks.Sort(
            (left, right) =>
                left.PositionId.ToInt().CompareTo(
                    right.PositionId.ToInt()));

        return new TicTacToeSnapshotData(
            Board.Id,
            PlayerOneId,
            PlayerTwoId,
            WinnerPlayerId,
            IsDraw,
            marks);
    }
    protected override void RestoreGameSnapshotData(
    GameSnapshotData gameData)
    {
        if (gameData is not TicTacToeSnapshotData snapshot)
        {
            throw new ArgumentException(
                "Invalid TicTacToe snapshot data.",
                nameof(gameData));
        }

        ValidateSnapshotData(snapshot);

        var restoredBoard = CreateBoard(snapshot.BoardId);

        if (!RegisterGameArea(restoredBoard))
            throw new InvalidOperationException(
                "Failed to restore the TicTacToe board.");

        var playerOne = new Player(snapshot.PlayerOneId);
        var playerTwo = new Player(snapshot.PlayerTwoId);

        if (!RegisterPlayer(playerOne)
            || !RegisterPlayer(playerTwo))
        {
            throw new InvalidOperationException(
                "Failed to restore TicTacToe players.");
        }

        foreach (var markData in snapshot.Marks)
        {
            var mark = new TicTacToeMark(
                markData.Id,
                markData.OwnerPlayerId,
                markData.Symbol);

            if (!RegisterGameObject(mark))
                throw new InvalidOperationException(
                    "Failed to restore a TicTacToe mark.");

            if (!MoveGameObject(
                    mark.Id,
                    restoredBoard.Id,
                    markData.PositionId))
            {
                throw new InvalidOperationException(
                    "Failed to restore a TicTacToe mark position.");
            }
        }

        Board = restoredBoard;
        PlayerOneId = snapshot.PlayerOneId;
        PlayerTwoId = snapshot.PlayerTwoId;
        WinnerPlayerId = snapshot.WinnerPlayerId;
        IsDraw = snapshot.IsDraw;
    }

    private static void ValidateSnapshotData(
    TicTacToeSnapshotData snapshot)
    {
        if (snapshot.PlayerOneId == snapshot.PlayerTwoId)
            throw new ArgumentException(
                "TicTacToe players must have different IDs.");

        if (snapshot.WinnerPlayerId is { } winner
            && winner != snapshot.PlayerOneId
            && winner != snapshot.PlayerTwoId)
        {
            throw new ArgumentException(
                "The winner is not a registered TicTacToe player.");
        }

        if (snapshot.WinnerPlayerId.HasValue && snapshot.IsDraw)
            throw new ArgumentException(
                "A TicTacToe game cannot have both a winner and a draw.");

        if (snapshot.Marks.Count > 9)
            throw new ArgumentException(
                "A TicTacToe board cannot contain more than nine marks.");

        var usedPositions = new HashSet<PositionId>();
        var usedObjectIds = new HashSet<GameObjectId>();

        foreach (var mark in snapshot.Marks)
        {
            if (mark.OwnerPlayerId != snapshot.PlayerOneId
                && mark.OwnerPlayerId != snapshot.PlayerTwoId)
            {
                throw new ArgumentException(
                    "A mark belongs to an unknown player.");
            }

            var expectedSymbol = mark.OwnerPlayerId == snapshot.PlayerOneId
                ? MarkSymbol.X
                : MarkSymbol.O;

            if (mark.Symbol != expectedSymbol)
                throw new ArgumentException(
                    "A mark has an invalid symbol for its owner.");

            if (!Enum.IsDefined(typeof(MarkSymbol), mark.Symbol))
                throw new ArgumentException(
                    "A mark has an invalid symbol.");

            if ((uint)mark.PositionId.ToInt() >= 9)
                throw new ArgumentException(
                    "A mark has an invalid board position.");

            if (!usedPositions.Add(mark.PositionId))
                throw new ArgumentException(
                    "Multiple marks occupy the same position.");

            if (!usedObjectIds.Add(mark.Id))
                throw new ArgumentException(
                    "Multiple marks have the same object ID.");
        }
    }
}