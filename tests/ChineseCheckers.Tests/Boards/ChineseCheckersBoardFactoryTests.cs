using System;
using System.Collections.Generic;
using System.Linq;
using ChineseCheckers.Boards;
using TableTop.Core.Geometry;
using TableTop.Core.Identifiers;
using Xunit;

namespace ChineseCheckers.Tests.Boards;

public sealed class ChineseCheckersBoardFactoryTests
{
    #region Board Generation

    [Fact]
    public void Create_DefaultBoard_Has121Positions()
    {
        var layout = ChineseCheckersBoardFactory.Create();

        Assert.Equal(4, layout.ArmDepth);
        Assert.Equal(121, layout.PositionCount);
        Assert.Equal(10, layout.PositionsPerStartingRegion);
    }

    [Theory]
    [InlineData(1, 13)]
    [InlineData(2, 37)]
    [InlineData(3, 73)]
    [InlineData(4, 121)]
    [InlineData(5, 181)]
    [InlineData(6, 253)]
    [InlineData(8, 433)]
    [InlineData(16, 1633)]
    public void Create_ConfigurableDepth_HasExpectedPositionCount(
        int armDepth,
        int expectedPositionCount)
    {
        var layout = ChineseCheckersBoardFactory.Create(armDepth);

        Assert.Equal(expectedPositionCount, layout.PositionCount);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(17)]
    public void Create_InvalidArmDepth_Throws(int armDepth)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ChineseCheckersBoardFactory.Create(armDepth));
    }

    [Fact]
    public void Create_NullConfiguration_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => ChineseCheckersBoardFactory.Create(null!));
    }

    [Fact]
    public void Create_FromConfiguration_UsesConfiguredDepth()
    {
        var configuration = new ChineseCheckersConfiguration(5, 3);

        var layout = ChineseCheckersBoardFactory.Create(configuration);

        Assert.Equal(3, layout.ArmDepth);
        Assert.Equal(73, layout.PositionCount);
    }

    [Fact]
    public void Create_DifferentPlayerCounts_ProduceIdenticalGeometry()
    {
        var first = ChineseCheckersBoardFactory.Create(
            new ChineseCheckersConfiguration(2, 4));

        var second = ChineseCheckersBoardFactory.Create(
            new ChineseCheckersConfiguration(6, 4));

        Assert.Equal(first.PositionCount, second.PositionCount);

        for (var i = 0; i < first.PositionCount; i++)
        {
            var positionId = new PositionId(i);

            Assert.Equal(
                first.Geometry.GetCoordinate(positionId),
                second.Geometry.GetCoordinate(positionId));
        }
    }

    [Fact]
    public void Create_PositionIds_AreDeterministic()
    {
        var first = ChineseCheckersBoardFactory.Create();
        var second = ChineseCheckersBoardFactory.Create();

        for (var i = 0; i < first.PositionCount; i++)
        {
            var positionId = new PositionId(i);

            Assert.Equal(
                first.Geometry.GetCoordinate(positionId),
                second.Geometry.GetCoordinate(positionId));

            Assert.Equal(
                first.GetRegion(positionId),
                second.GetRegion(positionId));

            Assert.Equal(
                first.Geometry.GetNeighbours(positionId),
                second.Geometry.GetNeighbours(positionId));
        }
    }

    [Fact]
    public void Create_AllCoordinatesAreUnique()
    {
        var layout = ChineseCheckersBoardFactory.Create();
        var coordinates = new HashSet<HexCoordinate>();

        for (var i = 0; i < layout.PositionCount; i++)
        {
            Assert.True(coordinates.Add(
                layout.Geometry.GetCoordinate(new PositionId(i))));
        }

        Assert.Equal(121, coordinates.Count);
    }

    #endregion

    #region Region Generation

    [Theory]
    [InlineData(1, 7)]
    [InlineData(2, 19)]
    [InlineData(3, 37)]
    [InlineData(4, 61)]
    [InlineData(5, 91)]
    [InlineData(8, 217)]
    public void Create_CentreRegion_HasExpectedPositionCount(
        int armDepth,
        int expectedCount)
    {
        var layout = ChineseCheckersBoardFactory.Create(armDepth);

        Assert.Equal(
            expectedCount,
            layout.GetRegionPositions(ChineseCheckersRegion.Centre).Count);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 3)]
    [InlineData(3, 6)]
    [InlineData(4, 10)]
    [InlineData(5, 15)]
    [InlineData(8, 36)]
    public void Create_AllStartingRegions_HaveExpectedPositionCount(
        int armDepth,
        int expectedCount)
    {
        var layout = ChineseCheckersBoardFactory.Create(armDepth);

        for (var i = 0; i < ChineseCheckersBoardLayout.StartingRegionCount; i++)
        {
            var region = (ChineseCheckersRegion)i;

            Assert.Equal(
                expectedCount,
                layout.GetRegionPositions(region).Count);
        }
    }

    [Fact]
    public void Create_EveryPositionBelongsToExactlyOneRegion()
    {
        var layout = ChineseCheckersBoardFactory.Create();
        var visited = new HashSet<PositionId>();

        for (var i = -1; i < ChineseCheckersBoardLayout.StartingRegionCount; i++)
        {
            var region = (ChineseCheckersRegion)i;

            foreach (var positionId in layout.GetRegionPositions(region))
            {
                Assert.True(visited.Add(positionId));
                Assert.Equal(region, layout.GetRegion(positionId));
            }
        }

        Assert.Equal(layout.PositionCount, visited.Count);
    }

    [Fact]
    public void Create_OriginBelongsToCentreRegion()
    {
        var layout = ChineseCheckersBoardFactory.Create();

        var positionId = layout.Geometry.GetPositionId(HexCoordinate.Origin);

        Assert.Equal(
            ChineseCheckersRegion.Centre,
            layout.GetRegion(positionId));
    }

    [Theory]
    [InlineData(4, -8, ChineseCheckersRegion.North)]
    [InlineData(8, -4, ChineseCheckersRegion.NorthEast)]
    [InlineData(4, 4, ChineseCheckersRegion.SouthEast)]
    [InlineData(-4, 8, ChineseCheckersRegion.South)]
    [InlineData(-8, 4, ChineseCheckersRegion.SouthWest)]
    [InlineData(-4, -4, ChineseCheckersRegion.NorthWest)]
    public void Create_StarTips_BelongToExpectedRegions(
        int q,
        int r,
        ChineseCheckersRegion expectedRegion)
    {
        var layout = ChineseCheckersBoardFactory.Create();

        var positionId = layout.Geometry.GetPositionId(
            new HexCoordinate(q, r));

        Assert.Equal(expectedRegion, layout.GetRegion(positionId));
    }

    [Fact]
    public void GetRegion_InvalidPositionId_Throws()
    {
        var layout = ChineseCheckersBoardFactory.Create();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => layout.GetRegion(new PositionId(-1)));
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(6)]
    [InlineData(100)]
    public void GetRegionPositions_InvalidRegion_Throws(int region)
    {
        var layout = ChineseCheckersBoardFactory.Create();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => layout.GetRegionPositions((ChineseCheckersRegion)region));
    }

    [Fact]
    public void IsInRegion_ReturnsExpectedResult()
    {
        var layout = ChineseCheckersBoardFactory.Create();

        var positionId = layout.Geometry.GetPositionId(
            new HexCoordinate(4, -8));

        Assert.True(layout.IsInRegion(positionId, ChineseCheckersRegion.North));
        Assert.False(layout.IsInRegion(positionId, ChineseCheckersRegion.South));
        Assert.False(layout.IsInRegion(positionId, ChineseCheckersRegion.Centre));
    }

    #endregion

    #region Opposite Regions and Symmetry

    [Theory]
    [InlineData(ChineseCheckersRegion.North, ChineseCheckersRegion.South)]
    [InlineData(ChineseCheckersRegion.NorthEast, ChineseCheckersRegion.SouthWest)]
    [InlineData(ChineseCheckersRegion.SouthEast, ChineseCheckersRegion.NorthWest)]
    [InlineData(ChineseCheckersRegion.South, ChineseCheckersRegion.North)]
    [InlineData(ChineseCheckersRegion.SouthWest, ChineseCheckersRegion.NorthEast)]
    [InlineData(ChineseCheckersRegion.NorthWest, ChineseCheckersRegion.SouthEast)]
    public void GetOppositeRegion_ReturnsExpectedRegion(
        ChineseCheckersRegion region,
        ChineseCheckersRegion expected)
    {
        Assert.Equal(
            expected,
            ChineseCheckersBoardLayout.GetOppositeRegion(region));
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(-1)]
    [InlineData(6)]
    public void GetOppositeRegion_InvalidStartingRegion_Throws(int region)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ChineseCheckersBoardLayout.GetOppositeRegion(
                (ChineseCheckersRegion)region));
    }

    [Fact]
    public void Create_AllPositionsHaveOppositeCoordinates()
    {
        var layout = ChineseCheckersBoardFactory.Create();

        for (var i = 0; i < layout.PositionCount; i++)
        {
            var positionId = new PositionId(i);
            var coordinate = layout.Geometry.GetCoordinate(positionId);

            Assert.True(layout.Geometry.ContainsCoordinate(
                new HexCoordinate(-coordinate.Q, -coordinate.R)));
        }
    }

    [Fact]
    public void Create_OppositeCoordinatesBelongToOppositeRegions()
    {
        var layout = ChineseCheckersBoardFactory.Create();

        for (var i = 0; i < layout.PositionCount; i++)
        {
            var positionId = new PositionId(i);
            var coordinate = layout.Geometry.GetCoordinate(positionId);
            var region = layout.GetRegion(positionId);

            var oppositeId = layout.Geometry.GetPositionId(
                new HexCoordinate(-coordinate.Q, -coordinate.R));

            var expectedRegion = region == ChineseCheckersRegion.Centre
                ? ChineseCheckersRegion.Centre
                : ChineseCheckersBoardLayout.GetOppositeRegion(region);

            Assert.Equal(expectedRegion, layout.GetRegion(oppositeId));
        }
    }

    #endregion

    #region Starting Region Assignments

    [Theory]
    [InlineData(2, new int[] { 0, 3 })]
    [InlineData(3, new int[] { 0, 2, 4 })]
    [InlineData(4, new int[] { 0, 1, 3, 4 })]
    [InlineData(5, new int[] { 0, 1, 2, 3, 4 })]
    [InlineData(6, new int[] { 0, 1, 2, 3, 4, 5 })]
    public void GetStartingRegions_ReturnsExpectedRegions(
        int playerCount,
        int[] expectedRegions)
    {
        var regions = ChineseCheckersBoardLayout.GetStartingRegions(playerCount);

        Assert.Equal(expectedRegions, regions.Select(region => (int)region));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void GetStartingRegions_AllRegionsAreUnique(int playerCount)
    {
        var regions = ChineseCheckersBoardLayout.GetStartingRegions(playerCount);

        Assert.Equal(playerCount, regions.Count);
        Assert.Equal(playerCount, regions.Distinct().Count());
        Assert.DoesNotContain(ChineseCheckersRegion.Centre, regions);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void GetStartingRegions_AllDestinationRegionsAreUnique(int playerCount)
    {
        var regions = ChineseCheckersBoardLayout.GetStartingRegions(playerCount);

        var destinations = regions
            .Select(ChineseCheckersBoardLayout.GetOppositeRegion)
            .ToArray();

        Assert.Equal(playerCount, destinations.Distinct().Count());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(7)]
    public void GetStartingRegions_InvalidPlayerCount_Throws(int playerCount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ChineseCheckersBoardLayout.GetStartingRegions(playerCount));
    }

    #endregion

    #region Connectivity

    [Fact]
    public void Create_OriginHasSixNeighbours()
    {
        var layout = ChineseCheckersBoardFactory.Create();

        var originId = layout.Geometry.GetPositionId(HexCoordinate.Origin);

        Assert.Equal(6, layout.Geometry.GetNeighbours(originId).Count);
    }

    [Fact]
    public void Create_StarTipsHaveTwoNeighbours()
    {
        var layout = ChineseCheckersBoardFactory.Create();

        HexCoordinate[] tips =
        [
            new(4, -8),
            new(8, -4),
            new(4, 4),
            new(-4, 8),
            new(-8, 4),
            new(-4, -4)
        ];

        foreach (var tip in tips)
        {
            var positionId = layout.Geometry.GetPositionId(tip);

            Assert.Equal(2, layout.Geometry.GetNeighbours(positionId).Count);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    public void Create_AllPositionsAreConnected(int armDepth)
    {
        var layout = ChineseCheckersBoardFactory.Create(armDepth);
        var geometry = layout.Geometry;

        var visited = new HashSet<PositionId>();
        var pending = new Queue<PositionId>();

        var originId = geometry.GetPositionId(HexCoordinate.Origin);

        visited.Add(originId);
        pending.Enqueue(originId);

        while (pending.Count > 0)
        {
            var positionId = pending.Dequeue();

            foreach (var neighbourId in geometry.GetNeighbours(positionId))
            {
                if (visited.Add(neighbourId))
                    pending.Enqueue(neighbourId);
            }
        }

        Assert.Equal(layout.PositionCount, visited.Count);
    }

    [Fact]
    public void Create_AllNeighbourRelationshipsAreReciprocal()
    {
        var layout = ChineseCheckersBoardFactory.Create();
        var geometry = layout.Geometry;

        for (var i = 0; i < layout.PositionCount; i++)
        {
            var positionId = new PositionId(i);

            foreach (var neighbourId in geometry.GetNeighbours(positionId))
            {
                Assert.Contains(
                    positionId,
                    geometry.GetNeighbours(neighbourId));
            }
        }
    }

    #endregion

    #region Core Board Integration

    [Fact]
    public void CreateBoard_ReturnsExpectedBoard()
    {
        var layout = ChineseCheckersBoardFactory.Create();
        var areaId = new GameAreaId(1);

        var board = layout.CreateBoard(areaId);

        Assert.Equal(areaId, board.Id);
        Assert.Equal(121, board.PositionCount);
        Assert.Equal(0, board.Count);
    }

    [Fact]
    public void CreateBoard_AllPositionsMatchGeometry()
    {
        var layout = ChineseCheckersBoardFactory.Create();

        var board = layout.CreateBoard(new GameAreaId(1));

        for (var i = 0; i < layout.PositionCount; i++)
        {
            var positionId = new PositionId(i);
            var position = board.GetPosition(positionId);

            Assert.Equal(positionId, position.Id);

            Assert.Equal(
                layout.Geometry.GetNeighbours(positionId),
                position.Neighbours);

            Assert.Empty(position.Objects);
        }
    }

    [Fact]
    public void CreateBoard_CreatesIndependentInstances()
    {
        var layout = ChineseCheckersBoardFactory.Create();

        var first = layout.CreateBoard(new GameAreaId(1));
        var second = layout.CreateBoard(new GameAreaId(2));

        Assert.NotSame(first, second);

        for (var i = 0; i < layout.PositionCount; i++)
        {
            var positionId = new PositionId(i);

            Assert.NotSame(
                first.GetPosition(positionId),
                second.GetPosition(positionId));
        }
    }

    #endregion
}
