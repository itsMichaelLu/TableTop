using System;
using System.Collections.Generic;
using System.Text;
using TableTop.Core.Identifiers;
using TableTop.Core.Objects;

namespace TicTacToe.Objects;

public sealed class TicTacToeMark : GameObject
{
    public PlayerId OwnerPlayerId { get; }

    public MarkSymbol Symbol { get; }

    public TicTacToeMark(
        GameObjectId id,
        PlayerId ownerPlayerId,
        MarkSymbol symbol)
        : base(id)
    {
        OwnerPlayerId = ownerPlayerId;
        Symbol = symbol;
    }
}