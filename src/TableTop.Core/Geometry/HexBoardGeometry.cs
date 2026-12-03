using System;
using System.Collections.Generic;
using TableTop.Core.Areas;
using TableTop.Core.Identifiers;

namespace TableTop.Core.Geometry;

/// <summary>
/// Represents an immutable collection of hexagonal coordinates
/// and their corresponding board positions.
/// </summary>
public sealed class HexBoardGeometry
{
    private const int MissingPosition = -1;

    private readonly HexCoordinate[] _coordinates;
    private readonly Dictionary<HexCoordinate, PositionId> _positionIds;
    private readonly int[] _directionalNeighbours;

    public int PositionCount => _coordinates.Length;

    public HexBoardGeometry(IEnumerable<HexCoordinate> coordinates)
    {
        if (coordinates is null)
            throw new ArgumentNullException(nameof(coordinates));

        var coordinateList = new List<HexCoordinate>();

        _positionIds = new Dictionary<HexCoordinate, PositionId>();

        foreach (var coordinate in coordinates)
        {
            var positionId = new PositionId(coordinateList.Count);

            if (!_positionIds.TryAdd(coordinate, positionId))
                throw new ArgumentException("Duplicate coordinates are not allowed.", nameof(coordinates));

            coordinateList.Add(coordinate);
        }

        if (coordinateList.Count == 0)
            throw new ArgumentException("Geometry must contain at least one coordinate.", nameof(coordinates));

        _coordinates = coordinateList.ToArray();

        _directionalNeighbours = new int[
            checked(PositionCount * HexCoordinate.DirectionCount)];

        InitializeNeighbours();
    }

    #region Initialization

    private void InitializeNeighbours()
    {
        for (var i = 0; i < PositionCount; i++)
        {
            var coordinate = _coordinates[i];

            for (var direction = 0; direction < HexCoordinate.DirectionCount; direction++)
            {
                var neighbourCoordinate = coordinate.GetNeighbour((HexDirection)direction);
                var index = i * HexCoordinate.DirectionCount + direction;

                _directionalNeighbours[index] =
                    _positionIds.TryGetValue(neighbourCoordinate, out var neighbourId)
                        ? neighbourId.ToInt()
                        : MissingPosition;
            }
        }
    }

    #endregion

    #region Coordinate and Position Lookups

    public HexCoordinate GetCoordinate(PositionId positionId)
    {
        ValidatePositionId(positionId);

        return _coordinates[positionId.ToInt()];
    }

    public bool ContainsCoordinate(HexCoordinate coordinate)
    {
        return _positionIds.ContainsKey(coordinate);
    }

    public bool ContainsPosition(PositionId positionId)
    {
        return (uint)positionId.ToInt() < (uint)PositionCount;
    }

    public bool TryGetPositionId(HexCoordinate coordinate, out PositionId positionId)
    {
        return _positionIds.TryGetValue(coordinate, out positionId);
    }

    public PositionId GetPositionId(HexCoordinate coordinate)
    {
        if (!_positionIds.TryGetValue(coordinate, out var positionId))
            throw new KeyNotFoundException($"Coordinate '{coordinate}' does not exist in this geometry.");

        return positionId;
    }

    #endregion

    #region Neighbour Lookups

    public bool TryGetNeighbour(
        PositionId positionId,
        HexDirection direction,
        out PositionId neighbourId)
    {
        ValidatePositionId(positionId);
        ValidateDirection(direction);

        var index = positionId.ToInt() * HexCoordinate.DirectionCount + (int)direction;
        var neighbour = _directionalNeighbours[index];

        if (neighbour == MissingPosition)
        {
            neighbourId = default;
            return false;
        }

        neighbourId = new PositionId(neighbour);

        return true;
    }

    public IReadOnlyList<PositionId> GetNeighbours(PositionId positionId)
    {
        ValidatePositionId(positionId);

        var neighbours = new List<PositionId>(HexCoordinate.DirectionCount);
        var startIndex = positionId.ToInt() * HexCoordinate.DirectionCount;

        for (var i = 0; i < HexCoordinate.DirectionCount; i++)
        {
            var neighbour = _directionalNeighbours[startIndex + i];

            if (neighbour != MissingPosition)
                neighbours.Add(new PositionId(neighbour));
        }

        return neighbours.AsReadOnly();
    }

    public bool TryGetDirection(
        PositionId fromPositionId,
        PositionId toPositionId,
        out HexDirection direction)
    {
        ValidatePositionId(fromPositionId);
        ValidatePositionId(toPositionId);

        var startIndex = fromPositionId.ToInt() * HexCoordinate.DirectionCount;
        var target = toPositionId.ToInt();

        for (var i = 0; i < HexCoordinate.DirectionCount; i++)
        {
            if (_directionalNeighbours[startIndex + i] != target)
                continue;

            direction = (HexDirection)i;

            return true;
        }

        direction = default;

        return false;
    }

    public bool AreAdjacent(PositionId first, PositionId second)
    {
        return TryGetDirection(first, second, out _);
    }

    #endregion

    #region Spatial Queries

    public int GetDistance(PositionId first, PositionId second)
    {
        return GetCoordinate(first).DistanceTo(GetCoordinate(second));
    }

    /// <summary>
    /// Attempts to traverse a number of consecutive positions
    /// in the same direction.
    /// Every intermediate position must exist.
    /// </summary>
    public bool TryTraverse(
        PositionId startPositionId,
        HexDirection direction,
        int distance,
        out PositionId destinationId)
    {
        ValidatePositionId(startPositionId);
        ValidateDirection(direction);

        if (distance < 0)
            throw new ArgumentOutOfRangeException(nameof(distance));

        var current = startPositionId;

        for (var i = 0; i < distance; i++)
        {
            if (!TryGetNeighbour(current, direction, out var next))
            {
                destinationId = default;
                return false;
            }

            current = next;
        }

        destinationId = current;

        return true;
    }

    #endregion

    #region Board Creation

    /// <summary>
    /// Creates an empty board using this geometry's
    /// position IDs and neighbour relationships.
    /// </summary>
    public Board CreateBoard(GameAreaId areaId)
    {
        var neighbours = new PositionId[PositionCount][];

        for (var i = 0; i < PositionCount; i++)
        {
            var positionNeighbours = new List<PositionId>(HexCoordinate.DirectionCount);
            var startIndex = i * HexCoordinate.DirectionCount;

            for (var direction = 0; direction < HexCoordinate.DirectionCount; direction++)
            {
                var neighbour = _directionalNeighbours[startIndex + direction];

                if (neighbour != MissingPosition)
                    positionNeighbours.Add(new PositionId(neighbour));
            }

            neighbours[i] = positionNeighbours.ToArray();
        }

        return new Board(areaId, neighbours);
    }

    #endregion

    #region Validation

    private void ValidatePositionId(PositionId positionId)
    {
        if (!ContainsPosition(positionId))
            throw new ArgumentOutOfRangeException(nameof(positionId), positionId, "The position does not exist in this geometry.");
    }

    private static void ValidateDirection(HexDirection direction)
    {
        if ((uint)direction >= HexCoordinate.DirectionCount)
            throw new ArgumentOutOfRangeException(nameof(direction));
    }

    #endregion
}
