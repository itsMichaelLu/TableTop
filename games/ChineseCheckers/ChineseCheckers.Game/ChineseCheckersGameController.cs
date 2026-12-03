using ChineseCheckers.Actions;
using ChineseCheckers.Boards;
using ChineseCheckers.Movement;
using ChineseCheckers.Objects;
using ChineseCheckers.Snapshots;
using System;
using System.Collections.Generic;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Areas;
using TableTop.Core.Geometry;
using TableTop.Core.Identifiers;
using TableTop.Core.Players;
using TableTop.Core.Snapshots;

namespace ChineseCheckers;

public sealed class ChineseCheckersGameController : GameController
{
    private IReadOnlyList<PlayerId> _playerOrder = Array.Empty<PlayerId>();

    private Dictionary<PlayerId, IReadOnlyList<ChineseCheckersPiece>> _pieces = new();

    private Dictionary<PlayerId, ChineseCheckersRegion> _startingRegions = new();

    public ChineseCheckersConfiguration Configuration { get; private set; }

    public ChineseCheckersBoardLayout BoardLayout { get; private set; } = null!;

    public HexBoardGeometry Geometry => BoardLayout.Geometry;

    public Board Board { get; private set; } = null!;

    public IReadOnlyList<PlayerId> PlayerOrder => _playerOrder;

    public PlayerId? WinnerPlayerId { get; private set; }

    protected override string SnapshotGameTypeId => "chinesecheckers";

    private sealed record TransactionState(
        ChineseCheckersConfiguration Configuration,
        ChineseCheckersBoardLayout BoardLayout,
        Board Board,
        IReadOnlyList<PlayerId> PlayerOrder,
        Dictionary<PlayerId, IReadOnlyList<ChineseCheckersPiece>> Pieces,
        Dictionary<PlayerId, ChineseCheckersRegion> StartingRegions,
        PlayerId? WinnerPlayerId);

    public ChineseCheckersGameController(ChineseCheckersConfiguration? configuration = null)
    {
        Configuration = configuration ?? new ChineseCheckersConfiguration();
    }

    #region Initialization

    protected override void InitializeGame()
    {
        WinnerPlayerId = null;

        BoardLayout = ChineseCheckersBoardFactory.Create(Configuration);
        Board = BoardLayout.CreateBoard(State.Ids.CreateGameAreaId());

        if (!RegisterGameArea(Board))
            throw new InvalidOperationException("Failed to register the Chinese Checkers board.");

        InitializePlayers();

        StartTurn(_playerOrder[0]);
    }

    private void InitializePlayers()
    {
        var playerCount = Configuration.PlayerCount;
        var startingRegions = ChineseCheckersBoardLayout.GetStartingRegions(playerCount);

        var playerOrder = new List<PlayerId>(playerCount);

        _pieces = new Dictionary<PlayerId, IReadOnlyList<ChineseCheckersPiece>>(playerCount);
        _startingRegions = new Dictionary<PlayerId, ChineseCheckersRegion>(playerCount);

        for (var i = 0; i < playerCount; i++)
        {
            var playerId = State.Ids.CreatePlayerId();
            var startingRegion = startingRegions[i];

            if (!RegisterPlayer(new Player(playerId)))
                throw new InvalidOperationException("Failed to register a Chinese Checkers player.");

            playerOrder.Add(playerId);

            _startingRegions.Add(playerId, startingRegion);
            _pieces.Add(playerId, InitializePieces(playerId, startingRegion));
        }

        _playerOrder = playerOrder.AsReadOnly();
    }

    private IReadOnlyList<ChineseCheckersPiece> InitializePieces(
        PlayerId playerId,
        ChineseCheckersRegion startingRegion)
    {
        var startingPositions = BoardLayout.GetRegionPositions(startingRegion);
        var pieces = new List<ChineseCheckersPiece>(startingPositions.Count);

        foreach (var positionId in startingPositions)
        {
            var piece = new ChineseCheckersPiece(
                State.Ids.CreateGameObjectId(),
                playerId);

            if (!RegisterGameObject(piece))
                throw new InvalidOperationException("Failed to register a Chinese Checkers piece.");

            if (!MoveGameObject(piece.Id, Board.Id, positionId))
                throw new InvalidOperationException("Failed to place a Chinese Checkers piece.");

            pieces.Add(piece);
        }

        return pieces.AsReadOnly();
    }

