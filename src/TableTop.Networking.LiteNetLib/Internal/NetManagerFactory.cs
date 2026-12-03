using global::LiteNetLib;
using TableTop.Networking.LiteNetLib.Configuration;

namespace TableTop.Networking.LiteNetLib.Internal;

internal static class NetManagerFactory
{
    public static NetManager Create(EventBasedNetListener listener, LiteNetLibTransportOptions options)
    {
        return new NetManager(listener)
        {
            AutoRecycle = true,
            UnsyncedEvents = false,
            DisconnectTimeout = options.DisconnectTimeoutMilliseconds,
            PingInterval = options.PingIntervalMilliseconds,
            UpdateTime = options.UpdateIntervalMilliseconds
        };
    }
}
