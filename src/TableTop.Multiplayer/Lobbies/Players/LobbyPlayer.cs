using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Lobbies.Players;

public sealed class LobbyPlayer
{
    public LobbyPlayerId Id { get; }

    public string DisplayName { get; }

    public bool IsHost { get; }

    public ClientId? ClientId { get; internal set; }

    public LobbyPlayerStatus Status { get; internal set; }

    public bool IsReady { get; internal set; }

    public System.Guid? ConfirmedConfigurationVersion { get; internal set; }

    public string? SelectionKey { get; internal set; }

    public PlayerSlotId? AssignedSlotId { get; internal set; }

    internal LobbyPlayer(LobbyPlayerId id, string displayName, bool isHost, ClientId clientId)
    {
        Id = id;
        DisplayName = displayName;
        IsHost = isHost;
        ClientId = clientId;
        Status = LobbyPlayerStatus.Connected;
        IsReady = false;
    }
}
