using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
using TableTop.Multiplayer.Adapters;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Lobbies.Players;
using SimpleRace.Actions;

namespace SimpleRace.Multiplayer.Adapters;

public sealed class SimpleRaceMultiplayerAdapter
    : IGameMultiplayerAdapter
{
    private readonly ReadOnlyDictionary<LobbyPlayerId, PlayerId>
        _playerMappings;

    public IReadOnlyDictionary<LobbyPlayerId, PlayerId>
        PlayerMappings => _playerMappings;

    public SimpleRaceMultiplayerAdapter(
        SimpleRaceGameController controller,
        Lobby lobby)
        : this(
            controller,
            CreateMappings(controller, lobby))
    {
    }

    public SimpleRaceMultiplayerAdapter(
        SimpleRaceGameController controller,
        IReadOnlyList<GamePlayerMapping> playerMappings)
    {
        if (controller is null)
            throw new ArgumentNullException(nameof(controller));

        if (playerMappings is null)
            throw new ArgumentNullException(nameof(playerMappings));

        if (playerMappings.Count
            != controller.Configuration.PlayerCount)
        {
            throw new ArgumentException(
                "The player mapping count does not match " +
                "the game configuration.",
                nameof(playerMappings));
        }

        var gamePlayers = new HashSet<PlayerId>(
            controller.PlayerOrder);

        var assignedPlayers = new HashSet<PlayerId>();

        var mappings =
            new Dictionary<LobbyPlayerId, PlayerId>();

        foreach (var mapping in playerMappings)
        {
            if (!gamePlayers.Contains(mapping.PlayerId))
            {
                throw new ArgumentException(
                    "The mapping references an unknown game player.",
                    nameof(playerMappings));
            }

            if (!assignedPlayers.Add(mapping.PlayerId))
            {
                throw new ArgumentException(
                    "A game player cannot have multiple mappings.",
                    nameof(playerMappings));
            }

            if (!mappings.TryAdd(
                    mapping.LobbyPlayerId,
                    mapping.PlayerId))
            {
                throw new ArgumentException(
                    "A lobby player cannot have multiple mappings.",
                    nameof(playerMappings));
            }
        }

        _playerMappings =
            new ReadOnlyDictionary<LobbyPlayerId, PlayerId>(
                mappings);
    }

    private static IReadOnlyList<GamePlayerMapping>
        CreateMappings(
            SimpleRaceGameController controller,
            Lobby lobby)
    {
        if (controller is null)
            throw new ArgumentNullException(nameof(controller));

        if (lobby is null)
            throw new ArgumentNullException(nameof(lobby));

        var slots = lobby.Configuration.Slots;

        if (slots.Count != controller.PlayerOrder.Count)
        {
            throw new ArgumentException(
                "The lobby slot count does not match " +
                "the game player count.",
                nameof(lobby));
        }

        var mappings = new List<GamePlayerMapping>(
            slots.Count);

        for (var i = 0; i < slots.Count; i++)
        {
            var player = lobby.GetPlayerInSlot(
                slots[i].Id);

            if (player is null)
            {
                throw new InvalidOperationException(
                    "Every race player slot must be assigned.");
            }

            if (player.Status != LobbyPlayerStatus.Connected)
            {
                throw new InvalidOperationException(
                    "Every race player must be connected.");
            }

            mappings.Add(new GamePlayerMapping(
                player.Id,
                controller.PlayerOrder[i]));
        }

        return mappings.AsReadOnly();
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
            errorMessage =
                "This lobby player is not assigned to the game.";

            return false;
        }

        if (action.ActorPlayerId != expectedPlayerId)
        {
            errorMessage =
                "A player cannot submit an action " +
                "for another player.";

            return false;
        }

        if (action is not RollDiceAction)
        {
            errorMessage =
                "Only dice roll requests can be submitted.";

            return false;
        }

        errorMessage = null;

        return true;
    }

    public GameAction CreateAction(
        GameActionData actionData)
    {
        if (actionData is null)
            throw new ArgumentNullException(nameof(actionData));

        var playerId = actionData.ActorPlayerId
            ?? throw new InvalidGameActionDataException(
                "A race action requires an acting player.");

        if (actionData.Version != 1)
        {
            throw new InvalidGameActionDataException(
                "Unsupported race action version.");
        }

        return actionData switch
        {
            RollDiceActionData =>
                new RollDiceAction(playerId),

            DiceRolledActionData rolled =>
                new DiceRolledAction(
                    playerId,
                    rolled.DiceResult),

            _ => throw new InvalidGameActionDataException(
                $"Unsupported action data type " +
                $"'{actionData.GetType().Name}'.")
        };
    }
}