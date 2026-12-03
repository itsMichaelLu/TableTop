using System.Text;
using TableTop.Multiplayer.Identifiers;
using TableTop.Networking.LiteNetLib;
using TableTop.Networking.LiteNetLib.Configuration;
using TableTop.Networking.Tests.InMemory;
using TableTop.Networking.Transports;

using TableTop.Networking.Tests.Helpers;

namespace TableTop.Networking.Tests.Transports;

public sealed class TransportTests
{
    public enum TransportKind
    {
        InMemory,

        LiteNetLib
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void Connect_EstablishesConnection(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        Assert.True(context.Host.IsRunning);

        Assert.Equal(TransportConnectionState.Connected, context.Client.State);

        Assert.NotNull(context.ConnectedClientId);

        Assert.Single(context.Host.ConnectedClients);

        Assert.Single(context.HostConnections);

        Assert.Equal(1, context.ClientConnectionCount);
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void ClientSend_HostReceivesMessage(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        var message = Encoding.UTF8.GetBytes("Hello host");

        context.Client.Send(message);

        context.PumpUntil(() => context.HostMessages.Count == 1);

        var received = Assert.Single(context.HostMessages);

        Assert.Equal(context.ConnectedClientId, received.ClientId);

        Assert.Equal(DeliveryMode.ReliableOrdered, received.Mode);

        Assert.Equal(message, received.Message.ToArray());
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void HostSend_ClientReceivesMessage(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        var message = Encoding.UTF8.GetBytes("Hello client");

        context.Host.Send(context.ConnectedClientId!.Value, message);

        context.PumpUntil(() => context.ClientMessages.Count == 1);

        var received = Assert.Single(context.ClientMessages);

        Assert.Equal(message, received.Message.ToArray());

        Assert.Equal(DeliveryMode.ReliableOrdered, received.Mode);
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void ReliableOrdered_PreservesMessageOrder(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        const int messageCount = 100;

        for (var i = 0; i < messageCount; i++)
        {
            context.Client.Send(BitConverter.GetBytes(i));
        }

        context.PumpUntil(() => context.HostMessages.Count
                == messageCount);

        for (var i = 0; i < messageCount; i++)
        {
            var received = BitConverter.ToInt32(context.HostMessages[i].Message.Span);

            Assert.Equal(i, received);
        }
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void ReliableOrdered_HostPreservesMessageOrder(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        const int messageCount = 100;

        for (var i = 0; i < messageCount; i++)
        {
            context.Host.Send(context.ConnectedClientId!.Value, BitConverter.GetBytes(i));
        }

        context.PumpUntil(() => context.ClientMessages.Count
                == messageCount);

        for (var i = 0; i < messageCount; i++)
        {
            var received = BitConverter.ToInt32(context.ClientMessages[i].Message.Span);

            Assert.Equal(i, received);
        }
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void LargeMessage_IsDeliveredIntact(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        var message = new byte[64 * 1024];

        new Random(12345).NextBytes(message);

        context.Client.Send(message);

        context.PumpUntil(() => context.HostMessages.Count == 1);

        Assert.Equal(message, context.HostMessages[0].Message.ToArray());
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void Send_CopiesCallerOwnedBuffer(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        byte[] message = [1, 2, 3, 4];

        context.Client.Send(message);

        Array.Fill(message, (byte)99);

        context.PumpUntil(() => context.HostMessages.Count == 1);

        Assert.Equal(new byte[] { 1, 2, 3, 4 }, context.HostMessages[0].Message.ToArray());
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void Receive_BufferRemainsValidAfterCallback(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        byte[] first = [1, 2, 3, 4];

        context.Client.Send(first);

        context.PumpUntil(() => context.HostMessages.Count == 1);

        var retained = context.HostMessages[0].Message;

        for (var i = 0; i < 50; i++)
        {
            context.Client.Send(new byte[] { 99, 98, 97, 96 });
        }

        context.PumpUntil(() => context.HostMessages.Count == 51);

        Assert.Equal(first, retained.ToArray());
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void Callbacks_RequireUpdate(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        context.Client.Send(new byte[] { 1, 2, 3 });

        // Give the network thread time to receive
        // the message without polling events.

        Thread.Sleep(100);

        Assert.Empty(context.HostMessages);

        context.PumpUntil(() => context.HostMessages.Count == 1);
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void Send_EmptyMessage_Throws(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        Assert.Throws<ArgumentException>(() => context.Client.Send(ReadOnlyMemory<byte>.Empty));

        Assert.Throws<ArgumentException>(() => context.Host.Send(context.ConnectedClientId!.Value, ReadOnlyMemory<byte>.Empty));
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void Send_OversizedMessage_Throws(TransportKind kind)
    {
        using var context = new TransportTestContext(kind, maximumMessageSizeBytes: 128);

        context.Connect();

        var message = new byte[129];

        Assert.Throws<ArgumentException>(() => context.Client.Send(message));

        Assert.Throws<ArgumentException>(() => context.Host.Send(context.ConnectedClientId!.Value, message));
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void Send_MaximumSize_IsAccepted(TransportKind kind)
    {
        using var context = new TransportTestContext(kind, maximumMessageSizeBytes: 128);

        context.Connect();

        var message = new byte[128];

        context.Client.Send(message);

        context.PumpUntil(() => context.HostMessages.Count == 1);

        Assert.Equal(128, context.HostMessages[0].Message.Length);
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void ClientSend_Disconnected_Throws(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        Assert.Throws<InvalidOperationException>(() => context.Client.Send(new byte[] { 1 }));
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void HostSend_UnknownClient_Throws(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        Assert.Throws<InvalidOperationException>(() => context.Host.Send(ClientId.New(), new byte[] { 1 }));
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void ClientDisconnect_NotifiesBothSides(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        var clientId = context.ConnectedClientId!.Value;

        context.Client.Disconnect();

        context.PumpUntil(() => context.HostDisconnections.Count == 1 && context.ClientDisconnections.Count == 1);

        Assert.Equal(clientId, context.HostDisconnections[0]);

        Assert.Empty(context.Host.ConnectedClients);

        Assert.Equal(TransportConnectionState.Disconnected, context.Client.State);
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void HostDisconnect_NotifiesBothSides(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        context.Host.Disconnect(context.ConnectedClientId!.Value);

        context.PumpUntil(() => context.HostDisconnections.Count == 1 && context.ClientDisconnections.Count == 1);

        Assert.Empty(context.Host.ConnectedClients);

        Assert.Equal(TransportConnectionState.Disconnected, context.Client.State);
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void Reconnect_AssignsNewClientId(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        var originalClientId = context.ConnectedClientId!.Value;

        context.Client.Disconnect();

        context.PumpUntil(() => context.HostDisconnections.Count == 1 && context.ClientDisconnections.Count == 1);

        context.Connect();

        Assert.NotEqual(originalClientId, context.ConnectedClientId);

        Assert.Equal(2, context.HostConnections.Count);

        Assert.Equal(2, context.ClientConnectionCount);

        Assert.Single(context.Host.ConnectedClients);
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void Reconnect_CanExchangeMessages(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        context.Client.Disconnect();

        context.PumpUntil(() => context.HostDisconnections.Count == 1 && context.ClientDisconnections.Count == 1);

        context.Connect();

        var message = Encoding.UTF8.GetBytes("Reconnected");

        context.Client.Send(message);

        context.PumpUntil(() => context.HostMessages.Count == 1);

        Assert.Equal(context.ConnectedClientId, context.HostMessages[0].ClientId);

        Assert.Equal(message, context.HostMessages[0].Message.ToArray());
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void StopHost_DisconnectsClient(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);

        context.Connect();

        context.Host.Stop();

        context.PumpUntil(() => context.Client.State
                == TransportConnectionState.Disconnected);

        Assert.False(context.Host.IsRunning);

        Assert.Empty(context.Host.ConnectedClients);

        Assert.Single(context.HostDisconnections);

        Assert.Single(context.ClientDisconnections);
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void Dispose_CanBeCalledMultipleTimes(TransportKind kind)
    {
        var context = new TransportTestContext(kind);

        context.Connect();

        context.Dispose();

        context.Dispose();

        Assert.Throws<ObjectDisposedException>(() => context.Client.Update());

        Assert.Throws<ObjectDisposedException>(() => context.Host.Update());
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void HostSend_MaximumSize_IsAccepted(TransportKind kind)
    {
        using var context = new TransportTestContext(kind, 128);
        context.Connect();
        context.Host.Send(context.ConnectedClientId!.Value, new byte[128]);
        context.PumpUntil(() => context.ClientMessages.Count == 1);
        Assert.Equal(128, Assert.Single(context.ClientMessages).Message.Length);
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void HostSend_CopiesCallerOwnedBuffer(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);
        context.Connect();
        byte[] message = [1, 2, 3];
        context.Host.Send(context.ConnectedClientId!.Value, message);
        Array.Fill(message, (byte)99);
        context.PumpUntil(() => context.ClientMessages.Count == 1);
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(context.ClientMessages).Message.ToArray());
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void ClientReceive_BufferRemainsValidAfterCallback(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);
        context.Connect();
        context.Host.Send(context.ConnectedClientId!.Value, new byte[] { 1, 2, 3 });
        context.PumpUntil(() => context.ClientMessages.Count == 1);
        var retained = context.ClientMessages[0].Message;
        for (var i = 0; i < 50; i++)
            context.Host.Send(context.ConnectedClientId!.Value, new byte[] { 99 });
        context.PumpUntil(() => context.ClientMessages.Count == 51);
        Assert.Equal(new byte[] { 1, 2, 3 }, retained.ToArray());
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void Disconnect_RepeatedCalls_NotifyOnlyOnce(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);
        context.Connect();
        context.Client.Disconnect();
        context.Client.Disconnect();
        context.PumpUntil(() => context.HostDisconnections.Count == 1 && context.ClientDisconnections.Count == 1);
        TestPolling.PumpFor(context.Pump, 100);
        Assert.Single(context.HostDisconnections);
        Assert.Single(context.ClientDisconnections);
    }

    [Theory]
    [InlineData(TransportKind.InMemory)]
    [InlineData(TransportKind.LiteNetLib)]
    public void SupportsDeliveryMode_ReturnsExpectedResult(TransportKind kind)
    {
        using var context = new TransportTestContext(kind);
        foreach (var mode in Enum.GetValues<DeliveryMode>())
        {
            Assert.True(context.Host.SupportsDeliveryMode(mode));
            Assert.True(context.Client.SupportsDeliveryMode(mode));
        }
        Assert.False(context.Host.SupportsDeliveryMode((DeliveryMode)999));
        Assert.False(context.Client.SupportsDeliveryMode((DeliveryMode)999));
    }

    [Fact]
    public void Reconnect_DoesNotDeliverPreviousConnectionMessages()
    {
        using var context = new TransportTestContext(TransportKind.InMemory);
        context.Connect();
        context.Host.Send(context.ConnectedClientId!.Value, new byte[] { 1 });
        context.Client.Send(new byte[] { 2 });
        context.Client.Disconnect();
        context.Connect();
        Assert.Empty(context.HostMessages);
        Assert.Empty(context.ClientMessages);
        Assert.Empty(context.ClientDisconnections);
        context.Client.Send(new byte[] { 3 });
        context.PumpUntil(() => context.HostMessages.Count == 1);
        Assert.Equal(new byte[] { 3 }, Assert.Single(context.HostMessages).Message.ToArray());
    }
}
