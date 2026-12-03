using System;
using global::LiteNetLib;
using TableTop.Networking.Transports;

namespace TableTop.Networking.LiteNetLib.Internal;

internal static class DeliveryModeMapper
{
    public static DeliveryMethod ToLiteNetLib(DeliveryMode mode)
    {
        return mode switch
        {
            DeliveryMode.ReliableOrdered =>
                DeliveryMethod.ReliableOrdered,

            DeliveryMode.ReliableUnordered =>
                DeliveryMethod.ReliableUnordered,

            DeliveryMode.ReliableSequenced =>
                DeliveryMethod.ReliableSequenced,

            DeliveryMode.Unreliable =>
                DeliveryMethod.Unreliable,

            DeliveryMode.UnreliableSequenced =>
                DeliveryMethod.Sequenced,

            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
    }

    public static DeliveryMode FromLiteNetLib(DeliveryMethod method)
    {
        return method switch
        {
            DeliveryMethod.ReliableOrdered =>
                DeliveryMode.ReliableOrdered,

            DeliveryMethod.ReliableUnordered =>
                DeliveryMode.ReliableUnordered,

            DeliveryMethod.ReliableSequenced =>
                DeliveryMode.ReliableSequenced,

            DeliveryMethod.Unreliable =>
                DeliveryMode.Unreliable,

            DeliveryMethod.Sequenced =>
                DeliveryMode.UnreliableSequenced,

            _ => throw new ArgumentOutOfRangeException(nameof(method))
        };
    }

    public static bool IsSupported(DeliveryMode mode)
    {
        return mode is
            DeliveryMode.ReliableOrdered
            or DeliveryMode.ReliableUnordered
            or DeliveryMode.ReliableSequenced
            or DeliveryMode.Unreliable
            or DeliveryMode.UnreliableSequenced;
    }
}
