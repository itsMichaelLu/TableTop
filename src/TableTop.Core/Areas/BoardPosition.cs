using System.Collections.Generic;
using System.Collections.ObjectModel;
using TableTop.Core.Identifiers;

namespace TableTop.Core.Areas;

public sealed class BoardPosition
{
    private readonly List<GameObjectId> _objects = [];
    private readonly ReadOnlyCollection<PositionId> _neighbours;
    private readonly ReadOnlyCollection<GameObjectId> _objectsView;

    public PositionId Id { get; }

    public IReadOnlyList<PositionId> Neighbours => _neighbours;

    public IReadOnlyList<GameObjectId> Objects => _objectsView;

    internal BoardPosition(PositionId id, IEnumerable<PositionId> neighbours)
    {
        Id = id;
        _neighbours = new List<PositionId>(neighbours).AsReadOnly();
        _objectsView = _objects.AsReadOnly();
    }

    internal void AddObject(GameObjectId objectId)
    {
        _objects.Add(objectId);
    }

    internal bool RemoveObject(GameObjectId objectId)
    {
        return _objects.Remove(objectId);
    }
}
