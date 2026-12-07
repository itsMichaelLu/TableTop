
using TableTop.Core.Identifiers;

namespace TableTop.Core.Players;

public class Player
{
    public PlayerId Id { get; }

    public Player(PlayerId id)
    {
        Id = id;
    }
}
