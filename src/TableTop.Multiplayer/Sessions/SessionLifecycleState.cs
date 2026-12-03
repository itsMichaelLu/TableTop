using System;
using TableTop.Core;
using TableTop.Core.Snapshots;

namespace TableTop.Multiplayer.Sessions;

public sealed record SessionLifecycleState(
    Guid SessionId,
    Guid RoundId,
    long LifecycleVersion,
    GameStatus Status,
    bool IsClosed,
    GameSnapshot? Snapshot);
