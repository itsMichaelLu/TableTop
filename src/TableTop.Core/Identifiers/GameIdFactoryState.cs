namespace TableTop.Core.Identifiers;

internal readonly record struct GameIdFactoryState(
    int NextGameObjectId,
    int NextGameAreaId,
    int NextPlayerId);