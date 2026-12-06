using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Sessions;

namespace TableTop.Multiplayer.Actions;

public sealed record HostActionDispatch(
    ClientId RecipientClientId,
    ActionResponse Response,
    CommittedAction? Broadcast)
{
    public bool HasBroadcast => Broadcast is not null;

    public SessionLifecycleState? LifecycleState { get; init; }
}