    #endregion

    #region Player and Region Queries

    public IReadOnlyList<ChineseCheckersPiece> GetPieces(PlayerId playerId)
    {
        if (!_pieces.TryGetValue(playerId, out var pieces))
            throw new ArgumentException("The player is not registered.", nameof(playerId));

        return pieces;
    }

    public ChineseCheckersRegion GetStartingRegion(PlayerId playerId)
    {
        if (!_startingRegions.TryGetValue(playerId, out var region))
            throw new ArgumentException("The player is not registered.", nameof(playerId));

        return region;
    }

    public ChineseCheckersRegion GetDestinationRegion(PlayerId playerId)
    {
        return ChineseCheckersBoardLayout.GetOppositeRegion(
            GetStartingRegion(playerId));
    }

    public IReadOnlyList<PositionId> GetStartingPositions(PlayerId playerId)
    {
        return BoardLayout.GetRegionPositions(GetStartingRegion(playerId));
    }

    public IReadOnlyList<PositionId> GetDestinationPositions(PlayerId playerId)
    {
        return BoardLayout.GetRegionPositions(GetDestinationRegion(playerId));
    }

    public bool IsInDestinationRegion(PlayerId playerId, PositionId positionId)
    {
        return BoardLayout.IsInRegion(
            positionId,
            GetDestinationRegion(playerId));
    }

    #endregion

    #region Piece Queries

    public bool TryGetPiece(
    GameObjectId pieceId,
    out ChineseCheckersPiece? piece)
    {
        foreach (var playerPieces in _pieces.Values)
        {
            foreach (var candidate in playerPieces)
            {
                if (candidate.Id == pieceId)
                {
                    piece = candidate;
                    return true;
                }
            }
        }

        piece = null;

        return false;
    }

    public ChineseCheckersPiece GetPiece(GameObjectId pieceId)
    {
        if (!TryGetPiece(pieceId, out var piece))
            throw new ArgumentException("The piece does not exist.", nameof(pieceId));

        return piece!;
    }

    private bool IsRegisteredPiece(ChineseCheckersPiece piece)
    {
        if (!_pieces.TryGetValue(piece.OwnerPlayerId, out var pieces))
            return false;

        foreach (var candidate in pieces)
        {
            if (ReferenceEquals(candidate, piece))
                return true;
        }

        return false;
    }

    public PositionId GetPiecePosition(ChineseCheckersPiece piece)
    {
        if (piece is null)
            throw new ArgumentNullException(nameof(piece));

        if (!IsRegisteredPiece(piece))
            throw new ArgumentException("The piece does not belong to this game.", nameof(piece));

        if (!State.TryGetLocation(piece.Id, out var location)
            || location.AreaId != Board.Id
            || location.PositionId is not { } positionId)
        {
            throw new InvalidOperationException(
                "The Chinese Checkers piece has an invalid location.");
        }

        return positionId;
    }
    public bool IsPositionOccupied(PositionId positionId)
    {
        return Board.GetPosition(positionId).Objects.Count != 0;
    }

    public int GetCompletedPieceCount(PlayerId playerId)
    {
        var pieces = GetPieces(playerId);
        var destinationRegion = GetDestinationRegion(playerId);

        var count = 0;

        foreach (var piece in pieces)
        {
            var positionId = GetPiecePosition(piece);

            if (BoardLayout.IsInRegion(positionId, destinationRegion))
                count++;
        }

        return count;
    }

    public bool HasCompletedDestination(PlayerId playerId)
    {
        return GetCompletedPieceCount(playerId) == Configuration.PiecesPerPlayer;
    }

    #endregion

    #region Movement Queries

    private bool IsCurrentPlayer(PlayerId playerId)
    {
        return Status == GameStatus.InProgress
            && Turns.CurrentPlayerId == playerId
            && _pieces.ContainsKey(playerId)
            && !WinnerPlayerId.HasValue;
    }

    private bool CanMovePiece(ChineseCheckersPiece piece)
    {
        return IsRegisteredPiece(piece)
            && IsCurrentPlayer(piece.OwnerPlayerId);
    }

