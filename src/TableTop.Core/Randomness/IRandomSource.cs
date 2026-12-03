namespace TableTop.Core.Randomness;

public interface IRandomSource
{
    int Next(
        int minInclusive,
        int maxExclusive);
}