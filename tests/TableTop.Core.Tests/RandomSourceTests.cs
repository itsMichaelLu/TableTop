using System;
using TableTop.Core.Randomness;
using Xunit;

namespace TableTop.Core.Tests;

public sealed class RandomSourceTests
{
    [Fact]
    public void Next_ReturnsValueWithinRange()
    {
        var random = new SystemRandomSource();

        for (var i = 0; i < 1000; i++)
        {
            var value = random.Next(1, 7);

            Assert.InRange(value, 1, 6);
        }
    }

    [Fact]
    public void Next_SameSeed_ProducesSameSequence()
    {
        var first = new SystemRandomSource(12345);
        var second = new SystemRandomSource(12345);

        for (var i = 0; i < 100; i++)
        {
            Assert.Equal(first.Next(1, 7), second.Next(1, 7));
        }
    }

    [Fact]
    public void Next_InvalidRange_Throws()
    {
        var random = new SystemRandomSource();

        Assert.Throws<ArgumentOutOfRangeException>(() => random.Next(7, 1));
    }

    [Fact]
    public void Next_EqualBounds_ReturnsBound()
    {
        var random = new SystemRandomSource();

        Assert.Equal(5, random.Next(5, 5));
    }
}
