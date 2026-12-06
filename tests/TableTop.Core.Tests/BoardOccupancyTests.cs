using System;
using TableTop.Core.Areas;
using TableTop.Core.Identifiers;
using TableTop.Core.Objects;
using TableTop.Core.State;
using Xunit;

namespace TableTop.Core.Tests;

public sealed class BoardOccupancyTests
{
    private sealed class TestObject : GameObject
    {
        public TestObject(GameObjectId id)
            : base(id)
        {
        }
    }

    private static (GameState State, Board Board) CreateBoard()
    {
        var state = new GameState();

        var board = new Board(
            new GameAreaId(0),
            [new PositionId(1)],
            [new PositionId(0)]);

        state.AddGameArea(board);

        return (state, board);
    }

    private static GameObjectId AddObject(
        GameState state,
        Board board,
        int objectId,
        int positionId)
    {
        var id = new GameObjectId(objectId);

        state.AddGameObject(new TestObject(id));

        state.MoveObject(
            id,
            board.Id,
            new PositionId(positionId));

        return id;
    }

    [Fact]
    public void BoardPosition_PreservesInsertionOrder()
    {
        var (state, board) = CreateBoard();

        var first = AddObject(state, board, 10, 0);
        var second = AddObject(state, board, 5, 0);
        var third = AddObject(state, board, 2, 0);

        Assert.Equal(
            new[] { first, second, third },
            board.GetPosition(new PositionId(0)).Objects);
    }

    [Fact]
    public void RestoreCheckpoint_PreservesStackOrder()
    {
        var (state, board) = CreateBoard();

        var first = AddObject(state, board, 1, 0);
        var second = AddObject(state, board, 2, 0);
        var third = AddObject(state, board, 3, 0);

        state.MoveObject(
            first,
            board.Id,
            new PositionId(1));

        state.MoveObject(
            first,
            board.Id,
            new PositionId(0));

        var position = board.GetPosition(new PositionId(0));

        Assert.Equal(
            new[] { second, third, first },
            position.Objects);

        var checkpoint = state.CaptureCheckpoint();

        state.MoveObject(
            third,
            board.Id,
            new PositionId(1));

        state.RestoreCheckpoint(checkpoint);

        Assert.Equal(
            new[] { second, third, first },
            position.Objects);

        Assert.Empty(
            board.GetPosition(new PositionId(1)).Objects);
    }

    [Fact]
    public void RestoreCheckpoint_PreservesMultipleStacks()
    {
        var (state, board) = CreateBoard();

        var first = AddObject(state, board, 1, 0);
        var second = AddObject(state, board, 2, 0);
        var third = AddObject(state, board, 3, 1);
        var fourth = AddObject(state, board, 4, 1);

        state.MoveObject(first, board.Id, new PositionId(1));
        state.MoveObject(first, board.Id, new PositionId(0));

        var checkpoint = state.CaptureCheckpoint();

        state.MoveObject(second, board.Id, new PositionId(1));
        state.MoveObject(third, board.Id, new PositionId(0));

        state.RestoreCheckpoint(checkpoint);

        Assert.Equal(
            new[] { second, first },
            board.GetPosition(new PositionId(0)).Objects);

        Assert.Equal(
            new[] { third, fourth },
            board.GetPosition(new PositionId(1)).Objects);

        Assert.Equal(4, board.Count);
    }

    [Fact]
    public void MoveObject_InvalidPosition_PreservesStackOrder()
    {
        var (state, board) = CreateBoard();

        var first = AddObject(state, board, 1, 0);
        var second = AddObject(state, board, 2, 0);
        var third = AddObject(state, board, 3, 0);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            state.MoveObject(
                second,
                board.Id,
                new PositionId(100)));

        Assert.Equal(
            new[] { first, second, third },
            board.GetPosition(new PositionId(0)).Objects);

        Assert.True(state.TryGetLocation(second, out var location));
        Assert.Equal(board.Id, location.AreaId);
        Assert.Equal<PositionId?>(new PositionId(0), location.PositionId);
    }

    [Fact]
    public void MoveObject_MissingPosition_PreservesStackOrder()
    {
        var (state, board) = CreateBoard();

        var first = AddObject(state, board, 1, 0);
        var second = AddObject(state, board, 2, 0);
        var third = AddObject(state, board, 3, 0);

        Assert.Throws<ArgumentException>(() =>
            state.MoveObject(second, board.Id));

        Assert.Equal(
            new[] { first, second, third },
            board.GetPosition(new PositionId(0)).Objects);
    }

    [Fact]
    public void MoveObject_SamePosition_DoesNotChangeStackOrder()
    {
        var (state, board) = CreateBoard();

        var first = AddObject(state, board, 1, 0);
        var second = AddObject(state, board, 2, 0);
        var third = AddObject(state, board, 3, 0);

        state.MoveObject(
            second,
            board.Id,
            new PositionId(0));

        Assert.Equal(
            new[] { first, second, third },
            board.GetPosition(new PositionId(0)).Objects);
    }
}
