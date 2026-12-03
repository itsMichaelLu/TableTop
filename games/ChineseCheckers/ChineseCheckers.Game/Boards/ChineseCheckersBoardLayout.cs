using System;
using System.Collections.Generic;
using TableTop.Core.Areas;
using TableTop.Core.Geometry;
using TableTop.Core.Identifiers;

namespace ChineseCheckers.Boards;

public sealed class ChineseCheckersBoardLayout
{
    public const int StartingRegionCount = 6;

    private readonly ChineseCheckersRegion[] _positionRegions;

    private readonly IReadOnlyList<PositionId>[] _regionPositions;

    public HexBoardGeometry Geometry { get; }

    public int ArmDepth { get; }

    public int PositionCount => Geometry.PositionCount;

    public int PositionsPerStartingRegion => ArmDepth * (ArmDepth + 1) / 2;

    internal ChineseCheckersBoardLayout(
        HexBoardGeometry geometry,
        int armDepth,
        IReadOnlyList<ChineseCheckersRegion> positionRegions)
    {
        Geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));

        if (positionRegions is null)
            throw new ArgumentNullException(nameof(positionRegions));

        if (positionRegions.Count != geometry.PositionCount)
            throw new ArgumentException("Region count must match the geometry's position count.", nameof(positionRegions));

        ArmDepth = armDepth;

        _positionRegions = new ChineseCheckersRegion[positionRegions.Count];

        var regionLists = new List<PositionId>[StartingRegionCount + 1];

        for (var i = 0; i < regionLists.Length; i++)
        {
            regionLists[i] = [];
        }

        for (var i = 0; i < positionRegions.Count; i++)
        {
            var region = positionRegions[i];

            _positionRegions[i] = region;

            regionLists[GetRegionIndex(region)].Add(new PositionId(i));
        }

        _regionPositions = new IReadOnlyList<PositionId>[regionLists.Length];

        for (var i = 0; i < regionLists.Length; i++)
        {
            _regionPositions[i] = regionLists[i].AsReadOnly();
        }
    }

    public ChineseCheckersRegion GetRegion(PositionId positionId)
    {
        if (!Geometry.ContainsPosition(positionId))
            throw new ArgumentOutOfRangeException(nameof(positionId));

        return _positionRegions[positionId.ToInt()];
    }

    public IReadOnlyList<PositionId> GetRegionPositions(ChineseCheckersRegion region)
    {
        return _regionPositions[GetRegionIndex(region)];
    }

    public bool IsInRegion(PositionId positionId, ChineseCheckersRegion region)
    {
        GetRegionIndex(region);

        return GetRegion(positionId) == region;
    }

    public Board CreateBoard(GameAreaId areaId)
    {
        return Geometry.CreateBoard(areaId);
    }

    public static ChineseCheckersRegion GetOppositeRegion(ChineseCheckersRegion region)
    {
        ValidateStartingRegion(region);

        return (ChineseCheckersRegion)(((int)region + 3) % StartingRegionCount);
    }

    public static IReadOnlyList<ChineseCheckersRegion> GetStartingRegions(int playerCount)
    {
        ChineseCheckersRegion[] regions = playerCount switch
        {
            2 =>
            [
                ChineseCheckersRegion.North,
                ChineseCheckersRegion.South
            ],
            3 =>
            [
                ChineseCheckersRegion.North,
                ChineseCheckersRegion.SouthEast,
                ChineseCheckersRegion.SouthWest
            ],
            4 =>
            [
                ChineseCheckersRegion.North,
                ChineseCheckersRegion.NorthEast,
                ChineseCheckersRegion.South,
                ChineseCheckersRegion.SouthWest
            ],
            5 =>
            [
                ChineseCheckersRegion.North,
                ChineseCheckersRegion.NorthEast,
                ChineseCheckersRegion.SouthEast,
                ChineseCheckersRegion.South,
                ChineseCheckersRegion.SouthWest
            ],
            6 =>
            [
                ChineseCheckersRegion.North,
                ChineseCheckersRegion.NorthEast,
                ChineseCheckersRegion.SouthEast,
                ChineseCheckersRegion.South,
                ChineseCheckersRegion.SouthWest,
                ChineseCheckersRegion.NorthWest
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(playerCount))
        };

        return Array.AsReadOnly(regions);
    }

    private static int GetRegionIndex(ChineseCheckersRegion region)
    {
        var index = (int)region + 1;

        if ((uint)index > StartingRegionCount)
            throw new ArgumentOutOfRangeException(nameof(region));

        return index;
    }

    private static void ValidateStartingRegion(ChineseCheckersRegion region)
    {
        if ((uint)region >= StartingRegionCount)
            throw new ArgumentOutOfRangeException(nameof(region));
    }
}
