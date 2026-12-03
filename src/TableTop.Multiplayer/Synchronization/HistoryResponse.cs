using System;
using System.Collections.Generic;
using TableTop.Multiplayer.Actions;

namespace TableTop.Multiplayer.Synchronization;

public sealed record HistoryResponse
{
    public Guid SessionId { get; }

    public Guid RoundId { get; }

    public long CurrentRevision { get; }

    public long LifecycleVersion { get; }

    public IReadOnlyList<CommittedAction> Actions { get; }

    public bool RequiresSnapshot { get; }

    public HistoryResponse(
        Guid sessionId,
        Guid roundId,
        long currentRevision,
        IReadOnlyList<CommittedAction> actions,
        bool requiresSnapshot = false,
        long lifecycleVersion = 0)
    {
        if (actions is null)
            throw new ArgumentNullException(nameof(actions));

        if (currentRevision < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(currentRevision));
        }

        if (lifecycleVersion < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lifecycleVersion));
        }

        SessionId = sessionId;
        RoundId = roundId;
        CurrentRevision = currentRevision;
        LifecycleVersion = lifecycleVersion;
        RequiresSnapshot = requiresSnapshot;

        Actions = new List<CommittedAction>(actions).AsReadOnly();
    }
}
