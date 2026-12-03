using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
using TableTop.Multiplayer.Adapters;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Lobbies.Players;
using TicTacToe;
using TicTacToe.Actions;

namespace TicTacToe.Multiplayer.Adapters;

public sealed class TicTacToeMultiplayerAdapter : IGameMultiplayerAdapter
{
    private readonly ReadOnlyDictionary<LobbyPlayerId, PlayerId>
        _playerMappings;

    public IReadOnlyDictionary<LobbyPlayerId, PlayerId> PlayerMappings
        => _playerMappings;


    public TicTacToeMultiplayerAdapter(
    TicTacToeGameController controller,
    IReadOnlyList<GamePlayerMapping> playerMappings)
    {
        if (controller is null)
            throw new ArgumentNullException(nameof(controller));

        if (playerMappings is null)
            throw new ArgumentNullException(nameof(playerMappings));

        if (playerMappings.Count != 2)
        {
            throw new ArgumentException(
                "TicTacToe requires exactly two player mappings.",
                nameof(playerMappings));
        }

        var mappings =
            new Dictionary<LobbyPlayerId, PlayerId>();

        var assignedPlayers = new HashSet<PlayerId>();

        foreach (var mapping in playerMappings)
        {
            if (mapping.PlayerId != controller.PlayerOneId
                && mapping.PlayerId != controller.PlayerTwoId)
            {
                throw new ArgumentException(
                    "The mapping references an unknown game player.",
                    nameof(playerMappings));
            }

            if (mappings.ContainsKey(mapping.LobbyPlayerId))
            {
                throw new ArgumentException(
                    "A lobby player cannot have multiple mappings.",
                    nameof(playerMappings));
            }

            if (!assignedPlayers.Add(mapping.PlayerId))
            {
                throw new ArgumentException(
                    "A game player cannot have multiple lobby players.",
                    nameof(playerMappings));
            }

            mappings.Add(
                mapping.LobbyPlayerId,
                mapping.PlayerId);
        }

        _playerMappings =
            new ReadOnlyDictionary<LobbyPlayerId, PlayerId>(
                mappings);
    }

    public TicTacToeMultiplayerAdapter(
        TicTacToeGameController controller,
        Lobby lobby)
    {
        if (controller is null)
            throw new ArgumentNullException(nameof(controller));

        if (lobby is null)
            throw new ArgumentNullException(nameof(lobby));

        var slots = lobby.Configuration.Slots;

        if (slots.Count != 2)
        {
            throw new ArgumentException(
                "TicTacToe requires exactly two player slots.",
                nameof(lobby));
        }

        var firstPlayer = lobby.GetPlayerInSlot(slots[0].Id);
        var secondPlayer = lobby.GetPlayerInSlot(slots[1].Id);

        if (firstPlayer is null || secondPlayer is null)
        {
            throw new InvalidOperationException(
                "Both TicTacToe player slots must be assigned.");
        }

        if (firstPlayer.Status != LobbyPlayerStatus.Connected
            || secondPlayer.Status != LobbyPlayerStatus.Connected)
        {
            throw new InvalidOperationException(
                "Both TicTacToe players must be connected.");
        }

        if (firstPlayer.Id == secondPlayer.Id)
        {
            throw new InvalidOperationException(
                "A lobby player cannot occupy both TicTacToe slots.");
        }

        var mappings = new Dictionary<LobbyPlayerId, PlayerId>
        {
            [firstPlayer.Id] = controller.PlayerOneId,
            [secondPlayer.Id] = controller.PlayerTwoId
        };

        _playerMappings = new ReadOnlyDictionary<LobbyPlayerId, PlayerId>(
            mappings);
    }

    public bool TryGetGamePlayerId(
        LobbyPlayerId lobbyPlayerId,
        out PlayerId playerId)
    {
        return _playerMappings.TryGetValue(
            lobbyPlayerId,
            out playerId);
    }

    public bool CanPlayerSubmitAction(
        LobbyPlayerId lobbyPlayerId,
        GameAction action,
        out string? errorMessage)
    {
        if (action is null)
            throw new ArgumentNullException(nameof(action));

        if (!_playerMappings.TryGetValue(
                lobbyPlayerId,
                out var expectedPlayerId))
        {
            errorMessage = "This lobby player is not assigned to the game.";
            return false;
        }

        if (action.ActorPlayerId is not { } actorPlayerId)
        {
            errorMessage = "An acting player is required.";
            return false;
        }

        if (actorPlayerId != expectedPlayerId)
        {
            errorMessage = "A player cannot submit an action for another player.";
            return false;
        }

        errorMessage = null;
        return true;
    }

    public GameAction CreateAction(GameActionData actionData)
    {
        if (actionData is null)
            throw new ArgumentNullException(nameof(actionData));

        return actionData switch
        {
            PlaceMarkActionData data => new PlaceMarkAction(
                data.ActorPlayerId
                    ?? throw new InvalidGameActionDataException(
                        "A TicTacToe action must have an acting player."),
                data.PositionId),

            _ => throw new InvalidGameActionDataException(
                $"Unsupported action data type '{actionData.GetType().Name}'.")
        };
    }
}