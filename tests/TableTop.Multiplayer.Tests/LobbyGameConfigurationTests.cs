using System;
using System.Linq;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Multiplayer.Lobbies.Commands;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Sessions;
using Xunit;

namespace TableTop.Multiplayer.Tests;

public sealed class LobbyGameConfigurationTests
{
    [Fact]
    public void ConfigurationConfirmation_IsRequiredBeforeReady()
    {
        var version = Guid.NewGuid();
        var package = new LobbyGameConfiguration(new LobbyGameConfigurationDescriptor(version, "example", "hash"), "{}");
        var lobby = new Lobby(new LobbyConfiguration([new PlayerSlotDefinition(new PlayerSlotId(0), "Host")],
            gameConfiguration: package), "Host", ClientId.New());
        var id = lobby.HostPlayerId;

        Assert.True(lobby.AssignSlot(id, new PlayerSlotId(0)));
        Assert.False(lobby.SetReady(id, true));
        Assert.False(lobby.ConfirmGameConfiguration(id, Guid.NewGuid()));
        Assert.False(lobby.CanStart);
        Assert.True(lobby.ConfirmGameConfiguration(id, version));
        Assert.True(lobby.SetReady(id, true));
        Assert.True(lobby.CanStart);
        Assert.Equal(version, lobby.CaptureState().Players.Single().ConfirmedConfigurationVersion);
        Assert.Equal(package.Descriptor, lobby.CaptureState().GameConfiguration);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Negotiation_RequestsOnlyMissingDefinitions(bool cached)
    {
        var version = Guid.NewGuid();
        var descriptor = new LobbyGameConfigurationDescriptor(version, "example", "hash");
        var package = new LobbyGameConfiguration(descriptor, "{}");
        var clientId = ClientId.New();
        var lobby = new Lobby(new LobbyConfiguration([new PlayerSlotDefinition(new PlayerSlotId(0), "Host")],
            gameConfiguration: package), "Host", clientId);
        Assert.True(lobby.AssignSlot(lobby.HostPlayerId, new PlayerSlotId(0)));
        var host = new HostLobbyCoordinator(new SessionManager(lobby,
            () => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException()));
        var client = new MultiplayerClient(clientId, () => throw new InvalidOperationException(),
            (_, _) => throw new InvalidOperationException());
        var downloads = 0;
        client.SetGameConfigurationResolver((offer, payload) =>
        {
            Assert.Equal(descriptor, offer);
            if (payload is null)
                return cached;
            Assert.Equal("{}", payload);
            downloads++;
            return true;
        });
        client.EnterLobby(lobby.HostPlayerId, host.CaptureState());

        Assert.False(host.ReceiveCommand(clientId, client.CreateSetReadyRequest(true)).IsSuccess);
        var request = client.CreateNextGameConfigurationRequest()!;
        Assert.Null(client.CreateNextGameConfigurationRequest());
        Assert.Equal(cached ? LobbyCommand.ConfirmGameConfiguration : LobbyCommand.RequestGameConfiguration, request.Command);
        Assert.True(client.ReceiveLobbyCommandResult(host.ReceiveCommand(clientId, request)));
        if (!cached)
        {
            Assert.False(client.IsGameConfigurationConfirmed);
            request = client.CreateNextGameConfigurationRequest()!;
            Assert.Equal(LobbyCommand.ConfirmGameConfiguration, request.Command);
            Assert.True(client.ReceiveLobbyCommandResult(host.ReceiveCommand(clientId, request)));
        }
        Assert.Equal(cached ? 0 : 1, downloads);
        Assert.True(client.IsGameConfigurationConfirmed);
        Assert.Null(client.CreateNextGameConfigurationRequest());
        var ready = client.CreateSetReadyRequest(true);
        Assert.False(host.ReceiveCommand(clientId, ready with { ConfigurationVersion = Guid.NewGuid() }).IsSuccess);
        Assert.True(host.ReceiveCommand(clientId, ready).IsSuccess);
        Assert.True(lobby.CanStart);
    }

    [Fact]
    public void LegacyLobby_DoesNotRequireConfigurationConfirmation()
    {
        var lobby = new Lobby(new LobbyConfiguration([new PlayerSlotDefinition(new PlayerSlotId(0), "Host")]),
            "Host", ClientId.New());
        Assert.True(lobby.AssignSlot(lobby.HostPlayerId, new PlayerSlotId(0)));
        Assert.True(lobby.SetReady(lobby.HostPlayerId, true));
        Assert.True(lobby.CanStart);
        Assert.Null(lobby.CaptureState().GameConfiguration);
    }

    [Fact]
    public void Reconnection_ClearsPreviousConfirmation()
    {
        var version = Guid.NewGuid();
        var package = new LobbyGameConfiguration(new LobbyGameConfigurationDescriptor(version, "example", "hash"), "{}");
        var lobby = new Lobby(new LobbyConfiguration([
            new PlayerSlotDefinition(new PlayerSlotId(0), "Host"), new PlayerSlotDefinition(new PlayerSlotId(1), "Guest")],
            gameConfiguration: package), "Host", ClientId.New());
        var guest = lobby.AddPlayer("Guest", ClientId.New());
        Assert.True(lobby.AssignSlot(guest.Id, new PlayerSlotId(1)));
        Assert.True(lobby.ConfirmGameConfiguration(guest.Id, version));
        Assert.True(lobby.SetReady(guest.Id, true));
        Assert.True(lobby.SetDisconnected(guest.Id));
        Assert.True(lobby.ReconnectPlayer(guest.Id, ClientId.New()));
        Assert.False(lobby.SetReady(guest.Id, true));
        Assert.True(lobby.ConfirmGameConfiguration(guest.Id, version));
        Assert.True(lobby.SetReady(guest.Id, true));
    }
}
