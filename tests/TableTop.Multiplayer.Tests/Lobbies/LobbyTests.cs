using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Multiplayer.Lobbies.Players;

namespace TableTop.Multiplayer.Tests.Lobbies;

public sealed class LobbyTests
{
    private static LobbyConfiguration CreateConfiguration(int slotCount = 2)
    {
        return new LobbyConfiguration(
            Enumerable.Range(0, slotCount)
                .Select(index => new PlayerSlotDefinition(
                    new PlayerSlotId(index),
                    $"Player {index + 1}")));
    }

    private static Lobby CreateLobby(int slotCount = 2)
    {
        return new Lobby(CreateConfiguration(slotCount), "Host", ClientId.New());
    }

    [Fact]
    public void Constructor_CreatesHostPlayer()
    {
        var lobby = CreateLobby();

        var host = Assert.Single(lobby.Players);

        Assert.Equal(lobby.HostPlayerId, host.Id);
        Assert.Equal("Host", host.DisplayName);
        Assert.True(host.IsHost);
        Assert.Equal(LobbyPlayerStatus.Connected, host.Status);
        Assert.False(host.IsReady);
    }

    [Fact]
    public void AddPlayer_AddsNonHostPlayer()
    {
        var lobby = CreateLobby();

        var player = lobby.AddPlayer("Guest", ClientId.New());

        Assert.Equal(2, lobby.Players.Count);
        Assert.False(player.IsHost);
        Assert.Equal("Guest", player.DisplayName);
    }

    [Fact]
    public void AddPlayer_RejectsCapacityExceeded()
    {
        var lobby = CreateLobby(slotCount: 1);

        Assert.Throws<InvalidOperationException>(() => lobby.AddPlayer("Guest", ClientId.New()));
    }

    [Fact]
    public void AddPlayer_RejectsDuplicateClient()
    {
        var clientId = ClientId.New();

        var lobby = new Lobby(CreateConfiguration(), "Host", clientId);

        Assert.Throws<InvalidOperationException>(() => lobby.AddPlayer("Guest", clientId));
    }

    [Fact]
    public void AssignSlot_RejectsSlotAlreadyOccupied()
    {
        var lobby = CreateLobby();

        var host = lobby.GetPlayer(lobby.HostPlayerId)!;
        var guest = lobby.AddPlayer("Guest", ClientId.New());

        var slotId = new PlayerSlotId(0);

        Assert.True(lobby.AssignSlot(host.Id, slotId));
        Assert.False(lobby.AssignSlot(guest.Id, slotId));

        Assert.Equal(host.Id, lobby.GetPlayerInSlot(slotId)!.Id);
    }

    [Fact]
    public void AssignSlot_ReassignmentReleasesPreviousSlot()
    {
        var lobby = CreateLobby();

        var host = lobby.GetPlayer(lobby.HostPlayerId)!;

        Assert.True(lobby.AssignSlot(host.Id, new PlayerSlotId(0)));
        Assert.True(lobby.AssignSlot(host.Id, new PlayerSlotId(1)));

        Assert.Null(lobby.GetPlayerInSlot(new PlayerSlotId(0)));
        Assert.Equal(host.Id, lobby.GetPlayerInSlot(new PlayerSlotId(1))!.Id);
    }

    [Fact]
    public void SetReady_RequiresAssignedSlot()
    {
        var lobby = CreateLobby();

        Assert.False(lobby.SetReady(lobby.HostPlayerId, true));
    }

    [Fact]
    public void CanStart_RequiresAllPlayersReadyAndSlotsFilled()
    {
        var lobby = CreateLobby();

        var host = lobby.GetPlayer(lobby.HostPlayerId)!;
        var guest = lobby.AddPlayer("Guest", ClientId.New());

        Assert.True(lobby.AssignSlot(host.Id, new PlayerSlotId(0)));
        Assert.True(lobby.AssignSlot(guest.Id, new PlayerSlotId(1)));

        Assert.True(lobby.SetReady(host.Id, true));
        Assert.False(lobby.CanStart);

        Assert.True(lobby.SetReady(guest.Id, true));
        Assert.True(lobby.CanStart);
    }

    [Fact]
    public void Disconnect_RetainsSlotAndRequiresReadyAgainAfterReconnect()
    {
        var lobby = CreateLobby();

        var host = lobby.GetPlayer(lobby.HostPlayerId)!;
        var guest = lobby.AddPlayer("Guest", ClientId.New());

        lobby.AssignSlot(host.Id, new PlayerSlotId(0));
        lobby.AssignSlot(guest.Id, new PlayerSlotId(1));

        lobby.SetReady(host.Id, true);
        lobby.SetReady(guest.Id, true);

        Assert.True(lobby.CanStart);

        Assert.True(lobby.SetDisconnected(guest.Id));

        Assert.Equal(LobbyPlayerStatus.Disconnected, guest.Status);

        Assert.Equal(guest.Id, lobby.GetPlayerInSlot(new PlayerSlotId(1))!.Id);

        Assert.False(lobby.CanStart);

        var newClientId = ClientId.New();

        Assert.True(lobby.ReconnectPlayer(guest.Id, newClientId));

        Assert.Equal(LobbyPlayerStatus.Connected, guest.Status);
        Assert.Equal(newClientId, guest.ClientId);
        Assert.False(guest.IsReady);
        Assert.False(lobby.CanStart);

        Assert.True(lobby.SetReady(guest.Id, true));
        Assert.True(lobby.CanStart);
    }

    [Fact]
    public void RemovePlayer_CannotRemoveHost()
    {
        var lobby = CreateLobby();

        Assert.Throws<InvalidOperationException>(() => lobby.RemovePlayer(lobby.HostPlayerId));
    }

    [Fact]
    public void RemovePlayer_ReleasesAssignedSlot()
    {
        var lobby = CreateLobby();

        var guest = lobby.AddPlayer("Guest", ClientId.New());
        var slotId = new PlayerSlotId(0);

        Assert.True(lobby.AssignSlot(guest.Id, slotId));
        Assert.True(lobby.RemovePlayer(guest.Id));

        Assert.Null(lobby.GetPlayerInSlot(slotId));
        Assert.Null(lobby.GetPlayer(guest.Id));
    }

    [Fact]
    public void StateVersion_IncreasesWhenLobbyChanges()
    {
        var lobby = CreateLobby();
        var initialVersion = lobby.StateVersion;

        var guest = lobby.AddPlayer("Guest", ClientId.New());

        Assert.True(lobby.StateVersion > initialVersion);

        var afterJoin = lobby.StateVersion;

        Assert.True(lobby.AssignSlot(guest.Id, new PlayerSlotId(0)));

        Assert.True(lobby.StateVersion > afterJoin);
    }
}
