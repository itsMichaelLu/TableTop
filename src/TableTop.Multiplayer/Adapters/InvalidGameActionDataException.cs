using System;

namespace TableTop.Multiplayer.Adapters;

public sealed class InvalidGameActionDataException : Exception
{
    public InvalidGameActionDataException(string message)
        : base(message)
    {
    }

    public InvalidGameActionDataException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
