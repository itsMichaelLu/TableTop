using System;
using TableTop.Core.Snapshots;

namespace TableTop.Multiplayer.Synchronization;

public sealed record SnapshotResponse(
    Guid SessionId,
    Guid RoundId,
    GameSnapshot Snapshot,
    long LifecycleVersion = 0);
