using System;
using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Actions;

public sealed record ActionResponse(
    Guid SessionId,
    Guid RoundId,
    ActionRequestId RequestId,
    ActionSubmissionResult Result);
