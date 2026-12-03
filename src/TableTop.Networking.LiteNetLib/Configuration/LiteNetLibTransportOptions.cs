using System;
using TableTop.Networking.Protocol;

namespace TableTop.Networking.LiteNetLib.Configuration;

public sealed record LiteNetLibTransportOptions
{
    public string ConnectionKey { get; init; }
        = "TableTop.Transport.v1";

    public int MaximumConnections { get; init; }
        = 16;

    public int DisconnectTimeoutMilliseconds { get; init; }
        = 5000;

    public int PingIntervalMilliseconds { get; init; }
        = 1000;

    public int UpdateIntervalMilliseconds { get; init; }
        = 15;

    public int MaximumMessageSizeBytes { get; init; }
        = MultiplayerProtocol.DefaultMaximumMessageSizeBytes;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ConnectionKey))
        {
            throw new ArgumentException("A connection key is required.", nameof(ConnectionKey));
        }

        if (MaximumConnections < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(MaximumConnections));
        }

        if (DisconnectTimeoutMilliseconds < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(DisconnectTimeoutMilliseconds));
        }

        if (PingIntervalMilliseconds < 1
            || PingIntervalMilliseconds
                >= DisconnectTimeoutMilliseconds)
        {
            throw new ArgumentOutOfRangeException(nameof(PingIntervalMilliseconds));
        }

        if (UpdateIntervalMilliseconds < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(UpdateIntervalMilliseconds));
        }

        if (MaximumMessageSizeBytes < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(MaximumMessageSizeBytes));
        }
    }
}
