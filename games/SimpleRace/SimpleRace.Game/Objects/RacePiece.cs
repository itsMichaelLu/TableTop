using TableTop.Core.Identifiers;
using TableTop.Core.Objects;

namespace SimpleRace.Objects;

public sealed class RacePiece : GameObject
{
    public PlayerId OwnerPlayerId { get; }

    public RacePiece(
        GameObjectId id,
        PlayerId ownerPlayerId)
        : base(id)
    {
        OwnerPlayerId = ownerPlayerId;
    }
}