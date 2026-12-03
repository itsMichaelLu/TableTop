using System;
using System.Collections.Generic;
using TableTop.Core.Areas;
using TableTop.Core.Identifiers;
using TableTop.Core.Objects;
using TableTop.Core.Players;

namespace TableTop.Core.State;

public class GameState
{
    private readonly Dictionary<GameObjectId, GameObject> _gameObjects = [];
    private readonly Dictionary<GameAreaId, GameArea> _gameAreas = [];
    private readonly Dictionary<GameObjectId, GameObjectLocation> _objectLocations = [];
    private readonly Dictionary<PlayerId, Player> _players = [];

    public IEnumerable<GameObject> GameObjects => _gameObjects.Values;

    public IEnumerable<GameArea> GameAreas => _gameAreas.Values;

    public IEnumerable<Player> Players => _players.Values;
    public GameIdFactory Ids { get; } = new();


    public int PlayerCount => _players.Count;

    public int GameObjectCount => _gameObjects.Count;

    public int GameAreaCount => _gameAreas.Count;

    public int LocatedObjectCount => _objectLocations.Count;

    #region Registration

    public bool AddGameObject(GameObject gameObject)
    {
        if (gameObject is null)
            throw new ArgumentNullException(nameof(gameObject));

        if (!_gameObjects.TryAdd(gameObject.Id, gameObject))
            return false;

        Ids.Observe(gameObject.Id);

        return true;
    }

    public bool AddGameArea(GameArea gameArea)
    {
        if (gameArea is null)
            throw new ArgumentNullException(nameof(gameArea));

        if (!_gameAreas.TryAdd(gameArea.Id, gameArea))
            return false;

        Ids.Observe(gameArea.Id);

        return true;
    }

    public bool AddPlayer(Player player)
    {
        if (player is null)
            throw new ArgumentNullException(nameof(player));

        if (!_players.TryAdd(player.Id, player))
            return false;

        Ids.Observe(player.Id);

        return true;
    }

    #endregion

    #region Lookups

    public bool TryGetPlayer(PlayerId playerId, out Player? player)
    {
        return _players.TryGetValue(playerId, out player);
    }


    public bool TryGetGameObject(GameObjectId objectId, out GameObject? gameObject)
    {
        return _gameObjects.TryGetValue(objectId, out gameObject);
    }

    public bool TryGetGameArea(GameAreaId areaId, out GameArea? gameArea)
    {
        return _gameAreas.TryGetValue(areaId, out gameArea);
    }

    public bool TryGetLocation(GameObjectId objectId, out GameObjectLocation location)
    {
        return _objectLocations.TryGetValue(objectId, out location);
    }

    #endregion

    #region Object Movement and Removal

    public bool MoveObject(GameObjectId objectId, GameAreaId targetAreaId, PositionId? targetPositionId = null)
    {
        if (!_gameObjects.ContainsKey(objectId))
            throw new KeyNotFoundException($"Game object '{objectId}' is not registered.");

        if (!_gameAreas.TryGetValue(targetAreaId, out var targetArea))
            throw new KeyNotFoundException($"Game area '{targetAreaId}' is not registered.");

        var newLocation = new GameObjectLocation(targetAreaId, targetPositionId);

        // The object has not been placed in an area yet.
        if (!_objectLocations.TryGetValue(objectId, out var oldLocation))
        {
            if (!targetArea.AddObject(objectId, targetPositionId))
                throw new InvalidOperationException("The target area already contains this object.");

            _objectLocations.Add(objectId, newLocation);
            return true;
        }

        // The object is staying in the same area.
        if (oldLocation.AreaId == targetAreaId)
        {
            if (oldLocation == newLocation)
                return true;

            targetArea.ChangeObjectPosition(objectId, oldLocation.PositionId, targetPositionId);

            _objectLocations[objectId] = newLocation;
            return true;
        }

        // Add to the destination before removing from the source.
        // This ensures a failed destination placement doesn't lose the object.
        if (!targetArea.AddObject(objectId, targetPositionId))
            throw new InvalidOperationException("The target area already contains this object.");

        var sourceArea = _gameAreas[oldLocation.AreaId];

        try
        {
            if (!sourceArea.RemoveObject(objectId, oldLocation.PositionId))
            {
                throw new InvalidOperationException("The source area does not contain the object recorded at its location.");
            }
        }
        catch
        {
            targetArea.RemoveObject(objectId, targetPositionId);
            throw;
        }

        _objectLocations[objectId] = newLocation;
        return true;
    }

    public bool RemoveGameObject(GameObjectId objectId)
    {
        if (!_gameObjects.ContainsKey(objectId))
            return false;

        if (_objectLocations.TryGetValue(objectId, out var location))
        {
            var area = _gameAreas[location.AreaId];

            if (!area.RemoveObject(objectId, location.PositionId))
                throw new InvalidOperationException("The object's recorded location is inconsistent with its area.");

            _objectLocations.Remove(objectId);
        }

        _gameObjects.Remove(objectId);
        return true;
    }

    #endregion

    #region Transaction Checkpoints

    internal GameStateCheckpoint CaptureCheckpoint()
    {
        var areaContents = new Dictionary<GameAreaId, GameAreaObjectState[]>();

        foreach (var area in _gameAreas.Values)
        {
            var contents = new List<GameAreaObjectState>();

            foreach (var objectId in area)
            {
                PositionId? positionId = null;

                if (_objectLocations.TryGetValue(objectId, out var location) && location.AreaId == area.Id)
                {
                    positionId = location.PositionId;
                }

                contents.Add(new GameAreaObjectState(objectId, positionId));
            }

            areaContents.Add(area.Id, contents.ToArray());
        }

        return new GameStateCheckpoint(
            new Dictionary<GameObjectId, GameObject>(_gameObjects),
            new Dictionary<GameAreaId, GameArea>(_gameAreas),
            new Dictionary<GameObjectId, GameObjectLocation>(_objectLocations),
            new Dictionary<PlayerId, Player>(_players),
            areaContents,
            Ids.CaptureState());
    }

    internal void RestoreCheckpoint(GameStateCheckpoint checkpoint)
    {
        if (checkpoint is null)
            throw new ArgumentNullException(nameof(checkpoint));

        foreach (var area in _gameAreas.Values)
        {
            var currentContents = new List<GameAreaObjectState>();

            foreach (var objectId in area)
            {
                PositionId? positionId = null;

                if (_objectLocations.TryGetValue(objectId, out var location) && location.AreaId == area.Id)
                {
                    positionId = location.PositionId;
                }

                currentContents.Add(new GameAreaObjectState(objectId, positionId));
            }

            var targetContents = checkpoint.AreaContents.TryGetValue(area.Id, out var contents)
                    ? contents
                    : Array.Empty<GameAreaObjectState>();

            area.RestoreContents(currentContents, targetContents);
        }

        _gameObjects.Clear();

        foreach (var pair in checkpoint.GameObjects)
            _gameObjects.Add(pair.Key, pair.Value);

        _gameAreas.Clear();

        foreach (var pair in checkpoint.GameAreas)
            _gameAreas.Add(pair.Key, pair.Value);

        _objectLocations.Clear();

        foreach (var pair in checkpoint.ObjectLocations)
            _objectLocations.Add(pair.Key, pair.Value);

        _players.Clear();

        foreach (var pair in checkpoint.Players)
            _players.Add(pair.Key, pair.Value);

        Ids.RestoreState(checkpoint.IdFactoryState);
    }

    #endregion

}
