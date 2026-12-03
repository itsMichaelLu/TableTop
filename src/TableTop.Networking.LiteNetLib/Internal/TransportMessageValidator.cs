using System;

namespace TableTop.Networking.LiteNetLib.Internal;

internal static class TransportMessageValidator
{
    public static bool IsValidSize(int size, int maximumSize) => size > 0 && size <= maximumSize;

    public static void ValidateOutgoing(ReadOnlyMemory<byte> message, int maximumSize)
    {
        if (message.IsEmpty)
            throw new ArgumentException("The message cannot be empty.", nameof(message));

        if (message.Length > maximumSize)
            throw new ArgumentException("The message exceeds the maximum size.", nameof(message));
    }
}
