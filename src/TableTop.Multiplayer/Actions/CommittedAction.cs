using System;
using TableTop.Core.Actions;
using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Actions;

public sealed record CommittedAction(
    Guid SessionId,
    Guid RoundId,
    LobbyPlayerId OriginPlayerId,
    ActionRequestId RequestId,
    GameActionHistoryEntry Entry)
{
    public long Revision => Entry.Revision;
}
