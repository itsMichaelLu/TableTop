using System;
using System.Collections.Generic;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;

namespace ChineseCheckers.Actions;

public sealed class MovePieceAction : GameAction
{
    public GameObjectId PieceId { get; }

    public IReadOnlyList<PositionId> Path { get; }

    public MovePieceAction(
        PlayerId actorPlayerId,
        GameObjectId pieceId,
        IReadOnlyList<PositionId> path)
        : base(actorPlayerId)
    {
        if (path is null)
            throw new ArgumentNullException(nameof(path));

        PieceId = pieceId;
        Path = new List<PositionId>(path).AsReadOnly();
    }

    public override GameActionData ToData()
    {
        return new MovePieceActionData(
            ActorPlayerId,
            PieceId,
            Path);
    }
}
