using System;
using System.Collections.Generic;
using TableTop.Core.Areas;
using TableTop.Core.Identifiers;
using TableTop.Core.Objects;
using TableTop.Core.Players;
using TableTop.Core.State;
using Xunit;
using System.Linq;

namespace TableTop.Core.Tests.State;

public class GameStateTests
{
    #region Test Helpers

    private sealed class TestGameArea(GameAreaId id) : GameArea(id);

    private static Board CreateBoard()
    {
        return new Board(
            new GameAreaId(1),
            [
                [new PositionId(1)],
                [new PositionId(0), new PositionId(2)],
                [new PositionId(1)]
            ]);
    }

    private static GameObjectLocation GetLocation(GameState state, GameObjectId objectId)
    {
        Assert.True(state.TryGetLocation(objectId, out var location));
        return location;
    }

    #endregion

    #region Enumeration Tests

    [Fact]
    public void GameObjects_EnumeratesRegisteredObjects()
    {
        var state = new GameState();

        var first = new GameObject(new GameObjectId(1));
        var second = new GameObject(new GameObjectId(2));

        state.AddGameObject(first);
        state.AddGameObject(second);

        Assert.Equal(2, state.GameObjects.Count());
        Assert.Contains(first, state.GameObjects);
        Assert.Contains(second, state.GameObjects);
    }

    [Fact]
    public void GameAreas_EnumeratesRegisteredAreas()
    {
        var state = new GameState();

        var first = new TestGameArea(new GameAreaId(1));
        var second = new TestGameArea(new GameAreaId(2));

        state.AddGameArea(first);
        state.AddGameArea(second);

        Assert.Equal(2, state.GameAreas.Count());
        Assert.Contains(first, state.GameAreas);
        Assert.Contains(second, state.GameAreas);
    }

    [Fact]
    public void Players_EnumeratesRegisteredPlayers()
    {
        var state = new GameState();

        var first = new Player(new PlayerId(1));
        var second = new Player(new PlayerId(2));

        state.AddPlayer(first);
        state.AddPlayer(second);

        Assert.Equal(2, state.Players.Count());
        Assert.Contains(first, state.Players);
        Assert.Contains(second, state.Players);
    }

    #endregion

    #region Registration Tests

    [Fact]
    public void AddGameObject_RegistersObject()
    {
        var state = new GameState();
        var gameObject = new GameObject(new GameObjectId(1));

        Assert.True(state.AddGameObject(gameObject));
        Assert.Equal(1, state.GameObjectCount);

        Assert.True(state.TryGetGameObject(gameObject.Id, out var retrieved));

        Assert.Same(gameObject, retrieved);
    }

    [Fact]
    public void AddGameObject_DuplicateId_ReturnsFalse()
    {
        var state = new GameState();

        Assert.True(state.AddGameObject(new GameObject(new GameObjectId(1))));

        Assert.False(state.AddGameObject(new GameObject(new GameObjectId(1))));

        Assert.Equal(1, state.GameObjectCount);
    }

    [Fact]
    public void AddGameArea_RegistersArea()
    {
        var state = new GameState();
        var area = new TestGameArea(new GameAreaId(1));

        Assert.True(state.AddGameArea(area));
        Assert.Equal(1, state.GameAreaCount);

        Assert.True(state.TryGetGameArea(area.Id, out var retrieved));

        Assert.Same(area, retrieved);
    }

    [Fact]
    public void AddGameArea_DuplicateId_ReturnsFalse()
    {
        var state = new GameState();

        Assert.True(state.AddGameArea(new TestGameArea(new GameAreaId(1))));

        Assert.False(state.AddGameArea(new TestGameArea(new GameAreaId(1))));

        Assert.Equal(1, state.GameAreaCount);
    }

    #endregion

    #region Object Movement Tests

    [Fact]
    public void MoveObject_PlacesUnlocatedObject()
    {
        var state = new GameState();
        var gameObject = new GameObject(new GameObjectId(1));
        var area = new TestGameArea(new GameAreaId(1));

        state.AddGameObject(gameObject);
        state.AddGameArea(area);

        state.MoveObject(gameObject.Id, area.Id);

        Assert.True(area.Contains(gameObject.Id));
        Assert.Equal(1, area.Count);
        Assert.Equal(new GameObjectLocation(area.Id), GetLocation(state, gameObject.Id));
    }

