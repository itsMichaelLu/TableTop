namespace TableTop.Networking.Transports;

public enum DeliveryMode
{
    ReliableOrdered,

    ReliableUnordered,

    ReliableSequenced,

    Unreliable,

    UnreliableSequenced
}
