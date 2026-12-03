using System;

namespace TableTop.Multiplayer.Sessions;

public sealed record SessionLifecycleRequest(
    Guid SessionId,
    Guid RoundId,
    long ExpectedLifecycleVersion,
    SessionLifecycleCommand Command);
