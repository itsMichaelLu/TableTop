using TableTop.Core.Identifiers;

namespace TableTop.Core.Areas;

internal readonly record struct GameAreaObjectState(GameObjectId ObjectId, PositionId? PositionId);
