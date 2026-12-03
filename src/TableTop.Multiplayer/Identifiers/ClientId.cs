using System;

namespace TableTop.Multiplayer.Identifiers;

public readonly record struct ClientId(Guid Value)
{
    public static ClientId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("N");
}
