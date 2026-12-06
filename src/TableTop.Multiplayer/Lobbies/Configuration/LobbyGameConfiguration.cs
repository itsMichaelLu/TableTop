using System;
using System.Text;

namespace TableTop.Multiplayer.Lobbies.Configuration;

// Host-side payload. Only the descriptor is included in public lobby state.
public sealed class LobbyGameConfiguration
{
    public const int MaximumPayloadBytes = 512 * 1024;

    public LobbyGameConfigurationDescriptor Descriptor { get; }
    public string Payload { get; }

    public LobbyGameConfiguration(LobbyGameConfigurationDescriptor descriptor, string payload)
    {
        Descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
        if (string.IsNullOrWhiteSpace(payload) || Encoding.UTF8.GetByteCount(payload) > MaximumPayloadBytes)
            throw new ArgumentException("Invalid or oversized gameplay configuration payload.", nameof(payload));

        Payload = payload;
    }
}
