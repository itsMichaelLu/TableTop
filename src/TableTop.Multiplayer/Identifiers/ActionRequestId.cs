using System;

namespace TableTop.Multiplayer.Identifiers;

public readonly record struct ActionRequestId(Guid Value)
{
    public static ActionRequestId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("N");
}
