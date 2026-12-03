using TableTop.Networking.Discovery;

namespace TableTop.Networking.Tests.Discovery;

public sealed class LobbyAdvertisementTests
{
    private static LobbyAdvertisement CreateAdvertisement()
    {
        return new LobbyAdvertisement(LobbyId: Guid.NewGuid(), LobbyName: "Test Lobby",
            GameTypeId: "tictactoe",
            HostDisplayName: "Host",
            TransportId: "litenetlib",
            GamePort: 6767, GameProtocolVersion: 1, ConnectedPlayerCount: 1, MaximumPlayerCount: 2, HasActiveGame: false,
            RequiresPassword: false, AllowsJoining: true, AllowsReconnecting: false, ReconnectablePlayerCount: 0);
    }

    [Fact]
    public void Advertisement_RejectsInvalidPlayerCount()
    {
        var advertisement = CreateAdvertisement() with
            {
                ConnectedPlayerCount = 3,

                MaximumPlayerCount = 2
            };

        Assert.False(advertisement.IsValid());
    }

    [Fact]
    public void Advertisement_RejectsEmptyLobbyId()
    {
        var advertisement = CreateAdvertisement() with
            {
                LobbyId = Guid.Empty
            };

        Assert.False(advertisement.IsValid());
    }

    [Fact]
    public void Advertisement_RejectsInvalidGamePort()
    {
        var advertisement = CreateAdvertisement() with
            {
                GamePort = 65536
            };

        Assert.False(advertisement.IsValid());
    }

    [Fact]
    public void Advertisement_RejectsJoiningActiveGame()
    {
        var advertisement = CreateAdvertisement() with
            {
                HasActiveGame = true,

                AllowsJoining = true
            };

        Assert.False(advertisement.IsValid());
    }

    [Fact]
    public void Advertisement_RejectsInvalidReconnectCount()
    {
        var advertisement = CreateAdvertisement() with
            {
                HasActiveGame = true,

                AllowsJoining = false,

                AllowsReconnecting = true,

                ReconnectablePlayerCount = 5
            };

        Assert.False(advertisement.IsValid());
    }
}
