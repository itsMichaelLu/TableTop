using System;
using System.Collections.Generic;
using System.Text;

namespace TableTop.Core.Identifiers;

public readonly record struct PositionId(int Value)
{
    public int ToInt() => Value;

    public static implicit operator int(PositionId id) => id.Value;
}

