using System;
using System.Collections.Generic;
using System.Text;

namespace TableTop.Core.Identifiers;

public readonly record struct GameObjectId(int Value)
{
    public int ToInt() => Value;

    public static implicit operator int(GameObjectId id) => id.Value;
}
