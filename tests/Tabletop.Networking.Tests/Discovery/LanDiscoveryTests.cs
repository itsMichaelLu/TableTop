using TableTop.Networking.Tests.Helpers;
using System.Net;
using TableTop.Networking.Discovery;

namespace TableTop.Networking.Tests.Discovery;

public sealed class LanDiscoveryTests
{
    #region Test Infrastructure

    private static LobbyAdvertisement CreateAdvertisement()
    {
        return new LobbyAdvertisement(LobbyId: Guid.NewGuid(), LobbyName: "Test Lobby",
            GameTypeId: "tictactoe",
            HostDisplayName: "Host",
            TransportId: "litenetlib",
            GamePort: 6767, GameProtocolVersion: 1, ConnectedPlayerCount: 1, MaximumPlayerCount: 2, HasActiveGame: false,
            RequiresPassword: false, AllowsJoining: true, AllowsReconnecting: false, ReconnectablePlayerCount: 0);
    }

    private sealed class TestContext : IDisposable
    {
        public LobbyAdvertisement? Advertisement
        {
            get;
            set;
        } = CreateAdvertisement();

        public LanLobbyAdvertiser Advertiser
        { get; }

        public LanLobbyBrowser Browser
        { get; }

        public TestContext(TimeSpan? expiration = null)
        {
            Advertiser = new LanLobbyAdvertiser(() => Advertisement);

            Advertiser.Start(0);

            Browser = new LanLobbyBrowser(discoveryPort: Advertiser.LocalPort,

                    discoveryInterval:
                        TimeSpan.FromMilliseconds(100),

                    lobbyExpiration:
                        expiration ?? TimeSpan.FromSeconds(2),

                    discoveryAddress:
                        IPAddress.Loopback);

            Browser.Start();
        }

        public void Pump()
        {
            Advertiser.Update();

            Browser.Update();
        }

        public void PumpUntil(Func<bool> condition, int timeoutMilliseconds = 5000)
        {
            TestPolling.PumpUntil(Pump, condition, timeoutMilliseconds, "The expected discovery state was not reached.");
        }

        public void Discover()
        {
            PumpUntil(() => Browser.Lobbies.Count == 1);
        }

        public void PumpFor(int milliseconds)
        {
            TestPolling.PumpFor(Pump, milliseconds);
        }

        public void Dispose()
        {
            Browser.Dispose();

            Advertiser.Dispose();
        }
    }

    #endregion

    #region Discovery Tests

    [Fact]
    public void Discovery_FindsLobby()
    {
        using var context = new TestContext();

        context.Discover();

        var lobby = Assert.Single(context.Browser.Lobbies);

        Assert.Equal(context.Advertisement, lobby.Advertisement);

        Assert.Equal(IPAddress.Loopback, lobby.Address);

        Assert.Equal(6767, lobby.GameEndpoint.Port);
    }

    [Fact]
    public void Discovery_RaisesLobbyAdded()
    {
        using var context = new TestContext();

        var added = new List<DiscoveredLobby>();

        context.Browser.LobbyAdded += added.Add;

        context.Discover();

        Assert.Single(added);

        Assert.Equal(context.Advertisement!.LobbyId, added[0].LobbyId);
    }

    [Fact]
    public void RepeatedDiscovery_DoesNotDuplicateLobby()
    {
        using var context = new TestContext();

        var addedCount = 0;

        context.Browser.LobbyAdded += _ => addedCount++;

        context.Discover();

        context.PumpFor(500);

        Assert.Single(context.Browser.Lobbies);

        Assert.Equal(1, addedCount);
    }

    [Fact]
    public void ChangedAdvertisement_UpdatesLobby()
    {
        using var context = new TestContext();

        context.Discover();

        context.Advertisement = context.Advertisement! with
            {
                ConnectedPlayerCount = 2,

                AllowsJoining = false
            };

        context.PumpUntil(() => context.Browser.Lobbies.Single().Advertisement.ConnectedPlayerCount == 2);

        var lobby = Assert.Single(context.Browser.Lobbies);

        Assert.False(lobby.Advertisement.AllowsJoining);
    }

