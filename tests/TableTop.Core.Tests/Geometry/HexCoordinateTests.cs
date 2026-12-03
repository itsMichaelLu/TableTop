using System;
using TableTop.Core.Geometry;
using Xunit;

namespace TableTop.Core.Tests.Geometry;

public sealed class HexCoordinateTests
{
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 2, -3)]
    [InlineData(-3, 1, 2)]
    [InlineData(-4, -2, 6)]
    public void S_ReturnsExpectedCubeCoordinate(int q, int r, int expectedS)
    {
        var coordinate = new HexCoordinate(q, r);

        Assert.Equal(expectedS, coordinate.S);
        Assert.Equal(0, coordinate.Q + coordinate.R + coordinate.S);
    }

    [Theory]
    [InlineData(HexDirection.East, 1, 0)]
    [InlineData(HexDirection.SouthEast, 0, 1)]
    [InlineData(HexDirection.SouthWest, -1, 1)]
    [InlineData(HexDirection.West, -1, 0)]
    [InlineData(HexDirection.NorthWest, 0, -1)]
    [InlineData(HexDirection.NorthEast, 1, -1)]
    public void GetNeighbour_ReturnsExpectedCoordinate(
        HexDirection direction,
        int expectedQ,
        int expectedR)
    {
        var neighbour = HexCoordinate.Origin.GetNeighbour(direction);

        Assert.Equal(new HexCoordinate(expectedQ, expectedR), neighbour);
    }

    [Theory]
    [InlineData(HexDirection.East, HexDirection.West)]
    [InlineData(HexDirection.SouthEast, HexDirection.NorthWest)]
    [InlineData(HexDirection.SouthWest, HexDirection.NorthEast)]
    [InlineData(HexDirection.West, HexDirection.East)]
    [InlineData(HexDirection.NorthWest, HexDirection.SouthEast)]
    [InlineData(HexDirection.NorthEast, HexDirection.SouthWest)]
    public void GetOppositeDirection_ReturnsExpectedDirection(
        HexDirection direction,
        HexDirection expected)
    {
        Assert.Equal(expected, HexCoordinate.GetOppositeDirection(direction));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0, 1)]
    [InlineData(0, 1, 1)]
    [InlineData(-1, 1, 1)]
    [InlineData(2, 0, 2)]
    [InlineData(2, 2, 4)]
    [InlineData(-3, 2, 3)]
    [InlineData(-4, -3, 7)]
    public void DistanceTo_ReturnsExpectedDistance(int q, int r, int expected)
    {
        var origin = HexCoordinate.Origin;
        var target = new HexCoordinate(q, r);

        Assert.Equal(expected, origin.DistanceTo(target));
        Assert.Equal(expected, target.DistanceTo(origin));
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(1, 0, true)]
    [InlineData(0, 1, true)]
    [InlineData(-1, 1, true)]
    [InlineData(-1, 0, true)]
    [InlineData(0, -1, true)]
    [InlineData(1, -1, true)]
    [InlineData(1, 1, false)]
    [InlineData(2, 0, false)]
    public void IsAdjacentTo_ReturnsExpectedResult(int q, int r, bool expected)
    {
        var target = new HexCoordinate(q, r);

        Assert.Equal(expected, HexCoordinate.Origin.IsAdjacentTo(target));
    }

    [Fact]
    public void GetNeighbour_FromNonOrigin_ReturnsExpectedCoordinate()
    {
        var coordinate = new HexCoordinate(4, -2);

        Assert.Equal(
            new HexCoordinate(5, -3),
            coordinate.GetNeighbour(HexDirection.NorthEast));
    }

    [Fact]
    public void Move_ReturnsExpectedCoordinate()
    {
        var coordinate = new HexCoordinate(2, 3);

        var result = coordinate.Move(HexDirection.SouthWest, 4);

        Assert.Equal(new HexCoordinate(-2, 7), result);
    }

    [Fact]
    public void Move_ZeroDistance_ReturnsOriginalCoordinate()
    {
        var coordinate = new HexCoordinate(2, 3);

        Assert.Equal(coordinate, coordinate.Move(HexDirection.East, 0));
    }

    [Fact]
    public void Move_NegativeDistance_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => HexCoordinate.Origin.Move(HexDirection.East, -1));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(6)]
    [InlineData(100)]
    public void GetDirectionOffset_InvalidDirection_Throws(int direction)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => HexCoordinate.GetDirectionOffset((HexDirection)direction));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(6)]
    public void GetOppositeDirection_InvalidDirection_Throws(int direction)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => HexCoordinate.GetOppositeDirection((HexDirection)direction));
    }

    [Fact]
    public void Addition_ReturnsExpectedCoordinate()
    {
        var first = new HexCoordinate(2, 3);
        var second = new HexCoordinate(-1, 4);

        Assert.Equal(new HexCoordinate(1, 7), first + second);
    }

    [Fact]
    public void Subtraction_ReturnsExpectedCoordinate()
    {
        var first = new HexCoordinate(2, 3);
        var second = new HexCoordinate(-1, 4);

        Assert.Equal(new HexCoordinate(3, -1), first - second);
    }

    [Fact]
    public void Multiplication_ReturnsExpectedCoordinate()
    {
        var coordinate = new HexCoordinate(2, -3);

        Assert.Equal(new HexCoordinate(8, -12), coordinate * 4);
    }

    [Fact]
    public void EqualCoordinates_HaveEqualHashCodes()
    {
        var first = new HexCoordinate(2, -3);
        var second = new HexCoordinate(2, -3);

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void Addition_Overflow_Throws()
    {
        var coordinate = new HexCoordinate(int.MaxValue, 0);

        Assert.Throws<OverflowException>(() =>
        {
            _ = coordinate + new HexCoordinate(1, 0);
        });
    }
}
