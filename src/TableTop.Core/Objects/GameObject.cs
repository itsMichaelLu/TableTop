
using TableTop.Core.Identifiers;

namespace TableTop.Core.Objects;

public class GameObject
{
    public GameObjectId Id { get; }

    public GameObject(GameObjectId id)
    {
        Id = id;
    }
}
