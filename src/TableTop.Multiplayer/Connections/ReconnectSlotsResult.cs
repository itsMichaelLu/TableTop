using System;
using System.Collections.Generic;

namespace TableTop.Multiplayer.Connections;

public sealed record ReconnectSlotsResult(
    bool IsSuccess,
    Guid LobbyId,
    Guid? SessionId,
    IReadOnlyList<ReconnectablePlayerSlot> Slots,
    string? ErrorMessage)
{
    public static ReconnectSlotsResult Failure(Guid lobbyId, string errorMessage)
    {
        return new ReconnectSlotsResult(false, lobbyId, null, Array.Empty<ReconnectablePlayerSlot>(), errorMessage);
    }
}
