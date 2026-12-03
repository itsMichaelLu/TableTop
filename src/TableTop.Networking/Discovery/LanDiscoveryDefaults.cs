using System;

namespace TableTop.Networking.Discovery;

public static class LanDiscoveryDefaults
{
    public const int ProtocolVersion = 1;

    public const int GamePort = 6767;

    public const int DiscoveryPort = 6768;

    public const int MaximumDatagramSizeBytes = 1200;

    public const string ProtocolIdentifier = "TableTop.LanDiscovery";

    public static readonly TimeSpan DiscoveryInterval = TimeSpan.FromSeconds(2);

    public static readonly TimeSpan LobbyExpiration = TimeSpan.FromSeconds(6);
}
