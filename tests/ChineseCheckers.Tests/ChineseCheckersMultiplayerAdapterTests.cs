using ChineseCheckers.Actions;
using ChineseCheckers.Multiplayer.Adapters;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
using TableTop.Multiplayer.Adapters;
using TableTop.Multiplayer.Identifiers;

namespace ChineseCheckers.Tests;

public sealed class ChineseCheckersMultiplayerAdapterTests
{
    private static ChineseCheckersGameController CreateGame(
        int playerCount = 2)
    {
        var game = new ChineseCheckersGameController(
            new ChineseCheckersConfiguration(playerCount, 2));

        game.Start();

        return game;
    }

    private static GamePlayerMapping[] CreateMappings(
        ChineseCheckersGameController game)
    {
        return game.PlayerOrder
            .Select(playerId => new GamePlayerMapping(
                new LobbyPlayerId(Guid.NewGuid()),
                playerId))
            .ToArray();
    }

    private static MovePieceAction CreateLegalMove(
        ChineseCheckersGameController game)
    {
        var playerId = game.Turns.CurrentPlayerId!.Value;

        foreach (var piece in game.GetPieces(playerId))
        {
            var destinations = game.GetLegalMoveDestinations(piece);

            if (destinations.Count > 0)
            {
                return new MovePieceAction(
                    playerId,
                    piece.Id,
                    new[] { destinations[0] });
            }
        }

        throw new InvalidOperationException("No legal step found.");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void PlayerMappings_AllSupportedPlayerCounts(int playerCount)
    {
        var game = CreateGame(playerCount);
        var mappings = CreateMappings(game);

        var adapter = new ChineseCheckersMultiplayerAdapter(
            game, mappings);

        Assert.Equal(playerCount, adapter.PlayerMappings.Count);

        foreach (var mapping in mappings)
        {
            Assert.True(adapter.TryGetGamePlayerId(
                mapping.LobbyPlayerId,
                out var playerId));

            Assert.Equal(mapping.PlayerId, playerId);
        }
    }

    [Fact]
    public void PlayerMappings_IncorrectCount_Throws()
    {
        var game = CreateGame();
        var mappings = CreateMappings(game);

        Assert.Throws<ArgumentException>(() =>
            new ChineseCheckersMultiplayerAdapter(
                game,
                mappings.Take(1).ToArray()));
    }

    [Fact]
    public void PlayerMappings_DuplicateLobbyPlayer_Throws()
    {
        var game = CreateGame();
        var mappings = CreateMappings(game);

        mappings[1] = new GamePlayerMapping(
            mappings[0].LobbyPlayerId,
            mappings[1].PlayerId);

        Assert.Throws<ArgumentException>(() =>
            new ChineseCheckersMultiplayerAdapter(game, mappings));
    }

    [Fact]
    public void PlayerMappings_DuplicateGamePlayer_Throws()
    {
        var game = CreateGame();
        var mappings = CreateMappings(game);

        mappings[1] = new GamePlayerMapping(
            mappings[1].LobbyPlayerId,
            mappings[0].PlayerId);

        Assert.Throws<ArgumentException>(() =>
            new ChineseCheckersMultiplayerAdapter(game, mappings));
    }

    [Fact]
    public void PlayerMappings_UnknownGamePlayer_Throws()
    {
        var game = CreateGame();
        var mappings = CreateMappings(game);

        mappings[1] = new GamePlayerMapping(
            mappings[1].LobbyPlayerId,
            new PlayerId(999));

        Assert.Throws<ArgumentException>(() =>
            new ChineseCheckersMultiplayerAdapter(game, mappings));
    }

    [Fact]
    public void PlayerMappings_UnknownLobbyPlayer_ReturnsFalse()
    {
        var game = CreateGame();

        var adapter = new ChineseCheckersMultiplayerAdapter(
            game, CreateMappings(game));

        Assert.False(adapter.TryGetGamePlayerId(
            new LobbyPlayerId(Guid.NewGuid()), out _));
    }

    [Fact]
    public void PlayerMappings_ModifyingSourceDoesNotModifyAdapter()
    {
        var game = CreateGame();
        var mappings = CreateMappings(game);

        var original = mappings[0];

        var adapter = new ChineseCheckersMultiplayerAdapter(
            game, mappings);

        mappings[0] = new GamePlayerMapping(
            new LobbyPlayerId(Guid.NewGuid()),
            new PlayerId(999));

        Assert.True(adapter.TryGetGamePlayerId(
            original.LobbyPlayerId,
            out var playerId));

        Assert.Equal(original.PlayerId, playerId);
    }

    [Fact]
    public void CreateAction_MovePiece_PreservesCompletePath()
    {
        var game = CreateGame();

        var adapter = new ChineseCheckersMultiplayerAdapter(
            game, CreateMappings(game));

        var data = new MovePieceActionData(
            game.PlayerOrder[0],
            game.GetPieces(game.PlayerOrder[0])[0].Id,
            new[]
            {
                new PositionId(4),
                new PositionId(6),
                new PositionId(4)
            });

        var action = Assert.IsType<MovePieceAction>(
            adapter.CreateAction(data));

        Assert.Equal(data, action.ToData());
        Assert.Equal(data.PieceId, action.PieceId);
        Assert.Equal(data.Path.ToArray(), action.Path.ToArray());

        Assert.True(action.CanBeRequested);
        Assert.True(action.SupportsPrediction);
        Assert.False(action.RequiresResolution);
    }

    [Fact]
    public void CreateAction_PassTurn_PreservesActor()
    {
        var game = CreateGame();

        var adapter = new ChineseCheckersMultiplayerAdapter(
            game, CreateMappings(game));

        var data = new PassTurnActionData(game.PlayerOrder[0]);

        var action = Assert.IsType<PassTurnAction>(
            adapter.CreateAction(data));

        Assert.Equal(data, action.ToData());
        Assert.True(action.SupportsPrediction);
    }

    [Fact]
    public void Permissions_OwnAction_IsAllowed()
    {
        var game = CreateGame();
        var mappings = CreateMappings(game);

        var adapter = new ChineseCheckersMultiplayerAdapter(
            game, mappings);

        var action = CreateLegalMove(game);

        Assert.True(adapter.CanPlayerSubmitAction(
            mappings[0].LobbyPlayerId,
            action,
            out var error));

        Assert.Null(error);
    }

    [Fact]
    public void Permissions_ImpersonatingAnotherPlayer_IsRejected()
    {
        var game = CreateGame();
        var mappings = CreateMappings(game);

        var adapter = new ChineseCheckersMultiplayerAdapter(
            game, mappings);

        var action = CreateLegalMove(game);

        Assert.False(adapter.CanPlayerSubmitAction(
            mappings[1].LobbyPlayerId,
            action,
            out var error));

        Assert.NotNull(error);
        Assert.Equal(0L, game.Revision);
    }

    [Fact]
    public void Permissions_UnknownLobbyPlayer_IsRejected()
    {
        var game = CreateGame();

        var adapter = new ChineseCheckersMultiplayerAdapter(
            game, CreateMappings(game));

        Assert.False(adapter.CanPlayerSubmitAction(
            new LobbyPlayerId(Guid.NewGuid()),
            CreateLegalMove(game),
            out var error));

        Assert.NotNull(error);
    }

    [Fact]
    public void Permissions_GameRulesRemainControllerResponsibility()
    {
        var game = CreateGame();
        var mappings = CreateMappings(game);

        var adapter = new ChineseCheckersMultiplayerAdapter(
            game, mappings);

        var action = new PassTurnAction(game.PlayerOrder[0]);

        // The participant is allowed to act as this player.
        Assert.True(adapter.CanPlayerSubmitAction(
            mappings[0].LobbyPlayerId,
            action,
            out _));

        // But passing is illegal while legal moves exist.
        Assert.False(game.TryValidateAction(action).IsSuccess);
        Assert.Equal(0L, game.Revision);
    }

    private sealed record UnsupportedActionData(PlayerId PlayerId)
        : GameActionData("unsupported.action", 1, PlayerId);

    [Fact]
    public void CreateAction_UnsupportedData_Throws()
    {
        var game = CreateGame();

        var adapter = new ChineseCheckersMultiplayerAdapter(
            game, CreateMappings(game));

        Assert.Throws<InvalidGameActionDataException>(() =>
            adapter.CreateAction(
                new UnsupportedActionData(game.PlayerOrder[0])));
    }
}
