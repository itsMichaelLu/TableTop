using System;

namespace TableTop.Multiplayer.Synchronization;

public sealed record HistoryRequest(
    Guid SessionId,
    Guid RoundId,
    long AfterRevision);
