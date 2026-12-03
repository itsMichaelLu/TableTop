using System;
using System.Collections.Generic;
using TableTop.Core.Geometry;
using TableTop.Core.Identifiers;

namespace ChineseCheckers.Movement;

internal static class ChineseCheckersMovementRules
{
    public static bool IsLegalStep(
        HexBoardGeometry geometry,
        PositionId from,
        PositionId to,
        Func<PositionId, bool> isOccupied)
    {
        return geometry.ContainsPosition(from)
            && geometry.ContainsPosition(to)
            && geometry.AreAdjacent(from, to)
            && !isOccupied(to);
    }

    public static bool IsLegalJump(
        HexBoardGeometry geometry,
        PositionId from,
        PositionId to,
        Func<PositionId, bool> isOccupied)
    {
        if (!geometry.ContainsPosition(from)
            || !geometry.ContainsPosition(to)
            || isOccupied(to))
        {
            return false;
        }

        for (var i = 0; i < HexCoordinate.DirectionCount; i++)
        {
            var direction = (HexDirection)i;

            if (!geometry.TryGetNeighbour(from, direction, out var middle))
                continue;

            if (!isOccupied(middle))
                continue;

            if (!geometry.TryGetNeighbour(middle, direction, out var landing))
                continue;

            if (landing == to)
                return true;
        }

        return false;
    }

    public static IReadOnlyList<PositionId> GetStepDestinations(
        HexBoardGeometry geometry,
        PositionId from,
        Func<PositionId, bool> isOccupied)
    {
        var destinations = new List<PositionId>(HexCoordinate.DirectionCount);

        foreach (var neighbour in geometry.GetNeighbours(from))
        {
            if (!isOccupied(neighbour))
                destinations.Add(neighbour);
        }

        return destinations.AsReadOnly();
    }

    public static IReadOnlyList<PositionId> GetJumpDestinations(
        HexBoardGeometry geometry,
        PositionId from,
        Func<PositionId, bool> isOccupied)
    {
        var destinations = new List<PositionId>(HexCoordinate.DirectionCount);

        for (var i = 0; i < HexCoordinate.DirectionCount; i++)
        {
            var direction = (HexDirection)i;

            if (!geometry.TryGetNeighbour(from, direction, out var middle))
                continue;

            if (!isOccupied(middle))
                continue;

            if (!geometry.TryGetNeighbour(middle, direction, out var landing))
                continue;

            if (!isOccupied(landing))
                destinations.Add(landing);
        }

        return destinations.AsReadOnly();
    }

    public static bool IsOccupiedDuringMovement(
        PositionId positionId,
        PositionId originalPositionId,
        PositionId currentPositionId,
        Func<PositionId, bool> isOccupied)
    {
        if (positionId == currentPositionId)
            return true;

        if (positionId == originalPositionId)
            return false;

        return isOccupied(positionId);
    }

    public static bool TryValidatePath(
        HexBoardGeometry geometry,
        PositionId originalPositionId,
        IReadOnlyList<PositionId> path,
        Func<PositionId, bool> isOccupied,
        out string? errorMessage)
    {
        errorMessage = null;

        if (path.Count == 0)
        {
            errorMessage = "A movement path cannot be empty.";
            return false;
        }

        if (path[path.Count - 1] == originalPositionId)
        {
            errorMessage = "The piece must finish at a different position.";
            return false;
        }

        var currentPositionId = originalPositionId;

        bool IsOccupied(PositionId positionId)
        {
            return IsOccupiedDuringMovement(
                positionId,
                originalPositionId,
                currentPositionId,
                isOccupied);
        }

        if (path.Count == 1
            && IsLegalStep(
                geometry,
                currentPositionId,
                path[0],
                IsOccupied))
        {
            return true;
        }

        foreach (var destinationPositionId in path)
        {
            if (!IsLegalJump(
                    geometry,
                    currentPositionId,
                    destinationPositionId,
                    IsOccupied))
            {
                errorMessage = "The movement path contains an invalid jump.";
                return false;
            }

            currentPositionId = destinationPositionId;
        }

        return true;
    }
}
