using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Lobbies.Configuration;

public sealed class LobbyConfiguration
{
    private readonly ReadOnlyCollection<PlayerSlotDefinition> _slots;

    private readonly string? _password;

    public IReadOnlyList<PlayerSlotDefinition> Slots => _slots;

    public int MaxPlayers => _slots.Count;

    public string LobbyName { get; }

    public LobbyVisibility Visibility { get; }

    public bool RequiresPassword => _password is not null;

    public LobbyGameConfiguration? GameConfiguration { get; }

    public LobbyPlayerSelection? PlayerSelection { get; }

    public LobbyConfiguration(
        IEnumerable<PlayerSlotDefinition> slots,
        string lobbyName = "Game Lobby",
        LobbyVisibility visibility = LobbyVisibility.Public,
        string? password = null,
        LobbyGameConfiguration? gameConfiguration = null,
        LobbyPlayerSelection? playerSelection = null)
    {
        if (slots is null)
            throw new ArgumentNullException(nameof(slots));

        if (string.IsNullOrWhiteSpace(lobbyName) || lobbyName.Length > 64)
        {
            throw new ArgumentException("A lobby name must contain between 1 and 64 characters.", nameof(lobbyName));
        }

        if (!Enum.IsDefined(typeof(LobbyVisibility), visibility))
        {
            throw new ArgumentOutOfRangeException(nameof(visibility));
        }

        if (password is not null && (string.IsNullOrWhiteSpace(password) || password.Length > 128))
        {
            throw new ArgumentException("A password must contain between 1 and 128 characters.", nameof(password));
        }

        var copy = new List<PlayerSlotDefinition>(slots);

        if (copy.Count == 0)
        {
            throw new ArgumentException("At least one player slot is required.", nameof(slots));
        }

        if (copy.Exists(slot => slot is null))
        {
            throw new ArgumentException("Slot definitions cannot contain null entries.", nameof(slots));
        }

        var ids = new HashSet<PlayerSlotId>();

        foreach (var slot in copy)
        {
            if (!ids.Add(slot.Id))
            {
                throw new ArgumentException($"Duplicate player slot ID '{slot.Id}'.", nameof(slots));
            }
        }

        if (!copy.Exists(slot => slot.IsRequired))
        {
            throw new ArgumentException("At least one required player slot is needed.", nameof(slots));
        }

        _slots = copy.AsReadOnly();

        LobbyName = lobbyName.Trim();

        Visibility = visibility;

        _password = password;
        if (playerSelection is not null && gameConfiguration is null)
            throw new ArgumentException("Player selection requires a gameplay configuration.", nameof(playerSelection));
        if (playerSelection is { AllowDuplicates: false } && playerSelection.Options.Count < copy.Count)
            throw new ArgumentException("There are not enough distinct selections for all lobby slots.", nameof(playerSelection));

        GameConfiguration = gameConfiguration;
        PlayerSelection = playerSelection;
    }

    internal LobbyConfiguration WithGameSettings(
        IEnumerable<PlayerSlotDefinition> slots,
        LobbyGameConfiguration gameConfiguration,
        LobbyPlayerSelection? playerSelection)
    {
        return new LobbyConfiguration(slots, LobbyName, Visibility, _password, gameConfiguration, playerSelection);
    }

    public bool ValidatePassword(string? password)
    {
        if (!RequiresPassword)
            return true;

        return string.Equals(_password, password, StringComparison.Ordinal);
    }
}
