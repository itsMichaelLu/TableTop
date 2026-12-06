using System;
using TableTop.Core.Areas;
using TableTop.Core.Geometry;
using TableTop.Core.Identifiers;
using Xunit;

namespace TableTop.Core.Tests;

public sealed class BoardGraphAlgorithmsTests
{
    private static Board CreateLinearBoard()
    {
        return new Board(
            new GameAreaId(0),
            [new PositionId(1)],
            [new PositionId(0), new PositionId(2)],
            [new PositionId(1), new PositionId(3)],
            [new PositionId(2), new PositionId(4)],
            [new PositionId(3)]);
    }

    [Fact]
    public void GetConnectedPositions_ReturnsAllReachablePositions()
    {
        var board = CreateLinearBoard();

        var result = BoardGraphAlgorithms.GetConnectedPositions(
            board,
            new PositionId(0));

        Assert.Equal(
            new[]
            {
                new PositionId(0),
                new PositionId(1),
                new PositionId(2),
                new PositionId(3),
                new PositionId(4)
            },
            result);
    }

    [Fact]
    public void GetConnectedPositions_RespectsTraversalPredicate()
    {
        var board = CreateLinearBoard();

        var result = BoardGraphAlgorithms.GetConnectedPositions(
            board,
            new PositionId(0),
            position => position.Id.ToInt() != 2);

        Assert.Equal(
            new[]
            {
                new PositionId(0),
                new PositionId(1)
            },
            result);
    }

    [Fact]
    public void GetConnectedPositions_ExcludedStart_ReturnsEmpty()
    {
        var board = CreateLinearBoard();

        var result = BoardGraphAlgorithms.GetConnectedPositions(
            board,
            new PositionId(0),
            _ => false);

        Assert.Empty(result);
    }

    [Fact]
    public void GetConnectedComponents_SeparatedByExcludedPosition()
    {
        var board = CreateLinearBoard();

        var components = BoardGraphAlgorithms.GetConnectedComponents(
            board,
            position => position.Id.ToInt() != 2);

        Assert.Equal(2, components.Count);

        Assert.Equal(
            new[] { new PositionId(0), new PositionId(1) },
            components[0]);

        Assert.Equal(
            new[] { new PositionId(3), new PositionId(4) },
            components[1]);
    }

    [Fact]
    public void GetConnectedComponents_AllExcluded_ReturnsEmpty()
    {
        var board = CreateLinearBoard();

        Assert.Empty(
            BoardGraphAlgorithms.GetConnectedComponents(
                board,
                _ => false));
    }

    [Fact]
    public void IsConnected_ConnectedBoard_ReturnsTrue()
    {
        Assert.True(
            BoardGraphAlgorithms.IsConnected(CreateLinearBoard()));
    }

    [Fact]
    public void IsConnected_DisconnectedBoard_ReturnsFalse()
    {
        var board = new Board(
            new GameAreaId(0),
            [new PositionId(1)],
            [new PositionId(0)],
            []);

        Assert.False(BoardGraphAlgorithms.IsConnected(board));
    }

    [Fact]
    public void GetShortestDistances_ReturnsExpectedDistances()
    {
        var board = CreateLinearBoard();

        var distances = BoardGraphAlgorithms.GetShortestDistances(
            board,
            new PositionId(0));

        Assert.Equal(
            new[] { 0, 1, 2, 3, 4 },
            distances);
    }

    [Fact]
    public void GetShortestDistances_UnreachablePositions_ReturnMinusOne()
    {
        var board = CreateLinearBoard();

        var distances = BoardGraphAlgorithms.GetShortestDistances(
            board,
            new PositionId(0),
            position => position.Id.ToInt() != 2);

        Assert.Equal(
            new[] { 0, 1, -1, -1, -1 },
            distances);
    }

    [Fact]
    public void GetMaximumShortestDistance_LinearBoard()
    {
        var board = CreateLinearBoard();

        Assert.Equal(
            4,
            BoardGraphAlgorithms.GetMaximumShortestDistance(board));
    }

    [Fact]
    public void GetMaximumShortestDistance_DisconnectedComponents()
    {
        var board = CreateLinearBoard();

        var result = BoardGraphAlgorithms.GetMaximumShortestDistance(
            board,
            position => position.Id.ToInt() != 2);

        Assert.Equal(1, result);
    }

    [Fact]
    public void GetMaximumShortestDistance_CyclicBoard()
    {
        var board = new Board(
            new GameAreaId(0),
            [new PositionId(1), new PositionId(3)],
            [new PositionId(0), new PositionId(2)],
            [new PositionId(1), new PositionId(3)],
            [new PositionId(0), new PositionId(2)]);

        Assert.Equal(
            2,
            BoardGraphAlgorithms.GetMaximumShortestDistance(board));
    }

    [Fact]
    public void GetConnectedPositions_InvalidStart_Throws()
    {
        var board = CreateLinearBoard();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BoardGraphAlgorithms.GetConnectedPositions(
                board,
                new PositionId(100)));
    }
}
