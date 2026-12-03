using System;
using TableTop.Core.Actions;
using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Actions;

public sealed record ActionRequest
{
    public Guid SessionId { get; }

    public Guid RoundId { get; }

    public ActionRequestId RequestId { get; }

    public long ExpectedRevision { get; }

    public long ExpectedLifecycleVersion { get; }

    public GameActionData ActionData { get; }

    public ActionRequest(
        Guid sessionId,
        Guid roundId,
        ActionRequestId requestId,
        long expectedRevision,
        GameActionData actionData,
        long expectedLifecycleVersion = 0)
    {
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("A session ID is required.", nameof(sessionId));
        }

        if (roundId == Guid.Empty)
        {
            throw new ArgumentException("A round ID is required.", nameof(roundId));
        }

        if (requestId.Value == Guid.Empty)
        {
            throw new ArgumentException("A request ID is required.", nameof(requestId));
        }

        if (expectedRevision < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(expectedRevision));
        }

        if (expectedLifecycleVersion < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(expectedLifecycleVersion));
        }

        SessionId = sessionId;
        RoundId = roundId;
        RequestId = requestId;
        ExpectedRevision = expectedRevision;
        ExpectedLifecycleVersion = expectedLifecycleVersion;

        ActionData = actionData ?? throw new ArgumentNullException(nameof(actionData));
    }
}
