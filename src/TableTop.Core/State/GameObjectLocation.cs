using TableTop.Core.Identifiers;

namespace TableTop.Core.State;

public readonly record struct GameObjectLocation(GameAreaId AreaId, PositionId? PositionId = null);
