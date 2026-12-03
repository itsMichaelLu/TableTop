using System;
using System.Collections.Generic;
using TableTop.Core.Geometry;
using TableTop.Core.Identifiers;
using Xunit;

namespace TableTop.Core.Tests.Geometry;

public sealed class HexBoardGeometryTests
{
    private static HexBoardGeometry CreateGeometry()
    {
        return new HexBoardGeometry(
        [
            new HexCoordinate(0, 0),
            new HexCoordinate(1, 0),
            new HexCoordinate(2, 0),
            new HexCoordinate(0, 1),
            new HexCoordinate(1, 1)
        ]);
    }

    private static HexBoardGeometry CreateSevenPositionGeometry()
    {
        return new HexBoardGeometry(
        [
            new HexCoordinate(0, 0),
            new HexCoordinate(1, 0),
            new HexCoordinate(0, 1),
            new HexCoordinate(-1, 1),
            new HexCoordinate(-1, 0),
            new HexCoordinate(0, -1),
            new HexCoordinate(1, -1)
        ]);
    }

    #region Construction

    [Fact]
    public void Constructor_NullCoordinates_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => new HexBoardGeometry(null!));
    }

    [Fact]
    public void Constructor_EmptyCoordinates_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => new HexBoardGeometry(Array.Empty<HexCoordinate>()));
    }

    [Fact]
    public void Constructor_DuplicateCoordinates_Throws()
    {
        Assert.Throws<ArgumentException>(() => new HexBoardGeometry(
        [
            new HexCoordinate(0, 0),
            new HexCoordinate(1, 0),
            new HexCoordinate(0, 0)
        ]));
    }

    [Fact]
    public void Constructor_AssignsSequentialPositionIds()
    {
        var geometry = CreateGeometry();

        Assert.Equal(5, geometry.PositionCount);

        for (var i = 0; i < geometry.PositionCount; i++)
        {
            var positionId = new PositionId(i);
            var coordinate = geometry.GetCoordinate(positionId);

            Assert.Equal(positionId, geometry.GetPositionId(coordinate));
        }
    }

    [Fact]
    public void Constructor_PreservesCoordinateOrder()
    {
        var geometry = new HexBoardGeometry(
        [
            new HexCoordinate(5, 3),
            new HexCoordinate(-2, 1),
            new HexCoordinate(0, 0)
        ]);

        Assert.Equal(new HexCoordinate(5, 3), geometry.GetCoordinate(new PositionId(0)));
        Assert.Equal(new HexCoordinate(-2, 1), geometry.GetCoordinate(new PositionId(1)));
        Assert.Equal(new HexCoordinate(0, 0), geometry.GetCoordinate(new PositionId(2)));
    }

    [Fact]
    public void Constructor_DefensivelyCopiesCoordinates()
    {
        var coordinates = new List<HexCoordinate>
        {
            new(0, 0),
            new(1, 0)
        };

        var geometry = new HexBoardGeometry(coordinates);

        coordinates[0] = new HexCoordinate(100, 100);
        coordinates.Clear();

        Assert.Equal(2, geometry.PositionCount);
        Assert.Equal(HexCoordinate.Origin, geometry.GetCoordinate(new PositionId(0)));
    }

    [Fact]
    public void Constructor_AllowsDisconnectedPositions()
    {
        var geometry = new HexBoardGeometry(
        [
            new HexCoordinate(0, 0),
            new HexCoordinate(10, 10)
        ]);

        Assert.Equal(2, geometry.PositionCount);
        Assert.Empty(geometry.GetNeighbours(new PositionId(0)));
        Assert.Empty(geometry.GetNeighbours(new PositionId(1)));
    }

    #endregion

    #region Coordinate and Position Lookups

    [Fact]
    public void GetCoordinate_ReturnsExpectedCoordinate()
    {
        var geometry = CreateGeometry();

        Assert.Equal(
            new HexCoordinate(2, 0),
            geometry.GetCoordinate(new PositionId(2)));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(5)]
    [InlineData(100)]
    public void GetCoordinate_InvalidPositionId_Throws(int position)
    {
        var geometry = CreateGeometry();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => geometry.GetCoordinate(new PositionId(position)));
    }

    [Fact]
    public void GetPositionId_ReturnsExpectedId()
    {
        var geometry = CreateGeometry();

        Assert.Equal(
            new PositionId(4),
            geometry.GetPositionId(new HexCoordinate(1, 1)));
    }

    [Fact]
    public void GetPositionId_MissingCoordinate_Throws()
    {
        var geometry = CreateGeometry();

        Assert.Throws<KeyNotFoundException>(
            () => geometry.GetPositionId(new HexCoordinate(10, 10)));
    }

    [Fact]
    public void TryGetPositionId_ExistingCoordinate_ReturnsTrue()
    {
        var geometry = CreateGeometry();

        Assert.True(geometry.TryGetPositionId(
            new HexCoordinate(1, 0),
            out var positionId));

        Assert.Equal(new PositionId(1), positionId);
    }

    [Fact]
    public void TryGetPositionId_MissingCoordinate_ReturnsFalse()
    {
        var geometry = CreateGeometry();

        Assert.False(geometry.TryGetPositionId(
            new HexCoordinate(10, 10),
            out _));
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(1, 1, true)]
    [InlineData(2, 1, false)]
    [InlineData(-1, 0, false)]
    public void ContainsCoordinate_ReturnsExpectedResult(int q, int r, bool expected)
    {
        var geometry = CreateGeometry();

        Assert.Equal(expected, geometry.ContainsCoordinate(new HexCoordinate(q, r)));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void ContainsPosition_ReturnsExpectedResult(int position, bool expected)
    {
        var geometry = CreateGeometry();

        Assert.Equal(expected, geometry.ContainsPosition(new PositionId(position)));
    }

    #endregion

    #region Neighbour Lookups

    [Theory]
    [InlineData(HexDirection.East, 1)]
    [InlineData(HexDirection.SouthEast, 2)]
    [InlineData(HexDirection.SouthWest, 3)]
    [InlineData(HexDirection.West, 4)]
    [InlineData(HexDirection.NorthWest, 5)]
    [InlineData(HexDirection.NorthEast, 6)]
    public void TryGetNeighbour_CentrePosition_ReturnsExpectedNeighbour(
        HexDirection direction,
        int expectedId)
    {
        var geometry = CreateSevenPositionGeometry();

        Assert.True(geometry.TryGetNeighbour(
            new PositionId(0),
            direction,
            out var neighbourId));

        Assert.Equal(new PositionId(expectedId), neighbourId);
    }

    [Fact]
    public void TryGetNeighbour_MissingPosition_ReturnsFalse()
    {
        var geometry = CreateGeometry();

        Assert.False(geometry.TryGetNeighbour(
            new PositionId(0),
            HexDirection.West,
            out _));
    }

    [Fact]
    public void TryGetNeighbour_InvalidSource_Throws()
    {
        var geometry = CreateGeometry();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            geometry.TryGetNeighbour(
                new PositionId(-1),
                HexDirection.East,
                out _));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(6)]
    public void TryGetNeighbour_InvalidDirection_Throws(int direction)
    {
        var geometry = CreateGeometry();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            geometry.TryGetNeighbour(
                new PositionId(0),
                (HexDirection)direction,
                out _));
    }

    [Fact]
    public void GetNeighbours_CentrePosition_ReturnsSixNeighbours()
    {
        var geometry = CreateSevenPositionGeometry();

        PositionId[] expected =
        [
            new(1),
            new(2),
            new(3),
            new(4),
            new(5),
            new(6)
        ];

        Assert.Equal(expected, geometry.GetNeighbours(new PositionId(0)));
    }

    [Fact]
    public void GetNeighbours_BoundaryPosition_ReturnsExistingNeighboursOnly()
    {
        var geometry = CreateGeometry();

        PositionId[] expected =
        [
            new(1),
            new(3)
        ];

        Assert.Equal(expected, geometry.GetNeighbours(new PositionId(0)));
    }

    [Fact]
    public void NeighbourRelationships_AreReciprocal()
    {
        var geometry = CreateSevenPositionGeometry();

        for (var i = 0; i < geometry.PositionCount; i++)
        {
            var sourceId = new PositionId(i);

            for (var d = 0; d < HexCoordinate.DirectionCount; d++)
            {
                var direction = (HexDirection)d;

                if (!geometry.TryGetNeighbour(sourceId, direction, out var neighbourId))
                    continue;

                var opposite = HexCoordinate.GetOppositeDirection(direction);

                Assert.True(geometry.TryGetNeighbour(
                    neighbourId,
                    opposite,
                    out var returnId));

                Assert.Equal(sourceId, returnId);
            }
        }
    }

    [Fact]
    public void TryGetDirection_AdjacentPositions_ReturnsExpectedDirection()
    {
        var geometry = CreateGeometry();

        Assert.True(geometry.TryGetDirection(
            new PositionId(0),
            new PositionId(1),
            out var direction));

        Assert.Equal(HexDirection.East, direction);
    }

    [Fact]
    public void TryGetDirection_NonAdjacentPositions_ReturnsFalse()
    {
        var geometry = CreateGeometry();

        Assert.False(geometry.TryGetDirection(
            new PositionId(0),
            new PositionId(2),
            out _));
    }

    [Theory]
    [InlineData(0, 1, true)]
    [InlineData(1, 0, true)]
    [InlineData(0, 3, true)]
    [InlineData(0, 2, false)]
    [InlineData(0, 0, false)]
    public void AreAdjacent_ReturnsExpectedResult(int first, int second, bool expected)
    {
        var geometry = CreateGeometry();

        Assert.Equal(expected, geometry.AreAdjacent(
            new PositionId(first),
            new PositionId(second)));
    }

    #endregion

    #region Spatial Queries

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 1, 1)]
    [InlineData(0, 2, 2)]
    [InlineData(0, 4, 2)]
    [InlineData(1, 3, 1)]
    public void GetDistance_ReturnsExpectedDistance(int first, int second, int expected)
    {
        var geometry = CreateGeometry();

        Assert.Equal(expected, geometry.GetDistance(
            new PositionId(first),
            new PositionId(second)));
    }

    [Fact]
    public void GetDistance_DisconnectedPositions_ReturnsGeometricDistance()
    {
        var geometry = new HexBoardGeometry(
        [
            new HexCoordinate(0, 0),
            new HexCoordinate(2, 0)
        ]);

        Assert.Equal(
            2,
            geometry.GetDistance(new PositionId(0), new PositionId(1)));
    }

    [Fact]
    public void TryTraverse_ValidPath_ReturnsDestination()
    {
        var geometry = CreateGeometry();

        Assert.True(geometry.TryTraverse(
            new PositionId(0),
            HexDirection.East,
            2,
            out var destinationId));

        Assert.Equal(new PositionId(2), destinationId);
    }

    [Fact]
    public void TryTraverse_ReversePath_ReturnsDestination()
    {
        var geometry = CreateGeometry();

        Assert.True(geometry.TryTraverse(
            new PositionId(2),
            HexDirection.West,
            2,
            out var destinationId));

        Assert.Equal(new PositionId(0), destinationId);
    }

    [Fact]
    public void TryTraverse_MissingDestination_ReturnsFalse()
    {
        var geometry = CreateGeometry();

        Assert.False(geometry.TryTraverse(
            new PositionId(0),
            HexDirection.East,
            3,
            out _));
    }

    [Fact]
    public void TryTraverse_MissingIntermediatePosition_ReturnsFalse()
    {
        var geometry = new HexBoardGeometry(
        [
            new HexCoordinate(0, 0),
            new HexCoordinate(2, 0)
        ]);

        Assert.False(geometry.TryTraverse(
            new PositionId(0),
            HexDirection.East,
            2,
            out _));
    }

    [Fact]
    public void TryTraverse_ZeroDistance_ReturnsSource()
    {
        var geometry = CreateGeometry();

        Assert.True(geometry.TryTraverse(
            new PositionId(1),
            HexDirection.East,
            0,
            out var destinationId));

        Assert.Equal(new PositionId(1), destinationId);
    }

    [Fact]
    public void TryTraverse_NegativeDistance_Throws()
    {
        var geometry = CreateGeometry();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            geometry.TryTraverse(
                new PositionId(0),
                HexDirection.East,
                -1,
                out _));
    }

    #endregion

    #region Board Creation

    [Fact]
    public void CreateBoard_UsesSpecifiedAreaId()
    {
        var geometry = CreateGeometry();
        var areaId = new GameAreaId(10);

        var board = geometry.CreateBoard(areaId);

        Assert.Equal(areaId, board.Id);
    }

    [Fact]
    public void CreateBoard_ContainsExpectedNumberOfPositions()
    {
        var geometry = CreateGeometry();

        var board = geometry.CreateBoard(new GameAreaId(1));

        Assert.Equal(geometry.PositionCount, board.PositionCount);
    }

    [Fact]
    public void CreateBoard_PreservesNeighbourRelationships()
    {
        var geometry = CreateSevenPositionGeometry();
        var board = geometry.CreateBoard(new GameAreaId(1));

        for (var i = 0; i < geometry.PositionCount; i++)
        {
            var positionId = new PositionId(i);
            var position = board.GetPosition(positionId);

            Assert.Equal(positionId, position.Id);
            Assert.Equal(geometry.GetNeighbours(positionId), position.Neighbours);
        }
    }

    [Fact]
    public void CreateBoard_AllPositionsAreEmpty()
    {
        var geometry = CreateGeometry();
        var board = geometry.CreateBoard(new GameAreaId(1));

        Assert.Equal(0, board.Count);

        for (var i = 0; i < board.PositionCount; i++)
        {
            Assert.Empty(board.GetPosition(new PositionId(i)).Objects);
        }
    }

    [Fact]
    public void CreateBoard_CreatesIndependentBoardInstances()
    {
        var geometry = CreateGeometry();

        var first = geometry.CreateBoard(new GameAreaId(1));
        var second = geometry.CreateBoard(new GameAreaId(2));

        Assert.NotSame(first, second);

        for (var i = 0; i < geometry.PositionCount; i++)
        {
            var positionId = new PositionId(i);

            Assert.NotSame(
                first.GetPosition(positionId),
                second.GetPosition(positionId));

            Assert.Equal(
                first.GetPosition(positionId).Neighbours,
                second.GetPosition(positionId).Neighbours);
        }
    }

    [Fact]
    public void CreateBoard_SinglePosition_HasNoNeighbours()
    {
        var geometry = new HexBoardGeometry(
        [
            HexCoordinate.Origin
        ]);

        var board = geometry.CreateBoard(new GameAreaId(1));

        Assert.Equal(1, board.PositionCount);
        Assert.Empty(board.GetPosition(new PositionId(0)).Neighbours);
    }

    #endregion
}
