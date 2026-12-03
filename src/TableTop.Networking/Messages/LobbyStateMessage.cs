using TableTop.Multiplayer.Lobbies;

namespace TableTop.Networking.Messages;

public sealed record LobbyStateMessage(
    LobbyState State);
