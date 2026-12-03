using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Multiplayer.Lobbies.Players;

namespace TableTop.Multiplayer.Tests.Lobbies;

public sealed class LobbySynchronizationTests
{
    private static Lobby CreateLobby()
    {
        var configuration = new LobbyConfiguration(
        [
            new PlayerSlotDefinition(new PlayerSlotId(0), "Player One"),

            new PlayerSlotDefinition(new PlayerSlotId(1), "Player Two")
        ]);

        return new Lobby(configuration, "Host", ClientId.New());
    }

    #region Lobby Snapshot Tests

    [Fact]
    public void CaptureState_ContainsLobbyIdentity()
    {
        var lobby = CreateLobby();

        var state = lobby.CaptureState();

        Assert.Equal(lobby.Id, state.LobbyId);
        Assert.Equal(lobby.HostPlayerId, state.HostPlayerId);
        Assert.Equal(lobby.StateVersion, state.StateVersion);

        Assert.Single(state.Players);
        Assert.Equal(2, state.Slots.Count);
    }

    [Fact]
    public void CaptureState_IsIndependentOfLobbyChanges()
    {
        var lobby = CreateLobby();

        var original = lobby.CaptureState();

        lobby.AssignSlot(lobby.HostPlayerId, new PlayerSlotId(0));

        lobby.SetReady(lobby.HostPlayerId, true);

        var updated = lobby.CaptureState();

        Assert.Null(original.Players[0].AssignedSlotId);
        Assert.False(original.Players[0].IsReady);

        Assert.Equal(new PlayerSlotId(0), updated.Players[0].AssignedSlotId);

        Assert.True(updated.Players[0].IsReady);
    }

    [Fact]
    public void CaptureState_ContainsConnectedPlayers()
    {
        var lobby = CreateLobby();

        var player = lobby.AddPlayer("Guest", ClientId.New());

        var state = lobby.CaptureState();

        Assert.Equal(2, state.Players.Count);

        var guest = Assert.Single(state.Players, item => item.Id == player.Id);

        Assert.Equal("Guest", guest.DisplayName);

        Assert.Equal(LobbyPlayerStatus.Connected, guest.Status);
    }

    #endregion

    #region Client Lobby Synchronization Tests

    [Fact]
    public void ClientLobby_NewerState_IsApplied()
    {
        var lobby = CreateLobby();

        var client = new ClientLobbyCoordinator(lobby.HostPlayerId, lobby.CaptureState());

        lobby.AddPlayer("Guest", ClientId.New());

        Assert.True(client.ReceiveState(lobby.CaptureState()));

        Assert.Equal(2, client.State.Players.Count);
    }

    [Fact]
    public void ClientLobby_OlderState_IsIgnored()
    {
        var lobby = CreateLobby();

        var original = lobby.CaptureState();

        var client = new ClientLobbyCoordinator(lobby.HostPlayerId, original);

        lobby.AddPlayer("Guest", ClientId.New());

        Assert.True(client.ReceiveState(lobby.CaptureState()));

        Assert.False(client.ReceiveState(original));

        Assert.Equal(2, client.State.Players.Count);
    }

    [Fact]
    public void ClientLobby_DuplicateState_IsIgnored()
    {
        var lobby = CreateLobby();

        var state = lobby.CaptureState();

        var client = new ClientLobbyCoordinator(lobby.HostPlayerId, state);

        Assert.False(client.ReceiveState(state));
    }

    [Fact]
    public void ClientLobby_DifferentLobby_IsIgnored()
    {
        var lobby = CreateLobby();

        var otherLobby = CreateLobby();

        var client = new ClientLobbyCoordinator(lobby.HostPlayerId, lobby.CaptureState());

        Assert.False(client.ReceiveState(otherLobby.CaptureState()));

        Assert.Equal(lobby.Id, client.LobbyId);
    }

    [Fact]
    public void ClientLobby_RemovedPlayer_IsNoLongerMember()
    {
        var lobby = CreateLobby();

        var guest = lobby.AddPlayer("Guest", ClientId.New());

        var client = new ClientLobbyCoordinator(guest.Id, lobby.CaptureState());

        Assert.True(client.IsMember);

        lobby.RemovePlayer(guest.Id);

        Assert.True(client.ReceiveState(lobby.CaptureState()));

        Assert.False(client.IsMember);
        Assert.Null(client.LocalPlayer);
    }

    [Fact]
    public void ClientLobby_OnlyHostCanStartGame()
    {
        var lobby = CreateLobby();

        var guest = lobby.AddPlayer("Guest", ClientId.New());

        lobby.AssignSlot(lobby.HostPlayerId, new PlayerSlotId(0));

        lobby.AssignSlot(guest.Id, new PlayerSlotId(1));

        lobby.SetReady(lobby.HostPlayerId, true);
        lobby.SetReady(guest.Id, true);

        var state = lobby.CaptureState();

        var hostClient = new ClientLobbyCoordinator(lobby.HostPlayerId, state);

        var guestClient = new ClientLobbyCoordinator(guest.Id, state);

        Assert.True(state.CanStart);

        Assert.True(hostClient.CanStart);
        Assert.False(guestClient.CanStart);
    }

    #endregion

    #region Disconnected Player Tests

    [Fact]
    public void CaptureState_DisconnectedPlayerRetainsSlot()
    {
        var lobby = CreateLobby();

        var guest = lobby.AddPlayer("Guest", ClientId.New());

        var slotId = new PlayerSlotId(1);

        lobby.AssignSlot(guest.Id, slotId);

        lobby.SetDisconnected(guest.Id);

        var state = lobby.CaptureState();

        var disconnected = Assert.Single(state.Players, player => player.Id == guest.Id);

        Assert.Equal(LobbyPlayerStatus.Disconnected, disconnected.Status);

        Assert.Equal(slotId, disconnected.AssignedSlotId);
    }

    [Fact]
    public void RemoveDisconnectedPlayers_ReleasesReservedSlots()
    {
        var lobby = CreateLobby();

        var guest = lobby.AddPlayer("Guest", ClientId.New());

        var slotId = new PlayerSlotId(1);

        Assert.True(lobby.AssignSlot(guest.Id, slotId));

        Assert.True(lobby.SetDisconnected(guest.Id));

        Assert.Equal(guest.Id, lobby.GetPlayerInSlot(slotId)!.Id);

        var removed = lobby.RemoveDisconnectedPlayers();

        Assert.Equal(1, removed);

        Assert.Null(lobby.GetPlayer(guest.Id));
        Assert.Null(lobby.GetPlayerInSlot(slotId));
    }

    [Fact]
    public void RemoveDisconnectedPlayers_RetainsConnectedPlayers()
    {
        var lobby = CreateLobby();

        var guest = lobby.AddPlayer("Guest", ClientId.New());

        var removed = lobby.RemoveDisconnectedPlayers();

        Assert.Equal(0, removed);

        Assert.NotNull(lobby.GetPlayer(guest.Id));
    }

    [Fact]
    public void RemoveDisconnectedPlayers_DoesNotRemoveHost()
    {
        var lobby = CreateLobby();

        lobby.SetDisconnected(lobby.HostPlayerId);

        var removed = lobby.RemoveDisconnectedPlayers();

        Assert.Equal(0, removed);

        Assert.NotNull(lobby.GetPlayer(lobby.HostPlayerId));
    }

    #endregion

}