    [Fact]
    public void MoveObject_TransfersBetweenAreas()
    {
        var state = new GameState();
        var gameObject = new GameObject(new GameObjectId(1));
        var firstArea = new TestGameArea(new GameAreaId(1));
        var secondArea = new TestGameArea(new GameAreaId(2));

        state.AddGameObject(gameObject);
        state.AddGameArea(firstArea);
        state.AddGameArea(secondArea);

        state.MoveObject(gameObject.Id, firstArea.Id);
        state.MoveObject(gameObject.Id, secondArea.Id);

        Assert.False(firstArea.Contains(gameObject.Id));
        Assert.True(secondArea.Contains(gameObject.Id));

        Assert.Equal(new GameObjectLocation(secondArea.Id), GetLocation(state, gameObject.Id));
    }

    [Fact]
    public void MoveObject_ChangesBoardPosition()
    {
        var state = new GameState();
        var gameObject = new GameObject(new GameObjectId(1));
        var board = CreateBoard();

        state.AddGameObject(gameObject);
        state.AddGameArea(board);

        state.MoveObject(gameObject.Id, board.Id, new PositionId(0));

        state.MoveObject(gameObject.Id, board.Id, new PositionId(2));

        Assert.Empty(board.GetPosition(new PositionId(0)).Objects);
        Assert.Contains(gameObject.Id, board.GetPosition(new PositionId(2)).Objects);

        Assert.Equal(new GameObjectLocation(board.Id, new PositionId(2)), GetLocation(state, gameObject.Id));
    }

    [Fact]
    public void MoveObject_InvalidBoardPosition_PreservesOldLocation()
    {
        var state = new GameState();
        var gameObject = new GameObject(new GameObjectId(1));
        var board = CreateBoard();

        state.AddGameObject(gameObject);
        state.AddGameArea(board);

        state.MoveObject(gameObject.Id, board.Id, new PositionId(0));

        Assert.Throws<ArgumentOutOfRangeException>(() => state.MoveObject(gameObject.Id, board.Id, new PositionId(99)));

        Assert.Contains(gameObject.Id, board.GetPosition(new PositionId(0)).Objects);

        Assert.Equal(new GameObjectLocation(board.Id, new PositionId(0)), GetLocation(state, gameObject.Id));
    }

    [Fact]
    public void MoveObject_UnknownObject_Throws()
    {
        var state = new GameState();
        var area = new TestGameArea(new GameAreaId(1));

        state.AddGameArea(area);

        Assert.Throws<KeyNotFoundException>(() => state.MoveObject(new GameObjectId(99), area.Id));
    }

    [Fact]
    public void MoveObject_UnknownArea_Throws()
    {
        var state = new GameState();

        state.AddGameObject(new GameObject(new GameObjectId(1)));

        Assert.Throws<KeyNotFoundException>(() => state.MoveObject(new GameObjectId(1), new GameAreaId(99)));
    }

    #endregion

    #region Object Removal Tests

    [Fact]
    public void RemoveGameObject_RemovesObjectFromAreaAndRegistry()
    {
        var state = new GameState();
        var gameObject = new GameObject(new GameObjectId(1));
        var area = new TestGameArea(new GameAreaId(1));

        state.AddGameObject(gameObject);
        state.AddGameArea(area);
        state.MoveObject(gameObject.Id, area.Id);

        Assert.True(state.RemoveGameObject(gameObject.Id));

        Assert.False(area.Contains(gameObject.Id));
        Assert.False(state.TryGetGameObject(gameObject.Id, out _));
        Assert.False(state.TryGetLocation(gameObject.Id, out _));
        Assert.Equal(0, state.GameObjectCount);
        Assert.Equal(0, state.LocatedObjectCount);
    }

    [Fact]
    public void RemoveGameObject_UnlocatedObject_Succeeds()
    {
        var state = new GameState();
        var gameObject = new GameObject(new GameObjectId(1));

        state.AddGameObject(gameObject);

        Assert.True(state.RemoveGameObject(gameObject.Id));
        Assert.Equal(0, state.GameObjectCount);
    }

    [Fact]
    public void RemoveGameObject_UnknownObject_ReturnsFalse()
    {
        var state = new GameState();

        Assert.False(state.RemoveGameObject(new GameObjectId(99)));
    }

    #endregion
}
