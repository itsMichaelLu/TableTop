using System;
using Xunit;

namespace ChineseCheckers.Tests;

public sealed class ChineseCheckersConfigurationTests
{
    [Fact]
    public void Constructor_DefaultValues_AreCorrect()
    {
        var configuration = new ChineseCheckersConfiguration();

        Assert.Equal(2, configuration.PlayerCount);
        Assert.Equal(4, configuration.ArmDepth);
        Assert.Equal(10, configuration.PiecesPerPlayer);
        Assert.Equal(121, configuration.BoardPositionCount);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Constructor_ValidPlayerCount_IsAccepted(int playerCount)
    {
        var configuration = new ChineseCheckersConfiguration(playerCount);

        Assert.Equal(playerCount, configuration.PlayerCount);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(100)]
    public void Constructor_InvalidPlayerCount_Throws(int playerCount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new ChineseCheckersConfiguration(playerCount));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    public void Constructor_ValidArmDepth_IsAccepted(int armDepth)
    {
        var configuration = new ChineseCheckersConfiguration(2, armDepth);

        Assert.Equal(armDepth, configuration.ArmDepth);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(17)]
    [InlineData(100)]
    public void Constructor_InvalidArmDepth_Throws(int armDepth)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new ChineseCheckersConfiguration(2, armDepth));
    }

    [Theory]
    [InlineData(1, 1, 13)]
    [InlineData(2, 3, 37)]
    [InlineData(3, 6, 73)]
    [InlineData(4, 10, 121)]
    [InlineData(5, 15, 181)]
    [InlineData(6, 21, 253)]
    [InlineData(8, 36, 433)]
    [InlineData(16, 136, 1633)]
    public void Configuration_CalculatedValues_AreCorrect(
        int armDepth,
        int expectedPieces,
        int expectedPositions)
    {
        var configuration = new ChineseCheckersConfiguration(2, armDepth);

        Assert.Equal(expectedPieces, configuration.PiecesPerPlayer);
        Assert.Equal(expectedPositions, configuration.BoardPositionCount);
    }

    [Fact]
    public void Configuration_EquivalentValues_AreEqual()
    {
        var first = new ChineseCheckersConfiguration(4, 5);
        var second = new ChineseCheckersConfiguration(4, 5);

        Assert.Equal(first, second);
    }
}
