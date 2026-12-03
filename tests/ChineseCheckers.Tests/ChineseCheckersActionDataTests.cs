using System;
using System.Collections.Generic;
using ChineseCheckers.Actions;
using TableTop.Core.Identifiers;
using Xunit;

namespace ChineseCheckers.Tests;

public sealed class ChineseCheckersActionDataTests
{
    [Fact]
    public void MovePieceAction_CopiesPath()
    {
        var path = new List<PositionId>
        {
            new(1),
            new(3)
        };

        var action = new MovePieceAction(
            new PlayerId(1),
            new GameObjectId(1),
            path);

        path.Clear();

        Assert.Equal(2, action.Path.Count);
        Assert.Equal(new PositionId(1), action.Path[0]);
        Assert.Equal(new PositionId(3), action.Path[1]);
    }

    [Fact]
    public void MovePieceActionData_CopiesPath()
    {
        var path = new List<PositionId>
        {
            new(1),
            new(3)
        };

        var data = new MovePieceActionData(
            new PlayerId(1),
            new GameObjectId(1),
            path);

        path.Clear();

        Assert.Equal(2, data.Path.Count);
    }

    [Fact]
    public void MovePieceActionData_EquivalentPaths_AreEqual()
    {
        var first = new MovePieceActionData(
            new PlayerId(1),
            new GameObjectId(1),
            [new PositionId(1), new PositionId(3)]);

        var second = new MovePieceActionData(
            new PlayerId(1),
            new GameObjectId(1),
            [new PositionId(1), new PositionId(3)]);

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void MovePieceActionData_DifferentPathOrder_IsNotEqual()
    {
        var first = new MovePieceActionData(
            new PlayerId(1),
            new GameObjectId(1),
            [new PositionId(1), new PositionId(3)]);

        var second = new MovePieceActionData(
            new PlayerId(1),
            new GameObjectId(1),
            [new PositionId(3), new PositionId(1)]);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void MovePieceActionData_DifferentPathLengths_AreNotEqual()
    {
        var first = new MovePieceActionData(
            new PlayerId(1),
            new GameObjectId(1),
            [new PositionId(1)]);

        var second = new MovePieceActionData(
            new PlayerId(1),
            new GameObjectId(1),
            [new PositionId(1), new PositionId(3)]);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void MovePieceActionData_DifferentPieces_AreNotEqual()
    {
        var first = new MovePieceActionData(
            new PlayerId(1),
            new GameObjectId(1),
            [new PositionId(1)]);

        var second = new MovePieceActionData(
            new PlayerId(1),
            new GameObjectId(2),
            [new PositionId(1)]);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void MovePieceActionData_DifferentPlayers_AreNotEqual()
    {
        var first = new MovePieceActionData(
            new PlayerId(1),
            new GameObjectId(1),
            [new PositionId(1)]);

        var second = new MovePieceActionData(
            new PlayerId(2),
            new GameObjectId(1),
            [new PositionId(1)]);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void MovePieceActionData_NullActor_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new MovePieceActionData(
                null,
                new GameObjectId(1),
                [new PositionId(1)]));
    }

    [Fact]
    public void MovePieceAction_ToData_ReturnsExpectedData()
    {
        var action = new MovePieceAction(
            new PlayerId(1),
            new GameObjectId(2),
            [new PositionId(3), new PositionId(5)]);

        var data = Assert.IsType<MovePieceActionData>(
            action.ToData());

        Assert.Equal(MovePieceActionData.Type, data.ActionType);
        Assert.Equal(1, data.Version);
        Assert.Equal(action.ActorPlayerId, data.ActorPlayerId);
        Assert.Equal(action.PieceId, data.PieceId);
        Assert.Equal(action.Path, data.Path);
    }

    [Fact]
    public void MovePieceAction_MatchesEquivalentResolvedData()
    {
        var action = new MovePieceAction(
            new PlayerId(1),
            new GameObjectId(2),
            [new PositionId(3), new PositionId(5)]);

        var data = new MovePieceActionData(
            new PlayerId(1),
            new GameObjectId(2),
            [new PositionId(3), new PositionId(5)]);

        Assert.True(action.MatchesResolvedData(data));
    }

    [Fact]
    public void MovePieceAction_SupportsPrediction()
    {
        var action = new MovePieceAction(
            new PlayerId(1),
            new GameObjectId(1),
            [new PositionId(2)]);

        Assert.True(action.CanBeRequested);
        Assert.True(action.SupportsPrediction);
        Assert.False(action.RequiresResolution);
    }

    [Fact]
    public void PassTurnAction_ToData_ReturnsExpectedData()
    {
        var action = new PassTurnAction(new PlayerId(1));

        var data = Assert.IsType<PassTurnActionData>(
            action.ToData());

        Assert.Equal(PassTurnActionData.Type, data.ActionType);
        Assert.Equal(action.ActorPlayerId, data.ActorPlayerId);
        Assert.Equal(1, data.Version);
    }

    [Fact]
    public void PassTurnActionData_NullActor_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => new PassTurnActionData(null));
    }
}
