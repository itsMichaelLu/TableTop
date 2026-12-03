using System;

namespace TableTop.Core.Geometry;

/// <summary>
/// Represents a position in an axial hexagonal coordinate system.
/// </summary>
public readonly record struct HexCoordinate(int Q, int R)
{
    public const int DirectionCount = 6;

    public int S => checked(-((long)Q + R)) is var s
        ? checked((int)s)
        : 0;

    private static readonly HexCoordinate[] DirectionOffsets =
    [
        new(1, 0),
        new(0, 1),
        new(-1, 1),
        new(-1, 0),
        new(0, -1),
        new(1, -1)
    ];

    public static HexCoordinate Origin => new(0, 0);

    public static HexCoordinate GetDirectionOffset(HexDirection direction)
    {
        ValidateDirection(direction);

        return DirectionOffsets[(int)direction];
    }

    public static HexDirection GetOppositeDirection(HexDirection direction)
    {
        ValidateDirection(direction);

        return (HexDirection)(((int)direction + 3) % DirectionCount);
    }

    public HexCoordinate GetNeighbour(HexDirection direction)
    {
        return this + GetDirectionOffset(direction);
    }

    public HexCoordinate Move(HexDirection direction, int distance)
    {
        if (distance < 0)
            throw new ArgumentOutOfRangeException(nameof(distance));

        return this + GetDirectionOffset(direction) * distance;
    }

    public int DistanceTo(HexCoordinate other)
    {
        var dq = (long)other.Q - Q;
        var dr = (long)other.R - R;
        var ds = -dq - dr;

        return checked((int)Math.Max(
            Math.Abs(dq),
            Math.Max(Math.Abs(dr), Math.Abs(ds))));
    }

    public bool IsAdjacentTo(HexCoordinate other)
    {
        var dq = (long)other.Q - Q;
        var dr = (long)other.R - R;
        var ds = -dq - dr;

        return Math.Max(
            Math.Abs(dq),
            Math.Max(Math.Abs(dr), Math.Abs(ds))) == 1;
    }

    public static HexCoordinate operator +(HexCoordinate left, HexCoordinate right)
    {
        return new HexCoordinate(
            checked(left.Q + right.Q),
            checked(left.R + right.R));
    }

    public static HexCoordinate operator -(HexCoordinate left, HexCoordinate right)
    {
        return new HexCoordinate(
            checked(left.Q - right.Q),
            checked(left.R - right.R));
    }

    public static HexCoordinate operator *(HexCoordinate coordinate, int multiplier)
    {
        return new HexCoordinate(
            checked(coordinate.Q * multiplier),
            checked(coordinate.R * multiplier));
    }

    private static void ValidateDirection(HexDirection direction)
    {
        if ((uint)direction >= DirectionCount)
            throw new ArgumentOutOfRangeException(nameof(direction));
    }
}
