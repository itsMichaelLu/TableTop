using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Configuration;

namespace TableTop.Multiplayer.Tests.Lobbies;

public sealed class LobbyConfigurationTests
{
    private static PlayerSlotDefinition[] CreateSlots()
    {
        return
        [
            new PlayerSlotDefinition(new PlayerSlotId(0), "Player 1"),

            new PlayerSlotDefinition(new PlayerSlotId(1), "Player 2")
        ];
    }

    [Fact]
    public void DefaultConfiguration_IsPublic()
    {
        var configuration = new LobbyConfiguration(CreateSlots());

        Assert.Equal(LobbyVisibility.Public, configuration.Visibility);

        Assert.False(configuration.RequiresPassword);
    }

    [Fact]
    public void Configuration_PreservesLobbyName()
    {
        var configuration = new LobbyConfiguration(CreateSlots(), lobbyName: "Test Lobby");

        Assert.Equal("Test Lobby", configuration.LobbyName);
    }

    [Fact]
    public void Configuration_SupportsPrivateLobby()
    {
        var configuration = new LobbyConfiguration(CreateSlots(), visibility: LobbyVisibility.Private);

        Assert.Equal(LobbyVisibility.Private, configuration.Visibility);
    }

    [Fact]
    public void PasswordProtectedLobby_RequiresPassword()
    {
        var configuration = new LobbyConfiguration(CreateSlots(), password: "secret");

        Assert.True(configuration.RequiresPassword);
    }

    [Fact]
    public void PasswordProtectedLobby_AcceptsCorrectPassword()
    {
        var configuration = new LobbyConfiguration(CreateSlots(), password: "secret");

        Assert.True(configuration.ValidatePassword("secret"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong")]
    [InlineData("SECRET")]
    public void PasswordProtectedLobby_RejectsIncorrectPassword(string? password)
    {
        var configuration = new LobbyConfiguration(CreateSlots(), password: "secret");

        Assert.False(configuration.ValidatePassword(password));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("anything")]
    public void UnprotectedLobby_AcceptsAnyPassword(string? password)
    {
        var configuration = new LobbyConfiguration(CreateSlots());

        Assert.True(configuration.ValidatePassword(password));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Configuration_RejectsInvalidLobbyName(string name)
    {
        Assert.Throws<ArgumentException>(() => new LobbyConfiguration(CreateSlots(), lobbyName: name));
    }

    [Fact]
    public void Configuration_RejectsOversizedLobbyName()
    {
        Assert.Throws<ArgumentException>(() => new LobbyConfiguration(CreateSlots(), lobbyName: new string('a', 65)));
    }

    [Fact]
    public void Configuration_RejectsOversizedPassword()
    {
        Assert.Throws<ArgumentException>(() => new LobbyConfiguration(CreateSlots(), password: new string('a', 129)));
    }

    [Fact]
    public void Configuration_RejectsInvalidVisibility()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new LobbyConfiguration(CreateSlots(), visibility: (LobbyVisibility)999));
    }
}
