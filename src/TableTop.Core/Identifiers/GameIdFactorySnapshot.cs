namespace TableTop.Core.Identifiers;

public readonly record struct GameIdFactorySnapshot(
    int NextGameObjectId,
    int NextGameAreaId,
    int NextPlayerId);
