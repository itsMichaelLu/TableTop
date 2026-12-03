using System;
using System.Collections.Generic;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;

namespace ChineseCheckers.Actions;

public sealed record MovePieceActionData : GameActionData
{
    public const string Type = "chinesecheckers.move-piece";

    public GameObjectId PieceId { get; }

    public IReadOnlyList<PositionId> Path { get; }

    public MovePieceActionData(
        PlayerId? actorPlayerId,
        GameObjectId pieceId,
        IReadOnlyList<PositionId> path)
        : base(Type, 1, actorPlayerId)
    {
        if (!actorPlayerId.HasValue)
            throw new ArgumentNullException(nameof(actorPlayerId));

        if (path is null)
            throw new ArgumentNullException(nameof(path));

        PieceId = pieceId;
        Path = new List<PositionId>(path).AsReadOnly();
    }

    public bool Equals(MovePieceActionData? other)
    {
        if (ReferenceEquals(this, other))
            return true;

        if (other is null
            || !base.Equals(other)
            || PieceId != other.PieceId
            || Path.Count != other.Path.Count)
        {
            return false;
        }

        for (var i = 0; i < Path.Count; i++)
        {
            if (Path[i] != other.Path[i])
                return false;
        }

        return true;
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();

        hash.Add(base.GetHashCode());
        hash.Add(PieceId);

        foreach (var positionId in Path)
            hash.Add(positionId);

        return hash.ToHashCode();
    }
}
