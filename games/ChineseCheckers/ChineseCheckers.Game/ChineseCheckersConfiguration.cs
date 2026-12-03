using System;

namespace ChineseCheckers;

public sealed record ChineseCheckersConfiguration
{
    public const int MinimumPlayerCount = 2;
    public const int MaximumPlayerCount = 6;

    public const int MinimumArmDepth = 1;
    public const int MaximumArmDepth = 16;
    public const int DefaultArmDepth = 4;

    public int PlayerCount { get; }

    public int ArmDepth { get; }

    public int PiecesPerPlayer => ArmDepth * (ArmDepth + 1) / 2;

    public int BoardPositionCount => 6 * ArmDepth * (ArmDepth + 1) + 1;

    public ChineseCheckersConfiguration(
        int playerCount = 2,
        int armDepth = DefaultArmDepth)
    {
        if (playerCount < MinimumPlayerCount || playerCount > MaximumPlayerCount)
            throw new ArgumentOutOfRangeException(nameof(playerCount));

        if (armDepth < MinimumArmDepth || armDepth > MaximumArmDepth)
            throw new ArgumentOutOfRangeException(nameof(armDepth));

        PlayerCount = playerCount;
        ArmDepth = armDepth;
    }
}
