using System;
using System.Linq;
using TableTop.Multiplayer.Hosting;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Commands;
using TableTop.Multiplayer.Lobbies.Configuration;
using Xunit;

namespace TableTop.Multiplayer.Tests;

public sealed class LobbyGameSettingsTests
{
    private static PlayerSlotDefinition[] Slots(int count) => Enumerable.Range(0, count)
        .Select(i => new PlayerSlotDefinition(new PlayerSlotId(i), $"Player {i + 1}")).ToArray();

    private static LobbyGameConfiguration Package(string key = "example") =>
        new(new LobbyGameConfigurationDescriptor(Guid.NewGuid(), key, "hash"), "{}");

    private static MultiplayerHost CreateHost(int count, LobbyGameConfiguration package, LobbyPlayerSelection? selection = null)
    {
        return new MultiplayerHost(new LobbyConfiguration(Slots(count), "Test lobby", LobbyVisibility.Private, "secret", package, selection),
            "Host", ClientId.New(), () => throw new InvalidOperationException("Not starting in this test."),
            (_, _) => throw new InvalidOperationException());
    }

    private static void Confirm(MultiplayerHost host, ClientId client, Guid version)
    {
        Assert.True(host.ReceiveLobbyCommand(client, new LobbyCommandRequest(host.LobbyId, LobbyCommand.ConfirmGameConfiguration)
        {
            ConfigurationVersion = version
        }).IsSuccess);
    }

    private static bool Assign(MultiplayerHost host, ClientId client, int index)
    {
        return host.ReceiveLobbyCommand(client, new LobbyCommandRequest(host.LobbyId, LobbyCommand.AssignSlot, SlotId: new PlayerSlotId(index))
        {
            ConfigurationVersion = host.CaptureLobbyState().GameConfiguration?.Version
        }).IsSuccess;
    }

    private static bool Ready(MultiplayerHost host, ClientId client, Guid version) => host.ReceiveLobbyCommand(client,
        new LobbyCommandRequest(host.LobbyId, LobbyCommand.SetReady, IsReady: true) { ConfigurationVersion = version }).IsSuccess;

    private static bool Select(MultiplayerHost host, ClientId client, Guid version, string? key) => host.ReceiveLobbyCommand(client,
        new LobbyCommandRequest(host.LobbyId, LobbyCommand.SetPlayerSelection) { ConfigurationVersion = version, SelectionKey = key }).IsSuccess;

    [Fact]
    public void UpdatingSettings_PreservesMembershipAndResetsReadiness()
    {
        var package = Package();
        var host = CreateHost(2, package);
        var guest = ClientId.New();
        Assert.True(host.Join(guest, "Guest", "secret").IsSuccess);
        var version = package.Descriptor.Version;
        Confirm(host, host.HostClientId, version);
        Confirm(host, guest, version);
        Assert.True(Assign(host, host.HostClientId, 0));
        Assert.True(Assign(host, guest, 1));
        Assert.True(Ready(host, host.HostClientId, version));
        Assert.True(Ready(host, guest, version));
        var before = host.CaptureLobbyState();
        Assert.True(before.CanStart);
        var updated = host.UpdateGameSettings(Slots(3), Package("second"), null, _ => throw new InvalidOperationException());
        Assert.Equal(before.LobbyId, updated.LobbyId);
        Assert.Equal(before.HostPlayerId, updated.HostPlayerId);
        Assert.Equal(before.StateVersion + 1, updated.StateVersion);
        Assert.Equal(3, updated.Slots.Count);
        Assert.Equal(2, updated.Players.Count);
        Assert.False(updated.CanStart);
        Assert.All(updated.Players, player =>
        {
            Assert.False(player.IsReady);
            Assert.Null(player.ConfirmedConfigurationVersion);
            Assert.Null(player.SelectionKey);
            Assert.Equal(before.Players.Single(p => p.Id == player.Id).AssignedSlotId, player.AssignedSlotId);
        });
        Assert.False(Ready(host, guest, version));
        Assert.False(host.ReceiveLobbyCommand(guest, new LobbyCommandRequest(host.LobbyId, LobbyCommand.AssignSlot,
            SlotId: new PlayerSlotId(2))
        { ConfigurationVersion = version }).IsSuccess);
        Assert.Equal("Test lobby", updated.LobbyName);
        Assert.Equal(LobbyVisibility.Private, updated.Visibility);
        Assert.True(updated.RequiresPassword);
        Assert.False(host.Join(ClientId.New(), "Third", "wrong").IsSuccess);
        Assert.True(host.Join(ClientId.New(), "Third", "secret").IsSuccess);
    }

