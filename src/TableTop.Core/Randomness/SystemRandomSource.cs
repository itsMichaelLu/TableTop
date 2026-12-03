using System;

namespace TableTop.Core.Randomness;

public sealed class SystemRandomSource : IRandomSource
{
    private readonly Random _random;

    public SystemRandomSource()
        : this(new Random())
    {
    }

    public SystemRandomSource(int seed)
        : this(new Random(seed))
    {
    }

    private SystemRandomSource(Random random)
    {
        _random = random;
    }

    public int Next(int minInclusive, int maxExclusive)
    {
        return _random.Next(minInclusive, maxExclusive);
    }
}
