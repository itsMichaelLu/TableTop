using TableTop.Core.Identifiers;

namespace TableTop.Core.Actions;

public abstract class GameAction
{
    public PlayerId? ActorPlayerId { get; }

    /// <summary>
    /// Whether this action can be submitted as a player request.
    /// Resolved outcomes and internal actions may disable this.
    /// </summary>
    public virtual bool CanBeRequested => true;

    /// <summary>
    /// Whether this action requires authoritative resolution
    /// before it can be executed.
    /// </summary>
    public virtual bool RequiresResolution => false;

    /// <summary>
    /// Whether a client can execute this action speculatively.
    /// </summary>
    public virtual bool SupportsPrediction => !RequiresResolution;

    protected GameAction(PlayerId? actorPlayerId = null)
    {
        ActorPlayerId = actorPlayerId;
    }

    /// <summary>
    /// Creates an immutable representation of this action
    /// suitable for history and serialisation.
    /// </summary>
    public abstract GameActionData ToData();

    /// <summary>
    /// Determines whether the supplied committed data represents
    /// a valid outcome of this requested action.
    /// </summary>
    public virtual bool MatchesResolvedData(GameActionData resolvedData)
    {
        return Equals(ToData(), resolvedData);
    }
}
