using TableTop.Core.Identifiers;
using TableTop.Core.Objects;

namespace ChineseCheckers.Objects;

public sealed class ChineseCheckersPiece : GameObject
{
    public PlayerId OwnerPlayerId { get; }

    public ChineseCheckersPiece(GameObjectId id, PlayerId ownerPlayerId)
        : base(id)
    {
        OwnerPlayerId = ownerPlayerId;
    }
}
