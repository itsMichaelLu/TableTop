using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ChineseCheckers.Actions;
using ChineseCheckers.Objects;
using TableTop.Core;
using TableTop.Core.Identifiers;
using TableTop.Core.State;

namespace ChineseCheckers.Movement;

public sealed class ChineseCheckersMovePreview
{
    private readonly ChineseCheckersGameController _game;
    private readonly GameState _baseState;

    private readonly List<PositionId> _path = [];
    private readonly ReadOnlyCollection<PositionId> _pathView;

    private bool _invalidated;

    public long BaseRevision { get; }

    public PlayerId PlayerId { get; }

    public GameObjectId PieceId { get; }

    public PositionId OriginalPositionId { get; }

    public PositionId CurrentPositionId =>
        _path.Count == 0
            ? OriginalPositionId
            : _path[_path.Count - 1];

    public IReadOnlyList<PositionId> Path => _pathView;

    public bool IsValid
    {
        get
        {
            if (_invalidated)
                return false;

            if (!ReferenceEquals(_baseState, _game.State)
                || _game.Revision != BaseRevision
                || _game.Status != GameStatus.InProgress
                || _game.Turns.CurrentPlayerId != PlayerId)
            {
                _invalidated = true;
                return false;
            }

            return true;
        }
    }

    public bool CanUndo => IsValid && _path.Count > 0;

    public bool CanSubmit =>
        IsValid
        && _path.Count > 0
        && CurrentPositionId != OriginalPositionId;

    public bool IsAdjacentMove =>
        _path.Count == 1
        && _game.Geometry.AreAdjacent(
            OriginalPositionId,
            _path[0]);

    internal ChineseCheckersMovePreview(
        ChineseCheckersGameController game,
        ChineseCheckersPiece piece)
    {
        _game = game;
        _baseState = game.State;

        BaseRevision = game.Revision;
        PlayerId = piece.OwnerPlayerId;
        PieceId = piece.Id;

        OriginalPositionId = game.GetPiecePosition(piece);

        _pathView = _path.AsReadOnly();
    }

    #region Movement Queries

    public IReadOnlyList<PositionId> GetLegalDestinations()
    {
        if (!IsValid || IsAdjacentMove)
            return Array.Empty<PositionId>();

        var destinations = new List<PositionId>();

        if (_path.Count == 0)
        {
            destinations.AddRange(
                ChineseCheckersMovementRules.GetStepDestinations(
                    _game.Geometry,
                    CurrentPositionId,
                    IsPositionOccupied));
        }

        destinations.AddRange(
            ChineseCheckersMovementRules.GetJumpDestinations(
                _game.Geometry,
                CurrentPositionId,
                IsPositionOccupied));

        return destinations.AsReadOnly();
    }

    public bool IsPositionOccupied(PositionId positionId)
    {
        EnsureValid();

        return ChineseCheckersMovementRules.IsOccupiedDuringMovement(
            positionId,
            OriginalPositionId,
            CurrentPositionId,
            _game.IsPositionOccupied);
    }

    #endregion

    #region Preview Operations

    public bool TryMove(PositionId destinationPositionId)
    {
        if (!IsValid || IsAdjacentMove)
            return false;

        var currentPositionId = CurrentPositionId;

        var isLegalStep =
            _path.Count == 0
            && ChineseCheckersMovementRules.IsLegalStep(
                _game.Geometry,
                currentPositionId,
                destinationPositionId,
                IsPositionOccupied);

        var isLegalJump =
            ChineseCheckersMovementRules.IsLegalJump(
                _game.Geometry,
                currentPositionId,
                destinationPositionId,
                IsPositionOccupied);

        if (!isLegalStep && !isLegalJump)
            return false;

        _path.Add(destinationPositionId);

        return true;
    }

    public bool Undo()
    {
        if (!CanUndo)
            return false;

        _path.RemoveAt(_path.Count - 1);

        return true;
    }

    public void Reset()
    {
        _path.Clear();
    }

    public void Invalidate()
    {
        _invalidated = true;
    }

    #endregion

    #region Action Creation

    public MovePieceAction CreateAction()
    {
        if (!CanSubmit)
        {
            throw new InvalidOperationException(
                "The current movement preview cannot be submitted.");
        }

        return new MovePieceAction(
            PlayerId,
            PieceId,
            _pathView);
    }

    private void EnsureValid()
    {
        if (!IsValid)
            throw new InvalidOperationException("The movement preview is no longer valid.");
    }

    #endregion
}
