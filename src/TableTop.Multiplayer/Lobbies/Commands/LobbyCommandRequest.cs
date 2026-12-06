using System;
using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Lobbies.Commands;

public sealed record LobbyCommandRequest(
    Guid LobbyId,
    LobbyCommand Command,
    PlayerSlotId? SlotId = null,
    bool? IsReady = null,
    LobbyPlayerId? TargetPlayerId = null)
{
    public Guid? ConfigurationVersion { get; init; }
    public string? SelectionKey { get; init; }
}
