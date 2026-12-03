using TableTop.Multiplayer.Identifiers;

namespace TableTop.Networking.Messages;

public sealed record ConnectionAcceptedMessage(
    ClientId ClientId);
