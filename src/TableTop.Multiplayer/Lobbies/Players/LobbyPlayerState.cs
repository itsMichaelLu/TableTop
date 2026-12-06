using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Lobbies.Players;

public sealed record LobbyPlayerState(
    LobbyPlayerId Id,
    string DisplayName,
    bool IsHost,
    LobbyPlayerStatus Status,
    bool IsReady,
    PlayerSlotId? AssignedSlotId)
{
    public System.Guid? ConfirmedConfigurationVersion { get; init; }

    public string? SelectionKey { get; init; }
}