    public IReadOnlyList<PositionId> GetLegalMoveDestinations(
        ChineseCheckersPiece piece)
    {
        if (piece is null)
            throw new ArgumentNullException(nameof(piece));

        if (!CanMovePiece(piece))
            return Array.Empty<PositionId>();

        return ChineseCheckersMovementRules.GetStepDestinations(
            Geometry,
            GetPiecePosition(piece),
            IsPositionOccupied);
    }

    public IReadOnlyList<PositionId> GetLegalJumpDestinations(
        ChineseCheckersPiece piece)
    {
        if (piece is null)
            throw new ArgumentNullException(nameof(piece));

        if (!CanMovePiece(piece))
            return Array.Empty<PositionId>();

        return ChineseCheckersMovementRules.GetJumpDestinations(
            Geometry,
            GetPiecePosition(piece),
            IsPositionOccupied);
    }

    public bool HasLegalMoves(PlayerId playerId)
    {
        if (!IsCurrentPlayer(playerId))
            return false;

        foreach (var piece in GetPieces(playerId))
        {
            if (GetLegalMoveDestinations(piece).Count > 0
                || GetLegalJumpDestinations(piece).Count > 0)
            {
                return true;
            }
        }

        return false;
    }

    public bool CanPassTurn(PlayerId playerId)
    {
        return IsCurrentPlayer(playerId)
            && !HasLegalMoves(playerId);
    }

    public ChineseCheckersMovePreview CreateMovePreview(
        ChineseCheckersPiece piece)
    {
        if (piece is null)
            throw new ArgumentNullException(nameof(piece));

        if (!CanMovePiece(piece))
        {
            throw new InvalidOperationException(
                "The specified piece cannot currently be moved.");
        }

        return new ChineseCheckersMovePreview(this, piece);
    }

    #endregion

    #region Actions

