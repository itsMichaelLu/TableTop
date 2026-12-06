using System;
using TableTop.Core.Geometry;
using Xunit;

namespace TableTop.Core.Tests;

public sealed class HexCoordinateTransformationTests
{
    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(1, 0, 1)]
    [InlineData(2, -1, 1)]
    [InlineData(3, -1, 0)]
    [InlineData(4, 0, -1)]
    [InlineData(5, 1, -1)]
    [InlineData(6, 1, 0)]
    [InlineData(-1, 1, -1)]
    [InlineData(-6, 1, 0)]
    [InlineData(13, 0, 1)]
    public void Rotate_ReturnsExpectedCoordinate(
        int steps,
        int expectedQ,
        int expectedR)
    {
        var coordinate = new HexCoordinate(1, 0);

        Assert.Equal(
            new HexCoordinate(expectedQ, expectedR),
            coordinate.Rotate(steps));
    }

    [Theory]
    [InlineData(1, 2, 3, -2)]
    [InlineData(0, 1, 1, -1)]
    [InlineData(-2, 1, -1, -1)]
    [InlineData(0, 0, 0, 0)]
    [InlineData(3, 0, 3, 0)]
    public void Reflect_ReturnsExpectedCoordinate(
        int q,
        int r,
        int expectedQ,
        int expectedR)
    {
        var coordinate = new HexCoordinate(q, r);

        Assert.Equal(
            new HexCoordinate(expectedQ, expectedR),
            coordinate.Reflect());
    }

    [Fact]
    public void Rotate_FullRotation_ReturnsOriginalCoordinate()
    {
        var coordinate = new HexCoordinate(3, -5);

        Assert.Equal(coordinate, coordinate.Rotate(6));
    }

    [Fact]
    public void Reflect_Twice_ReturnsOriginalCoordinate()
    {
        var coordinate = new HexCoordinate(3, -5);

        Assert.Equal(
            coordinate,
            coordinate.Reflect().Reflect());
    }

    [Theory]
    [InlineData(HexDirection.East)]
    [InlineData(HexDirection.SouthEast)]
    [InlineData(HexDirection.SouthWest)]
    [InlineData(HexDirection.West)]
    [InlineData(HexDirection.NorthWest)]
    [InlineData(HexDirection.NorthEast)]
    public void Reflect_AcrossDirection_PreservesAxis(
        HexDirection direction)
    {
        var coordinate =
            HexCoordinate.GetDirectionOffset(direction) * 3;

        Assert.Equal(
            coordinate,
            coordinate.Reflect(direction));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Rotate_PreservesDistance(int steps)
    {
        var first = new HexCoordinate(3, -2);
        var second = new HexCoordinate(-1, 4);

        Assert.Equal(
            first.DistanceTo(second),
            first.Rotate(steps).DistanceTo(second.Rotate(steps)));
    }

    [Fact]
    public void Reflect_PreservesDistance()
    {
        var first = new HexCoordinate(3, -2);
        var second = new HexCoordinate(-1, 4);

        Assert.Equal(
            first.DistanceTo(second),
            first.Reflect().DistanceTo(second.Reflect()));
    }

    [Fact]
    public void RotateAround_PreservesCentre()
    {
        var centre = new HexCoordinate(4, 5);
        var coordinate = new HexCoordinate(5, 5);

        Assert.Equal(
            new HexCoordinate(4, 6),
            coordinate.RotateAround(centre, 1));
    }

    [Fact]
    public void ReflectAround_ReturnsExpectedCoordinate()
    {
        var centre = new HexCoordinate(4, 5);
        var coordinate = new HexCoordinate(4, 6);

        Assert.Equal(
            new HexCoordinate(5, 4),
            coordinate.ReflectAround(
                centre,
                HexDirection.East));
    }

    [Fact]
    public void Reflect_InvalidDirection_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            HexCoordinate.Origin.Reflect((HexDirection)6));
    }
}
