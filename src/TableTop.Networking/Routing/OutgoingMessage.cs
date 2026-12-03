using System;
using TableTop.Multiplayer.Identifiers;

namespace TableTop.Networking.Routing;

public sealed record OutgoingMessage
{
    public MessageAudience Audience { get; }

    public ClientId? ClientId { get; }

    public object Message { get; }

    private OutgoingMessage(MessageAudience audience, ClientId? clientId, object message)
    {
        Audience = audience;

        ClientId = clientId;

        Message = message
            ?? throw new ArgumentNullException(nameof(message));
    }

    public static OutgoingMessage ToClient(ClientId clientId, object message)
    {
        return new OutgoingMessage(MessageAudience.Client, clientId, message);
    }

    public static OutgoingMessage Broadcast(object message)
    {
        return new OutgoingMessage(MessageAudience.AllClients, null, message);
    }

    public static OutgoingMessage BroadcastExcept(ClientId clientId, object message)
    {
        return new OutgoingMessage(MessageAudience.AllExceptClient, clientId, message);
    }
}
