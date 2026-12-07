using System.Collections.Generic;
using TableTop.Core.Areas;
using TableTop.Core.Identifiers;
using TableTop.Core.Objects;
using TableTop.Core.Players;

namespace TableTop.Core.State;

internal sealed class GameStateCheckpoint
{
    internal Dictionary<GameObjectId, GameObject> GameObjects { get; }

    internal Dictionary<GameAreaId, GameArea> GameAreas { get; }

    internal Dictionary<GameObjectId, GameObjectLocation> ObjectLocations { get; }

    internal Dictionary<PlayerId, Player> Players { get; }

    internal Dictionary<GameAreaId, GameAreaObjectState[]> AreaContents { get; }

    internal GameIdFactoryState IdFactoryState { get; }

    internal GameStateCheckpoint(
        Dictionary<GameObjectId, GameObject> gameObjects,
        Dictionary<GameAreaId, GameArea> gameAreas,
        Dictionary<GameObjectId, GameObjectLocation> objectLocations,
        Dictionary<PlayerId, Player> players,
        Dictionary<GameAreaId, GameAreaObjectState[]> areaContents,
        GameIdFactoryState idFactoryState)
    {
        GameObjects = gameObjects;
        GameAreas = gameAreas;
        ObjectLocations = objectLocations;
        Players = players;
        AreaContents = areaContents;
        IdFactoryState = idFactoryState;
    }
}
