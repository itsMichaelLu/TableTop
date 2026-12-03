using System;
using System.Collections.Generic;
using TableTop.Core.Geometry;

namespace ChineseCheckers.Boards;

public static class ChineseCheckersBoardFactory
{
    public static ChineseCheckersBoardLayout Create(ChineseCheckersConfiguration configuration)
    {
        if (configuration is null)
            throw new ArgumentNullException(nameof(configuration));

        return Create(configuration.ArmDepth);
    }

    public static ChineseCheckersBoardLayout Create(
        int armDepth = ChineseCheckersConfiguration.DefaultArmDepth)
    {
        if (armDepth < ChineseCheckersConfiguration.MinimumArmDepth
            || armDepth > ChineseCheckersConfiguration.MaximumArmDepth)
        {
            throw new ArgumentOutOfRangeException(nameof(armDepth));
        }

        var expectedPositionCount = 6 * armDepth * (armDepth + 1) + 1;

        var coordinates = new List<HexCoordinate>(expectedPositionCount);
        var regions = new List<ChineseCheckersRegion>(expectedPositionCount);

        var maximumCoordinate = armDepth * 2;

        for (var r = -maximumCoordinate; r <= maximumCoordinate; r++)
        {
            for (var q = -maximumCoordinate; q <= maximumCoordinate; q++)
            {
                var coordinate = new HexCoordinate(q, r);

                if (!IsBoardCoordinate(coordinate, armDepth))
                    continue;

                coordinates.Add(coordinate);
                regions.Add(GetCoordinateRegion(coordinate, armDepth));
            }
        }

        if (coordinates.Count != expectedPositionCount)
            throw new InvalidOperationException("The generated board contains an unexpected number of positions.");

        var geometry = new HexBoardGeometry(coordinates);

        return new ChineseCheckersBoardLayout(
            geometry,
            armDepth,
            regions);
    }

    private static bool IsBoardCoordinate(HexCoordinate coordinate, int armDepth)
    {
        var q = Math.Abs(coordinate.Q);
        var r = Math.Abs(coordinate.R);
        var s = Math.Abs(coordinate.S);

        var maximumCoordinate = armDepth * 2;

        if (q > maximumCoordinate || r > maximumCoordinate || s > maximumCoordinate)
            return false;

        var outsideCentreCount = 0;

        if (q > armDepth)
            outsideCentreCount++;

        if (r > armDepth)
            outsideCentreCount++;

        if (s > armDepth)
            outsideCentreCount++;

        return outsideCentreCount <= 1;
    }

    private static ChineseCheckersRegion GetCoordinateRegion(HexCoordinate coordinate, int armDepth)
    {
        if (coordinate.R < -armDepth)
            return ChineseCheckersRegion.North;

        if (coordinate.Q > armDepth)
            return ChineseCheckersRegion.NorthEast;

        if (coordinate.S < -armDepth)
            return ChineseCheckersRegion.SouthEast;

        if (coordinate.R > armDepth)
            return ChineseCheckersRegion.South;

        if (coordinate.Q < -armDepth)
            return ChineseCheckersRegion.SouthWest;

        if (coordinate.S > armDepth)
            return ChineseCheckersRegion.NorthWest;

        return ChineseCheckersRegion.Centre;
    }
}
