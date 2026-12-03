using TableTop.Multiplayer.Sessions;

namespace TableTop.Networking.Messages;

public sealed record GameStartedMessage(
    GameSessionState State);
