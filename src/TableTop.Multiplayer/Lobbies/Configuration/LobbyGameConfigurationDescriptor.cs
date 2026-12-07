using System;

namespace TableTop.Multiplayer.Lobbies.Configuration;

public sealed record LobbyGameConfigurationDescriptor
{
    public Guid Version { get; }
    public string Key { get; }
    public string Fingerprint { get; }

    public LobbyGameConfigurationDescriptor(Guid version, string key, string fingerprint)
    {
        if (version == Guid.Empty)
            throw new ArgumentException("A configuration version is required.", nameof(version));
        if (string.IsNullOrWhiteSpace(key) || key.Length > 256)
            throw new ArgumentException("Invalid configuration key.", nameof(key));
        if (string.IsNullOrWhiteSpace(fingerprint) || fingerprint.Length > 256)
            throw new ArgumentException("Invalid configuration fingerprint.", nameof(fingerprint));

        Version = version;
        Key = key;
        Fingerprint = fingerprint;
    }
}
