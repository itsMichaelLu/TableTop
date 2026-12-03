using System;
using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Chat;

public sealed record LobbyChatMessage(
    Guid LobbyId,
    long Sequence,
    LobbyPlayerId SenderPlayerId,
    string SenderDisplayName,
    string Text,
    DateTimeOffset SentAtUtc);
