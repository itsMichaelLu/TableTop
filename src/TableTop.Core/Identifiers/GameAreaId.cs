using System;
using System.Collections.Generic;
using System.Text;

namespace TableTop.Core.Identifiers;

public readonly record struct GameAreaId(int Value)
{
    public int ToInt() => Value;

    public static implicit operator int(GameAreaId id) => id.Value;
}
