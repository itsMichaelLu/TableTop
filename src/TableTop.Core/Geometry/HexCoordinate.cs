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

    /// <summary>
    /// Rotates this coordinate clockwise around the origin.
    /// Each step represents 60 degrees.
    /// Negative steps rotate counterclockwise.
    /// </summary>
    public HexCoordinate Rotate(int steps)
    {
        var normalizedSteps = steps % DirectionCount;

        if (normalizedSteps < 0)
            normalizedSteps += DirectionCount;

        var q = (long)Q;
        var r = (long)R;

        for (var i = 0; i < normalizedSteps; i++)
        {
            (q, r) = (-r, q + r);
        }

        return new HexCoordinate(
            checked((int)q),
            checked((int)r));
    }

    /// <summary>
    /// Rotates this coordinate around the specified centre.
    /// Each step represents 60 degrees clockwise.
    /// </summary>
    public HexCoordinate RotateAround(HexCoordinate centre, int steps)
    {
        return centre + (this - centre).Rotate(steps);
    }

    /// <summary>
    /// Reflects this coordinate across the east-west axis
    /// passing through the origin.
    /// </summary>
    public HexCoordinate Reflect()
    {
        return new HexCoordinate(
            checked((int)((long)Q + R)),
            checked(-R));
    }

    /// <summary>
    /// Reflects this coordinate across an axis passing through
    /// the origin in the specified direction.
    /// </summary>
    public HexCoordinate Reflect(HexDirection axis)
    {
        ValidateDirection(axis);

        var steps = (int)axis;

        return Rotate(-steps)
            .Reflect()
            .Rotate(steps);
    }

    /// <summary>
    /// Reflects this coordinate across an axis passing through
    /// the specified centre.
    /// </summary>
    public HexCoordinate ReflectAround(
        HexCoordinate centre,
        HexDirection axis)
    {
        return centre + (this - centre).Reflect(axis);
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
