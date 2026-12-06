using System;
using System.Collections.Generic;
using TableTop.Core.Areas;
using TableTop.Core.Identifiers;

namespace TableTop.Core.Geometry;

public static class BoardGraphAlgorithms
{
    /// <summary>
    /// Finds every position reachable from the starting position.
    /// Positions must satisfy the supplied traversal predicate.
    /// </summary>
    public static IReadOnlyList<PositionId> GetConnectedPositions(
        Board board,
        PositionId startPositionId,
        Func<BoardPosition, bool>? canTraverse = null)
    {
        if (board is null)
            throw new ArgumentNullException(nameof(board));

        var startPosition = board.GetPosition(startPositionId);
        var result = new List<PositionId>();

        if (canTraverse is not null && !canTraverse(startPosition))
            return result.AsReadOnly();

        var visited = new bool[board.PositionCount];

        TraverseComponent(
            board,
            startPositionId,
            canTraverse,
            visited,
            result);

        return result.AsReadOnly();
    }

    /// <summary>
    /// Finds all connected components containing positions
    /// that satisfy the supplied predicate.
    ///
    /// Intended for boards with reciprocal neighbour relationships.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<PositionId>> GetConnectedComponents(
        Board board,
        Func<BoardPosition, bool>? canTraverse = null)
    {
        if (board is null)
            throw new ArgumentNullException(nameof(board));

        var visited = new bool[board.PositionCount];
        var components = new List<IReadOnlyList<PositionId>>();

        for (var i = 0; i < board.PositionCount; i++)
        {
            if (visited[i])
                continue;

            var positionId = new PositionId(i);
            var position = board.GetPosition(positionId);

            if (canTraverse is not null && !canTraverse(position))
            {
                visited[i] = true;
                continue;
            }

            var component = new List<PositionId>();

            TraverseComponent(
                board,
                positionId,
                canTraverse,
                visited,
                component);

            components.Add(component.AsReadOnly());
        }

        return components.AsReadOnly();
    }

    /// <summary>
    /// Determines whether all board positions form one connected component.
    /// </summary>
    public static bool IsConnected(Board board)
    {
        if (board is null)
            throw new ArgumentNullException(nameof(board));

        return GetConnectedPositions(
            board,
            new PositionId(0)).Count == board.PositionCount;
    }

    /// <summary>
    /// Calculates shortest-path distances from the starting position.
    /// Distances are measured in edges.
    /// Unreachable positions have a distance of -1.
    /// </summary>
    public static IReadOnlyList<int> GetShortestDistances(
        Board board,
        PositionId startPositionId,
        Func<BoardPosition, bool>? canTraverse = null)
    {
        if (board is null)
            throw new ArgumentNullException(nameof(board));

        var startPosition = board.GetPosition(startPositionId);

        var distances = new int[board.PositionCount];

        for (var i = 0; i < distances.Length; i++)
            distances[i] = -1;

        if (canTraverse is not null && !canTraverse(startPosition))
            return Array.AsReadOnly(distances);

        var queue = new Queue<PositionId>();

        distances[startPositionId.ToInt()] = 0;
        queue.Enqueue(startPositionId);

        while (queue.Count > 0)
        {
            var currentId = queue.Dequeue();
            var current = board.GetPosition(currentId);
            var nextDistance = distances[currentId.ToInt()] + 1;

            foreach (var neighbourId in current.Neighbours)
            {
                var neighbourIndex = neighbourId.ToInt();

                if (distances[neighbourIndex] >= 0)
                    continue;

                var neighbour = board.GetPosition(neighbourId);

                if (canTraverse is not null && !canTraverse(neighbour))
                    continue;

                distances[neighbourIndex] = nextDistance;
                queue.Enqueue(neighbourId);
            }
        }

        return Array.AsReadOnly(distances);
    }

    /// <summary>
    /// Finds the maximum finite shortest-path distance between
    /// traversable positions, measured in edges.
    ///
    /// Disconnected components are evaluated independently.
    /// Returns zero if no traversable pair is found.
    /// </summary>
    public static int GetMaximumShortestDistance(
        Board board,
        Func<BoardPosition, bool>? canTraverse = null)
    {
        if (board is null)
            throw new ArgumentNullException(nameof(board));

        var maximumDistance = 0;

        for (var i = 0; i < board.PositionCount; i++)
        {
            var positionId = new PositionId(i);
            var position = board.GetPosition(positionId);

            if (canTraverse is not null && !canTraverse(position))
                continue;

            var distances = GetShortestDistances(
                board,
                positionId,
                canTraverse);

            foreach (var distance in distances)
            {
                if (distance > maximumDistance)
                    maximumDistance = distance;
            }
        }

        return maximumDistance;
    }

    private static void TraverseComponent(
        Board board,
        PositionId startPositionId,
        Func<BoardPosition, bool>? canTraverse,
        bool[] visited,
        List<PositionId> result)
    {
        var queue = new Queue<PositionId>();

        visited[startPositionId.ToInt()] = true;
        queue.Enqueue(startPositionId);

        while (queue.Count > 0)
        {
            var currentId = queue.Dequeue();
            var current = board.GetPosition(currentId);

            result.Add(currentId);

            foreach (var neighbourId in current.Neighbours)
            {
                var neighbourIndex = neighbourId.ToInt();

                if (visited[neighbourIndex])
                    continue;

                var neighbour = board.GetPosition(neighbourId);

                if (canTraverse is not null && !canTraverse(neighbour))
                    continue;

                visited[neighbourIndex] = true;
                queue.Enqueue(neighbourId);
            }
        }
    }
}
