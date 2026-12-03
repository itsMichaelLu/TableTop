using System;

namespace SimpleRace;

public sealed record SimpleRaceConfiguration
{
    public const int MinimumPlayerCount = 2;
    public const int MaximumPlayerCount = 8;

    public const int BoardPositionCount = 25;
    public const int DiceSides = 6;

    public int PlayerCount { get; }

    public SimpleRaceConfiguration(int playerCount = 2)
    {
        if (playerCount is < MinimumPlayerCount
            or > MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(playerCount));
        }

        PlayerCount = playerCount;
    }
}