    [Fact]
    public void ChangedAdvertisement_RaisesLobbyUpdated()
    {
        using var context = new TestContext();

        context.Discover();

        var updates = new List<DiscoveredLobby>();

        context.Browser.LobbyUpdated += updates.Add;

        context.Advertisement = context.Advertisement! with
            {
                LobbyName = "Renamed Lobby"
            };

        context.PumpUntil(() => updates.Count == 1);

        Assert.Equal("Renamed Lobby",
            updates[0].Advertisement.LobbyName);
    }

    [Fact]
    public void UnchangedAdvertisement_DoesNotRaiseUpdate()
    {
        using var context = new TestContext();

        context.Discover();

        var updateCount = 0;

        context.Browser.LobbyUpdated += _ => updateCount++;

        context.PumpFor(500);

        Assert.Equal(0, updateCount);
    }

    [Fact]
    public void StoppedAdvertiser_LobbyExpires()
    {
        using var context = new TestContext(TimeSpan.FromMilliseconds(500));

        context.Discover();

        context.Advertiser.Stop();

        context.PumpUntil(() => context.Browser.Lobbies.Count == 0);
    }

    [Fact]
    public void ExpiredLobby_RaisesLobbyRemoved()
    {
        using var context = new TestContext(TimeSpan.FromMilliseconds(500));

        context.Discover();

        var removed = new List<Guid>();

        context.Browser.LobbyRemoved += removed.Add;

        context.Advertiser.Stop();

        context.PumpUntil(() => removed.Count == 1);

        Assert.Equal(context.Advertisement!.LobbyId, removed[0]);
    }

    [Fact]
    public void PrivateLobby_DoesNotRespond()
    {
        using var context = new TestContext();

        context.Advertisement = null;

        context.PumpFor(500);

        Assert.Empty(context.Browser.Lobbies);
    }

    [Fact]
    public void PublicLobby_BecomesPrivate_Expires()
    {
        using var context = new TestContext(TimeSpan.FromMilliseconds(500));

        context.Discover();

        context.Advertisement = null;

        context.PumpUntil(() => context.Browser.Lobbies.Count == 0);
    }

    [Fact]
    public void ActiveGame_AdvertisesReconnectablePlayers()
    {
        using var context = new TestContext();

        context.Advertisement = context.Advertisement! with
            {
                HasActiveGame = true,

                AllowsJoining = false,

                AllowsReconnecting = true,

                ReconnectablePlayerCount = 1
            };

        context.Discover();

        var advertisement = context.Browser.Lobbies.Single().Advertisement;

        Assert.True(advertisement.HasActiveGame);

        Assert.False(advertisement.AllowsJoining);

        Assert.True(advertisement.AllowsReconnecting);

        Assert.Equal(1, advertisement.ReconnectablePlayerCount);
    }

    [Fact]
    public void PasswordProtectedLobby_AdvertisesPasswordRequirement()
    {
        using var context = new TestContext();

        context.Advertisement = context.Advertisement! with
            {
                RequiresPassword = true
            };

        context.Discover();

        Assert.True(context.Browser.Lobbies.Single().Advertisement.RequiresPassword);
    }

    [Fact]
    public void InvalidAdvertisement_IsNotPublished()
    {
        using var context = new TestContext();

        context.Advertisement = context.Advertisement! with
            {
                GamePort = 0
            };

        context.PumpFor(500);

        Assert.Empty(context.Browser.Lobbies);
    }

    [Fact]
    public void BrowserStop_ClearsDiscoveredLobbies()
    {
        using var context = new TestContext();

        context.Discover();

        context.Browser.Stop();

        Assert.False(context.Browser.IsRunning);

        Assert.Empty(context.Browser.Lobbies);
    }

    [Fact]
    public void BrowserRestart_CanDiscoverAgain()
    {
        using var context = new TestContext();

        context.Discover();

        context.Browser.Stop();

        context.Browser.Start();

        context.Discover();

        Assert.Single(context.Browser.Lobbies);
    }

    #endregion
}
