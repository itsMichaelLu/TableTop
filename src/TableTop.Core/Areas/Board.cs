using System;
using System.Collections.Generic;
using TableTop.Core.Identifiers;

namespace TableTop.Core.Areas;

public sealed class Board : GameArea
{
    private readonly BoardPosition[] _positions;

    public int PositionCount => _positions.Length;

    public Board(GameAreaId id, params PositionId[][] neighbours)
        : base(id)
    {
        if (neighbours is null)
            throw new ArgumentNullException(nameof(neighbours));

        if (neighbours.Length == 0)
            throw new ArgumentException("A board must contain at least one position.", nameof(neighbours));

        _positions = new BoardPosition[neighbours.Length];

        for (var i = 0; i < neighbours.Length; i++)
        {
            var positionNeighbours = neighbours[i]
                ?? throw new ArgumentException("Position neighbour collections cannot be null.", nameof(neighbours));

            var positionId = new PositionId(i);
            var seen = new HashSet<PositionId>();

            foreach (var neighbourId in positionNeighbours)
            {
                ValidatePositionId(neighbourId);

                if (neighbourId == positionId)
                    throw new ArgumentException("A position cannot be its own neighbour.", nameof(neighbours));

                if (!seen.Add(neighbourId))
                    throw new ArgumentException("A position cannot contain duplicate neighbours.", nameof(neighbours));
            }

            _positions[i] = new BoardPosition(positionId, positionNeighbours);
        }
    }

    public BoardPosition GetPosition(PositionId positionId)
    {
        ValidatePositionId(positionId);

        return _positions[positionId.ToInt()];
    }

    private void ValidatePositionId(PositionId positionId)
    {
        if ((uint)positionId.ToInt() >= (uint)_positions.Length)
            throw new ArgumentOutOfRangeException(nameof(positionId), positionId, "The position does not exist on this board.");
    }

    protected override void ValidateObjectPosition(PositionId? positionId)
    {
        if (positionId is not { } id)
            throw new ArgumentException("Objects on a board must have a position.", nameof(positionId));

        ValidatePositionId(id);
    }

    protected override void OnObjectAdded(GameObjectId objectId, PositionId? positionId)
    {
        if (positionId is not { } id)
            throw new ArgumentException("Objects added to a board must have a position.", nameof(positionId));

        GetPosition(id).AddObject(objectId);
    }

    protected override void OnObjectRemoved(GameObjectId objectId, PositionId? positionId)
    {
        if (positionId is not { } id)
            throw new ArgumentException("Objects removed from a board must have a position.", nameof(positionId));

        if (!GetPosition(id).RemoveObject(objectId))
            throw new InvalidOperationException("The object was not found at the specified position.");
    }

    internal override GameAreaObjectState[] CaptureContents(
    Func<GameObjectId, PositionId?> getPositionId)
    {
        var contents = new GameAreaObjectState[Count];
        var index = 0;

        foreach (var position in _positions)
        {
            foreach (var objectId in position.Objects)
            {
                contents[index++] = new GameAreaObjectState(
                    objectId,
                    position.Id);
            }
        }

        return contents;
    }

}