    [Fact]
    public void ReducingSlots_RejectsExcessMembersWithoutChangingState()
    {
        var host = CreateHost(2, Package());
        Assert.True(host.Join(ClientId.New(), "Guest", "secret").IsSuccess);
        var before = host.CaptureLobbyState();
        Assert.Throws<InvalidOperationException>(() => host.UpdateGameSettings(Slots(1), Package(), null,
            _ => throw new InvalidOperationException()));
        var after = host.CaptureLobbyState();
        Assert.Equal(before.StateVersion, after.StateVersion);
        Assert.Equal(before.GameConfiguration, after.GameConfiguration);
        Assert.Equal(2, after.Players.Count);
        Assert.Equal(2, after.Slots.Count);
    }

    [Fact]
    public void ReducingSlots_UnassignsRemovedSlots()
    {
        var host = CreateHost(3, Package());
        Assert.True(Assign(host, host.HostClientId, 2));
        var updated = host.UpdateGameSettings(Slots(2), Package(), null, _ => throw new InvalidOperationException());
        Assert.Null(updated.Players.Single().AssignedSlotId);
        Assert.True(Assign(host, host.HostClientId, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlayerSelection_EnforcesRequiredChoiceAndDuplicatePolicy(bool allowDuplicates)
    {
        var package = Package();
        var host = CreateHost(2, package, new LobbyPlayerSelection("Character", ["a", "b"], allowDuplicates));
        var guest = ClientId.New();
        Assert.True(host.Join(guest, "Guest", "secret").IsSuccess);
        var version = package.Descriptor.Version;
        Assert.True(Assign(host, host.HostClientId, 0));
        Assert.True(Assign(host, guest, 1));
        Assert.False(Select(host, guest, version, "a"));
        Confirm(host, host.HostClientId, version);
        Confirm(host, guest, version);
        Assert.False(Ready(host, guest, version));
        Assert.False(Select(host, guest, version, "invalid"));
        Assert.False(Select(host, guest, Guid.NewGuid(), "a"));
        Assert.True(Select(host, host.HostClientId, version, "a"));
        Assert.Equal(allowDuplicates, Select(host, guest, version, "a"));
        Assert.True(Select(host, guest, version, "b"));
        Assert.True(Ready(host, host.HostClientId, version));
        Assert.True(Ready(host, guest, version));
        Assert.True(host.CaptureLobbyState().CanStart);
        Assert.True(Select(host, guest, version, null));
        Assert.False(host.CaptureLobbyState().CanStart);
        Assert.False(Ready(host, guest, version));
        Assert.True(Select(host, guest, version, "b"));
        Assert.True(Ready(host, guest, version));
        var updated = host.UpdateGameSettings(Slots(2), Package(), new LobbyPlayerSelection("Character", ["a", "b"], allowDuplicates),
            _ => throw new InvalidOperationException());
        Assert.All(updated.Players, player =>
        {
            Assert.Null(player.SelectionKey);
            Assert.False(player.IsReady);
            Assert.Null(player.ConfirmedConfigurationVersion);
        });
        Assert.False(Select(host, guest, version, "b"));
    }
}
