using System;
using System.Linq;
using TableTop.Core.Areas;
using TableTop.Core.Identifiers;
using Xunit;

namespace TableTop.Core.Tests.Areas;

public class GameAreaTests
{
    private sealed class TestGameArea(GameAreaId id) : GameArea(id);

    [Fact]
    public void AddObject_AddsObjectToArea()
    {
        var area = new TestGameArea(new GameAreaId(1));
        var objectId = new GameObjectId(1);

        var result = area.AddObject(objectId, null);

        Assert.True(result);
        Assert.True(area.Contains(objectId));
        Assert.Equal(1, area.Count);
    }

    [Fact]
    public void AddObject_DuplicateObject_ReturnsFalse()
    {
        var area = new TestGameArea(new GameAreaId(1));
        var objectId = new GameObjectId(1);

        area.AddObject(objectId, null);

        var result = area.AddObject(objectId, null);

        Assert.False(result);
        Assert.Equal(1, area.Count);
    }

    [Fact]
    public void RemoveObject_RemovesObjectFromArea()
    {
        var area = new TestGameArea(new GameAreaId(1));
        var objectId = new GameObjectId(1);

        area.AddObject(objectId, null);

        var result = area.RemoveObject(objectId, null);

        Assert.True(result);
        Assert.False(area.Contains(objectId));
        Assert.Equal(0, area.Count);
    }

    [Fact]
    public void RemoveObject_ObjectNotPresent_ReturnsFalse()
    {
        var area = new TestGameArea(new GameAreaId(1));

        var result = area.RemoveObject(new GameObjectId(1), null);

        Assert.False(result);
        Assert.Equal(0, area.Count);
    }

    [Fact]
    public void Enumeration_ReturnsAllObjects()
    {
        var area = new TestGameArea(new GameAreaId(1));

        area.AddObject(new GameObjectId(1), null);
        area.AddObject(new GameObjectId(2), null);
        area.AddObject(new GameObjectId(3), null);

        var objects = area.ToArray();

        Assert.Equal(3, objects.Length);
        Assert.Contains(new GameObjectId(1), objects);
        Assert.Contains(new GameObjectId(2), objects);
        Assert.Contains(new GameObjectId(3), objects);
    }

    [Fact]
    public void AddObject_PositionNotSupported_Throws()
    {
        var area = new TestGameArea(new GameAreaId(1));

        Assert.Throws<InvalidOperationException>(() => area.AddObject(new GameObjectId(1), new PositionId(0)));

        Assert.Equal(0, area.Count);
    }
}
