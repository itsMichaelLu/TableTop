using System;
using TableTop.Core.Areas;
using TableTop.Core.Identifiers;
using Xunit;

namespace TableTop.Core.Tests.Areas;

public class BoardTests
{
    private static Board CreateLineBoard()
    {
        return new Board(
            new GameAreaId(1),
            [
                [new PositionId(1)],
                [new PositionId(0), new PositionId(2)],
                [new PositionId(1)]
            ]);
    }

    #region Board Topology Tests

    [Fact]
    public void Constructor_CreatesPositions()
    {
        var board = CreateLineBoard();

        Assert.Equal(3, board.PositionCount);

        Assert.Equal(new PositionId(0), board.GetPosition(new PositionId(0)).Id);
        Assert.Equal(new PositionId(1), board.GetPosition(new PositionId(1)).Id);
        Assert.Equal(new PositionId(2), board.GetPosition(new PositionId(2)).Id);
    }

    [Fact]
    public void GetPosition_ReturnsNeighbours()
    {
        var board = CreateLineBoard();

        var neighbours = board
            .GetPosition(new PositionId(1))
            .Neighbours;

        Assert.Equal(2, neighbours.Count);
        Assert.Contains(new PositionId(0), neighbours);
        Assert.Contains(new PositionId(2), neighbours);
    }

    [Fact]
    public void GetPosition_InvalidId_Throws()
    {
        var board = CreateLineBoard();

        Assert.Throws<ArgumentOutOfRangeException>(() => board.GetPosition(new PositionId(3)));

        Assert.Throws<ArgumentOutOfRangeException>(() => board.GetPosition(new PositionId(-1)));
    }

    #endregion

    #region Object Addition Tests

    [Fact]
    public void AddObject_AddsObjectToPositionAndBoard()
    {
        var board = CreateLineBoard();
        var objectId = new GameObjectId(1);
        var positionId = new PositionId(1);

        var result = board.AddObject(objectId, positionId);

        Assert.True(result);
        Assert.True(board.Contains(objectId));
        Assert.Equal(1, board.Count);

        Assert.Contains(objectId, board.GetPosition(positionId).Objects);
    }

    [Fact]
    public void AddObject_AllowsMultipleObjectsAtSamePosition()
    {
        var board = CreateLineBoard();
        var first = new GameObjectId(1);
        var second = new GameObjectId(2);
        var positionId = new PositionId(1);

        board.AddObject(first, positionId);
        board.AddObject(second, positionId);

        var position = board.GetPosition(positionId);

        Assert.Equal(2, position.Objects.Count);
        Assert.Contains(first, position.Objects);
        Assert.Contains(second, position.Objects);
    }

    [Fact]
    public void AddObject_DuplicateObject_DoesNotAddAgain()
    {
        var board = CreateLineBoard();
        var objectId = new GameObjectId(1);

        board.AddObject(objectId, new PositionId(0));

        var result = board.AddObject(objectId, new PositionId(1));

        Assert.False(result);
        Assert.Single(board.GetPosition(new PositionId(0)).Objects);
        Assert.Empty(board.GetPosition(new PositionId(1)).Objects);
    }

    [Fact]
    public void AddObject_InvalidPosition_Throws()
    {
        var board = CreateLineBoard();

        Assert.Throws<ArgumentOutOfRangeException>(() => board.AddObject(new GameObjectId(1), new PositionId(3)));

        Assert.Empty(board);
    }

    [Fact]
    public void AddObject_NullPosition_Throws()
    {
        var board = CreateLineBoard();

        Assert.Throws<ArgumentException>(() => board.AddObject(new GameObjectId(1), null));

        Assert.Empty(board);
    }

    #endregion

    #region Object Removal Tests

    [Fact]
    public void RemoveObject_RemovesObjectFromPositionAndBoard()
    {
        var board = CreateLineBoard();
        var objectId = new GameObjectId(1);
        var positionId = new PositionId(1);

        board.AddObject(objectId, positionId);

        var result = board.RemoveObject(objectId, positionId);

        Assert.True(result);
        Assert.False(board.Contains(objectId));
        Assert.Empty(board.GetPosition(positionId).Objects);
    }

    [Fact]
    public void RemoveObject_WrongPosition_ThrowsWithoutRemovingMembership()
    {
        var board = CreateLineBoard();
        var objectId = new GameObjectId(1);

        board.AddObject(objectId, new PositionId(0));

        Assert.Throws<InvalidOperationException>(() => board.RemoveObject(objectId, new PositionId(1)));

        Assert.True(board.Contains(objectId));
        Assert.Contains(objectId, board.GetPosition(new PositionId(0)).Objects);
    }

    #endregion
}
