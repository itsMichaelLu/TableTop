using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Actions;

public sealed record HostActionDispatch(
    ClientId RecipientClientId,
    ActionResponse Response,
    CommittedAction? Broadcast)
{
    public bool HasBroadcast => Broadcast is not null;
}
