using System;

namespace TableTop.Multiplayer.Synchronization;

public sealed record SnapshotRequest(
    Guid SessionId,
    Guid RoundId);
