using System;

namespace TableTop.Multiplayer.Identifiers;

public readonly record struct LobbyPlayerId(Guid Value)
{
    public static LobbyPlayerId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("N");
}
