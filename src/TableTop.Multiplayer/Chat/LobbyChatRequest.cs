using System;

namespace TableTop.Multiplayer.Chat;

public sealed record LobbyChatRequest(
    Guid LobbyId,
    string Text);
