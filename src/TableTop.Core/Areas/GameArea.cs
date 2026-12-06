using System;
using System.Collections;
using System.Collections.Generic;
using TableTop.Core.Identifiers;

namespace TableTop.Core.Areas;

public abstract class GameArea : IEnumerable<GameObjectId>
{
    private readonly HashSet<GameObjectId> _objects = [];

    public GameAreaId Id { get; }

    public int Count => _objects.Count;

    protected GameArea(GameAreaId id)
    {
        Id = id;
    }

    public bool Contains(GameObjectId objectId)
    {
        return _objects.Contains(objectId);
    }

    internal bool AddObject(GameObjectId objectId, PositionId? positionId)
    {
        if (_objects.Contains(objectId))
            return false;

        OnObjectAdded(objectId, positionId);

        _objects.Add(objectId);

        return true;
    }

    internal bool RemoveObject(GameObjectId objectId, PositionId? positionId)
    {
        if (!_objects.Contains(objectId))
            return false;

        OnObjectRemoved(objectId, positionId);

        _objects.Remove(objectId);

        return true;
    }


    internal void ChangeObjectPosition(
        GameObjectId objectId,
        PositionId? oldPositionId,
        PositionId? newPositionId)
    {
        if (!_objects.Contains(objectId))
            throw new InvalidOperationException("The object does not belong to this area.");

        if (oldPositionId == newPositionId)
            return;

        ValidateObjectPosition(newPositionId);

        OnObjectRemoved(objectId, oldPositionId);

        try
        {
            OnObjectAdded(objectId, newPositionId);
        }
        catch
        {
            OnObjectAdded(objectId, oldPositionId);
            throw;
        }
    }

    protected virtual void OnObjectAdded(GameObjectId objectId, PositionId? positionId)
    {
        ValidateObjectPosition(positionId);
    }

    protected virtual void OnObjectRemoved(GameObjectId objectId, PositionId? positionId)
    {
        ValidateObjectPosition(positionId);
    }

    protected virtual void ValidateObjectPosition(PositionId? positionId)
    {
        if (positionId.HasValue)
            throw new InvalidOperationException("This area does not support positions.");
    }


    internal virtual GameAreaObjectState[] CaptureContents(
    Func<GameObjectId, PositionId?> getPositionId)
    {
        var contents = new GameAreaObjectState[_objects.Count];
        var index = 0;

        foreach (var objectId in _objects)
        {
            contents[index++] = new GameAreaObjectState(
                objectId,
                getPositionId(objectId));
        }

        return contents;
    }

    internal void RestoreContents(IReadOnlyList<GameAreaObjectState> currentContents, IReadOnlyList<GameAreaObjectState> targetContents)
    {
        foreach (var item in currentContents)
        {
            if (_objects.Contains(item.ObjectId))
                OnObjectRemoved(item.ObjectId, item.PositionId);
        }

        _objects.Clear();

        foreach (var item in targetContents)
        {
            if (_objects.Contains(item.ObjectId))
                throw new InvalidOperationException("The restored area contains duplicate objects.");

            OnObjectAdded(item.ObjectId, item.PositionId);
            _objects.Add(item.ObjectId);
        }
    }
    public IEnumerator<GameObjectId> GetEnumerator()
    {
        return _objects.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
