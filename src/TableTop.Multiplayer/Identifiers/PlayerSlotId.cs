namespace TableTop.Multiplayer.Identifiers;

public readonly record struct PlayerSlotId(int Value)
{
    public override string ToString() => Value.ToString();
}
