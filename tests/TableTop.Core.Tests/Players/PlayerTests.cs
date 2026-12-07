using TableTop.Core.Identifiers;
using TableTop.Core.Players;
using TableTop.Core.State;
using Xunit;

namespace TableTop.Core.Tests.Players;

public class PlayerTests
{
    [Fact]
    public void AddPlayer_RegistersPlayer()
    {
        var state = new GameState();
        var player = new Player(new PlayerId(1));

        Assert.True(state.AddPlayer(player));
        Assert.Equal(1, state.PlayerCount);
    }

    [Fact]
    public void AddPlayer_DuplicateId_ReturnsFalse()
    {
        var state = new GameState();

        var first = new Player(new PlayerId(1));
        var second = new Player(new PlayerId(1));

        Assert.True(state.AddPlayer(first));
        Assert.False(state.AddPlayer(second));

        Assert.Equal(1, state.PlayerCount);
    }

    [Fact]
    public void TryGetPlayer_RegisteredPlayer_ReturnsPlayer()
    {
        var state = new GameState();
        var player = new Player(new PlayerId(1));

        state.AddPlayer(player);

        Assert.True(state.TryGetPlayer(player.Id, out var result));
        Assert.Same(player, result);
    }

    [Fact]
    public void TryGetPlayer_UnregisteredPlayer_ReturnsFalse()
    {
        var state = new GameState();

        Assert.False(state.TryGetPlayer(new PlayerId(99), out var result));

        Assert.Null(result);
    }

    [Fact]
    public void AddPlayer_NullPlayer_Throws()
    {
        var state = new GameState();

        Assert.Throws<System.ArgumentNullException>(() => state.AddPlayer(null!));
    }
}