    protected override bool ValidateAction(
        GameAction action,
        out string? errorMessage)
    {
        errorMessage = null;

        if (action is not MovePieceAction
            && action is not PassTurnAction)
        {
            errorMessage = "Unsupported Chinese Checkers action.";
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

        if (!IsCurrentPlayer(playerId))
        {
            errorMessage = "It is not this player's turn.";
            return false;
        }

        switch (action)
        {
            case MovePieceAction move:
                return ValidateMoveAction(
                    playerId,
                    move,
                    out errorMessage);

            case PassTurnAction:
                if (!CanPassTurn(playerId))
                {
                    errorMessage = "A player cannot pass while legal moves are available.";
                    return false;
                }

                return true;

            default:
                errorMessage = "Unsupported Chinese Checkers action.";
                return false;
        }
    }

    private bool ValidateMoveAction(
        PlayerId playerId,
        MovePieceAction action,
        out string? errorMessage)
    {
        errorMessage = null;

        if (!TryGetPiece(action.PieceId, out var piece)
            || piece is null)
        {
            errorMessage = "The specified piece does not exist.";
            return false;
        }

        if (piece.OwnerPlayerId != playerId)
        {
            errorMessage = "The player does not own this piece.";
            return false;
        }

        return ChineseCheckersMovementRules.TryValidatePath(
            Geometry,
            GetPiecePosition(piece),
            action.Path,
            IsPositionOccupied,
            out errorMessage);
    }

    protected override void ExecuteAction(GameAction action)
    {
        switch (action)
        {
            case MovePieceAction move:
                ExecuteMoveAction(move);
                break;

            case PassTurnAction pass:
                CompletePlayerTurn(pass.ActorPlayerId!.Value);
                break;

            default:
                throw new NotSupportedException(
                    "Unsupported Chinese Checkers action.");
        }
    }

    private void ExecuteMoveAction(MovePieceAction action)
    {
        var playerId = action.ActorPlayerId!.Value;
        var piece = GetPiece(action.PieceId);

        foreach (var positionId in action.Path)
        {
            if (!MoveGameObject(piece.Id, Board.Id, positionId))
            {
                throw new InvalidOperationException(
                    "Failed to move the Chinese Checkers piece.");
            }
        }

        if (HasCompletedDestination(playerId))
        {
            WinnerPlayerId = playerId;

            EndTurn();
            FinishGame();

            return;
        }

        CompletePlayerTurn(playerId);
    }

    protected override GameAction CreateActionFromData(
        GameActionData actionData)
    {
        var playerId = actionData.ActorPlayerId
            ?? throw new InvalidOperationException(
                "A Chinese Checkers action requires an acting player.");

        return actionData switch
        {
            MovePieceActionData move =>
                new MovePieceAction(
                    playerId,
                    move.PieceId,
                    move.Path),

            PassTurnActionData =>
                new PassTurnAction(playerId),

            _ => throw new NotSupportedException(
                $"Unsupported action: {actionData.ActionType}")
        };
    }

    #endregion

    #region Turn Management

    private void CompletePlayerTurn(PlayerId playerId)
    {
        EndTurn();

        StartTurn(GetNextPlayer(playerId));
    }

    private PlayerId GetNextPlayer(PlayerId playerId)
    {
        for (var i = 0; i < _playerOrder.Count; i++)
        {
            if (_playerOrder[i] != playerId)
                continue;

            var nextIndex = (i + 1) % _playerOrder.Count;

            return _playerOrder[nextIndex];
        }

        throw new InvalidOperationException(
            "The player is missing from the turn order.");
    }

    #endregion

    #region Transactions

    protected override object? CaptureGameSpecificTransactionState()
    {
        return new TransactionState(
            Configuration,
            BoardLayout,
            Board,
            _playerOrder,
            new Dictionary<PlayerId, IReadOnlyList<ChineseCheckersPiece>>(_pieces),
            new Dictionary<PlayerId, ChineseCheckersRegion>(_startingRegions),
            WinnerPlayerId);
    }

    protected override void RestoreGameSpecificTransactionState(object? state)
    {
        if (state is not TransactionState snapshot)
            throw new ArgumentException("Invalid Chinese Checkers transaction state.", nameof(state));

        Configuration = snapshot.Configuration;
        BoardLayout = snapshot.BoardLayout;
        Board = snapshot.Board;

        _playerOrder = snapshot.PlayerOrder;

        _pieces = new Dictionary<PlayerId, IReadOnlyList<ChineseCheckersPiece>>(snapshot.Pieces);
        _startingRegions = new Dictionary<PlayerId, ChineseCheckersRegion>(snapshot.StartingRegions);

        WinnerPlayerId = snapshot.WinnerPlayerId;
    }

    #endregion

    #region Snapshots

    protected override GameSnapshotData CaptureGameSnapshotData()
    {
        var pieces = new List<ChineseCheckersPieceSnapshot>(
            Configuration.PlayerCount * Configuration.PiecesPerPlayer);

        foreach (var playerId in _playerOrder)
        {
            foreach (var piece in GetPieces(playerId))
            {
                pieces.Add(new ChineseCheckersPieceSnapshot(
                    piece.Id,
                    piece.OwnerPlayerId,
                    GetPiecePosition(piece)));
            }
        }

        return new ChineseCheckersSnapshotData(
            Configuration,
            Board.Id,
            _playerOrder,
            pieces,
            WinnerPlayerId);
    }

    protected override void RestoreGameSnapshotData(GameSnapshotData gameData)
    {
        if (gameData is not ChineseCheckersSnapshotData snapshot)
        {
            throw new ArgumentException(
                "Invalid Chinese Checkers snapshot data.",
                nameof(gameData));
        }

        var boardLayout = ChineseCheckersBoardFactory.Create(snapshot.Configuration);

        ValidateSnapshotData(snapshot, boardLayout);

        var board = boardLayout.CreateBoard(snapshot.BoardId);

        if (!RegisterGameArea(board))
            throw new InvalidOperationException("Failed to restore the Chinese Checkers board.");

        var playerCount = snapshot.Configuration.PlayerCount;
        var startingRegions = ChineseCheckersBoardLayout.GetStartingRegions(playerCount);

        var restoredRegions = new Dictionary<PlayerId, ChineseCheckersRegion>(playerCount);

        var pieceLists = new Dictionary<PlayerId, List<ChineseCheckersPiece>>(playerCount);

        for (var i = 0; i < playerCount; i++)
        {
            var playerId = snapshot.PlayerOrder[i];

            if (!RegisterPlayer(new Player(playerId)))
                throw new InvalidOperationException("Failed to restore a Chinese Checkers player.");

            restoredRegions.Add(playerId, startingRegions[i]);

            pieceLists.Add(
                playerId,
                new List<ChineseCheckersPiece>(snapshot.Configuration.PiecesPerPlayer));
        }

        foreach (var pieceData in snapshot.Pieces)
        {
            var piece = new ChineseCheckersPiece(
                pieceData.Id,
                pieceData.OwnerPlayerId);

            if (!RegisterGameObject(piece))
                throw new InvalidOperationException("Failed to restore a Chinese Checkers piece.");

            if (!MoveGameObject(piece.Id, board.Id, pieceData.PositionId))
                throw new InvalidOperationException("Failed to restore a Chinese Checkers piece location.");

            pieceLists[piece.OwnerPlayerId].Add(piece);
        }

        var restoredPieces =
            new Dictionary<PlayerId, IReadOnlyList<ChineseCheckersPiece>>(playerCount);

        foreach (var playerId in snapshot.PlayerOrder)
        {
            restoredPieces.Add(
                playerId,
                pieceLists[playerId].AsReadOnly());
        }

        Configuration = snapshot.Configuration;
        BoardLayout = boardLayout;
        Board = board;

        _playerOrder = new List<PlayerId>(snapshot.PlayerOrder).AsReadOnly();
        _pieces = restoredPieces;
        _startingRegions = restoredRegions;

        WinnerPlayerId = snapshot.WinnerPlayerId;
    }

    private static void ValidateSnapshotData(
    ChineseCheckersSnapshotData snapshot,
    ChineseCheckersBoardLayout boardLayout)
    {
        var configuration = snapshot.Configuration;
        var playerCount = configuration.PlayerCount;
        var piecesPerPlayer = configuration.PiecesPerPlayer;

        if (snapshot.PlayerOrder.Count != playerCount)
        {
            throw new ArgumentException(
                "Snapshot player count does not match configuration.");
        }

        if (snapshot.Pieces.Count != playerCount * piecesPerPlayer)
        {
            throw new ArgumentException(
                "Snapshot piece count does not match configuration.");
        }

        var players = new HashSet<PlayerId>();
        var pieceCounts = new Dictionary<PlayerId, int>();
        var completedCounts = new Dictionary<PlayerId, int>();

        var destinationRegions =
            new Dictionary<PlayerId, ChineseCheckersRegion>();

        var startingRegions =
            ChineseCheckersBoardLayout.GetStartingRegions(playerCount);

        for (var i = 0; i < playerCount; i++)
        {
            var playerId = snapshot.PlayerOrder[i];

            if (!players.Add(playerId))
                throw new ArgumentException("The snapshot contains duplicate players.");

            pieceCounts.Add(playerId, 0);
            completedCounts.Add(playerId, 0);

            destinationRegions.Add(
                playerId,
                ChineseCheckersBoardLayout.GetOppositeRegion(startingRegions[i]));
        }

        if (snapshot.WinnerPlayerId is { } winner
            && !players.Contains(winner))
        {
            throw new ArgumentException(
                "The winner is not a registered player.");
        }

        var pieceIds = new HashSet<GameObjectId>();
        var occupiedPositions = new HashSet<PositionId>();

        foreach (var piece in snapshot.Pieces)
        {
            if (!pieceIds.Add(piece.Id))
                throw new ArgumentException("The snapshot contains duplicate piece IDs.");

            if (!players.Contains(piece.OwnerPlayerId))
                throw new ArgumentException("A piece belongs to an unknown player.");

            if (!boardLayout.Geometry.ContainsPosition(piece.PositionId))
                throw new ArgumentException("A piece has an invalid position.");

            if (!occupiedPositions.Add(piece.PositionId))
                throw new ArgumentException("Multiple pieces occupy the same position.");

            pieceCounts[piece.OwnerPlayerId]++;

            if (boardLayout.IsInRegion(
                    piece.PositionId,
                    destinationRegions[piece.OwnerPlayerId]))
            {
                completedCounts[piece.OwnerPlayerId]++;
            }
        }

        foreach (var playerId in snapshot.PlayerOrder)
        {
            if (pieceCounts[playerId] != piecesPerPlayer)
            {
                throw new ArgumentException(
                    "A player has an incorrect number of pieces.");
            }

            var hasCompletedDestination =
                completedCounts[playerId] == piecesPerPlayer;

            var isWinner =
                snapshot.WinnerPlayerId == playerId;

            if (hasCompletedDestination != isWinner)
            {
                throw new ArgumentException(
                    "The winning player and piece positions disagree.");
            }
        }
    }

    #endregion

}
