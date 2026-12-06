using System;
using System.Collections.Generic;
using System.Linq;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Multiplayer.Lobbies.Players;

namespace TableTop.Multiplayer.Lobbies;

public sealed class Lobby
{
    public Guid Id { get; } = Guid.NewGuid();

    private readonly object _sync = new();

    private readonly Dictionary<LobbyPlayerId, LobbyPlayer> _players = new();
    private readonly Dictionary<ClientId, LobbyPlayerId> _playersByClient = new();
    private readonly Dictionary<PlayerSlotId, LobbyPlayerId> _slotAssignments = new();

    public LobbyConfiguration Configuration { get; private set; }

    public LobbyPlayerId HostPlayerId { get; }

    public long StateVersion { get; private set; }

    public IReadOnlyList<LobbyPlayer> Players
    {
        get
        {
            lock (_sync)
            {
                return Array.AsReadOnly(_players.Values.ToArray());
            }
        }
    }

    public bool CanStart
    {
        get
        {
            lock (_sync)
            {
                return CanStartUnsafe();
            }
        }
    }

    public Lobby(LobbyConfiguration configuration, string hostDisplayName, ClientId hostClientId)
    {
        Configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));

        ValidateDisplayName(hostDisplayName);

        var host = new LobbyPlayer(LobbyPlayerId.New(), hostDisplayName.Trim(), isHost: true, hostClientId);

        HostPlayerId = host.Id;

        _players.Add(host.Id, host);
        _playersByClient.Add(hostClientId, host.Id);

        StateVersion = 1;
    }

    #region Player Membership and Slots

    public LobbyPlayer AddPlayer(string displayName, ClientId clientId)
    {
        ValidateDisplayName(displayName);

        lock (_sync)
        {
            if (_players.Count >= Configuration.MaxPlayers)
            {
                throw new InvalidOperationException("The lobby has no available player capacity.");
            }

            if (_playersByClient.ContainsKey(clientId))
            {
                throw new InvalidOperationException("This client is already connected to the lobby.");
            }

            var player = new LobbyPlayer(LobbyPlayerId.New(), displayName.Trim(), isHost: false, clientId);

            _players.Add(player.Id, player);
            _playersByClient.Add(clientId, player.Id);

            StateVersion++;

            return player;
        }
    }

    public bool RemovePlayer(LobbyPlayerId playerId)
    {
        lock (_sync)
        {
            if (!_players.TryGetValue(playerId, out var player))
                return false;

            if (player.IsHost)
            {
                throw new InvalidOperationException("The host cannot leave without closing the session.");
            }

            if (player.ClientId is { } clientId)
                _playersByClient.Remove(clientId);

            if (player.AssignedSlotId is { } slotId)
                _slotAssignments.Remove(slotId);

            _players.Remove(playerId);

            StateVersion++;

            return true;
        }
    }

    public bool AssignSlot(LobbyPlayerId playerId, PlayerSlotId slotId)
    {
        lock (_sync)
        {
            if (!_players.TryGetValue(playerId, out var player))
                return false;

            if (player.Status != LobbyPlayerStatus.Connected)
                return false;

            if (!Configuration.Slots.Any(slot => slot.Id == slotId))
                return false;

            if (_slotAssignments.TryGetValue(slotId, out var assignedPlayerId) && assignedPlayerId != playerId)
            {
                return false;
            }

            if (player.AssignedSlotId is { } previousSlotId)
            {
                if (previousSlotId == slotId)
                    return true;

                _slotAssignments.Remove(previousSlotId);
            }

            _slotAssignments[slotId] = playerId;
            player.AssignedSlotId = slotId;
            player.SelectionKey = null;
            player.IsReady = false;

            StateVersion++;

            return true;
        }
    }

    public bool ConfirmGameConfiguration(LobbyPlayerId playerId, Guid version)
    {
        lock (_sync)
        {
            if (Configuration.GameConfiguration?.Descriptor.Version != version
                || !_players.TryGetValue(playerId, out var player)
                || player.Status != LobbyPlayerStatus.Connected)
                return false;

            if (player.ConfirmedConfigurationVersion == version)
                return true;

            player.ConfirmedConfigurationVersion = version;
            StateVersion++;
            return true;
        }
    }

    private bool HasConfirmedConfiguration(LobbyPlayer player)
    {
        return Configuration.GameConfiguration is null
            || player.ConfirmedConfigurationVersion == Configuration.GameConfiguration.Descriptor.Version;
    }

    public bool SetPlayerSelection(LobbyPlayerId playerId, Guid configurationVersion, string? selectionKey)
    {
        lock (_sync)
        {
            var selection = Configuration.PlayerSelection;
            if (selection is null || Configuration.GameConfiguration?.Descriptor.Version != configurationVersion
                || !_players.TryGetValue(playerId, out var player) || player.Status != LobbyPlayerStatus.Connected
                || player.AssignedSlotId is null || !HasConfirmedConfiguration(player))
                return false;

            if (selectionKey is not null)
            {
                if (!selection.Options.Contains(selectionKey, StringComparer.Ordinal))
                    return false;
                if (!selection.AllowDuplicates && _players.Values.Any(other => other.Id != playerId && other.SelectionKey == selectionKey))
                    return false;
            }

            if (player.SelectionKey == selectionKey)
                return true;

            player.SelectionKey = selectionKey;
            player.IsReady = false;
            StateVersion++;
            return true;
        }
    }

    private bool HasRequiredSelection(LobbyPlayer player)
    {
        return Configuration.PlayerSelection is null || player.SelectionKey is not null;
    }

    public bool SetReady(LobbyPlayerId playerId, bool isReady)
    {
        lock (_sync)
        {
            if (!_players.TryGetValue(playerId, out var player))
                return false;

            if (player.Status != LobbyPlayerStatus.Connected)
                return false;

            if (isReady && (player.AssignedSlotId is null || !HasConfirmedConfiguration(player) || !HasRequiredSelection(player)))
                return false;

            if (player.IsReady == isReady)
                return true;

            player.IsReady = isReady;

            StateVersion++;

            return true;
        }
    }

    public bool SetDisconnected(LobbyPlayerId playerId)
    {
        lock (_sync)
        {
            if (!_players.TryGetValue(playerId, out var player))
                return false;

            if (player.Status == LobbyPlayerStatus.Disconnected)
                return true;

            if (player.ClientId is { } clientId)
                _playersByClient.Remove(clientId);

            player.ClientId = null;
            player.Status = LobbyPlayerStatus.Disconnected;
            player.IsReady = false;
            player.ConfirmedConfigurationVersion = null;

            StateVersion++;

            return true;
        }
    }

    public bool ReconnectPlayer(LobbyPlayerId playerId, ClientId newClientId)
    {
        lock (_sync)
        {
            if (!_players.TryGetValue(playerId, out var player))
                return false;

            if (player.Status != LobbyPlayerStatus.Disconnected)
                return false;

            if (_playersByClient.ContainsKey(newClientId))
                return false;

            player.ClientId = newClientId;
            player.Status = LobbyPlayerStatus.Connected;
            player.IsReady = false;

            _playersByClient.Add(newClientId, playerId);

            StateVersion++;

            return true;
        }
    }

    #endregion

    #region Player Lookups and Validation

    public LobbyPlayer? GetPlayer(LobbyPlayerId playerId)
    {
        lock (_sync)
        {
            return _players.TryGetValue(playerId, out var player)
                ? player
                : null;
        }
    }

    public LobbyPlayer? GetPlayerByClient(ClientId clientId)
    {
        lock (_sync)
        {
            return _playersByClient.TryGetValue(clientId, out var playerId) && _players.TryGetValue(playerId, out var player)
                    ? player
                    : null;
        }
    }

    public LobbyPlayer? GetPlayerInSlot(PlayerSlotId slotId)
    {
        lock (_sync)
        {
            return _slotAssignments.TryGetValue(slotId, out var playerId) && _players.TryGetValue(playerId, out var player)
                    ? player
                    : null;
        }
    }

    private bool CanStartUnsafe()
    {
        if (_players.Count == 0)
            return false;

        foreach (var slot in Configuration.Slots)
        {
            if (slot.IsRequired && !_slotAssignments.ContainsKey(slot.Id))
            {
                return false;
            }
        }

        foreach (var player in _players.Values)
        {
            if (player.Status != LobbyPlayerStatus.Connected || !player.IsReady || player.AssignedSlotId is null
                || !HasConfirmedConfiguration(player) || !HasRequiredSelection(player))
            {
                return false;
            }
        }

        return true;
    }

    private static void ValidateDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException("A player display name is required.", nameof(displayName));
        }

        if (displayName.Trim().Length > 32)
        {
            throw new ArgumentException("A player display name cannot exceed 32 characters.", nameof(displayName));
        }
    }

    #endregion

    #region Lobby State Management

    internal void UpdateGameSettings(LobbyConfiguration configuration)
    {
        if (configuration is null)
            throw new ArgumentNullException(nameof(configuration));

        lock (_sync)
        {
            if (configuration.GameConfiguration is null
                || configuration.GameConfiguration.Descriptor.Version == Configuration.GameConfiguration?.Descriptor.Version)
                throw new ArgumentException("Updated gameplay settings require a new configuration generation.", nameof(configuration));
            if (_players.Count > configuration.MaxPlayers)
                throw new InvalidOperationException("Remove excess lobby members before reducing the player count.");

            var newSlots = new HashSet<PlayerSlotId>(configuration.Slots.Select(slot => slot.Id));
            foreach (var player in _players.Values)
            {
                if (player.AssignedSlotId is { } slotId && !newSlots.Contains(slotId))
                {
                    _slotAssignments.Remove(slotId);
                    player.AssignedSlotId = null;
                }
                player.IsReady = false;
                player.ConfirmedConfigurationVersion = null;
                player.SelectionKey = null;
            }

            Configuration = configuration;
            StateVersion++;
        }
    }

    public void ResetReadyStates()
    {
        lock (_sync)
        {
            var changed = false;

            foreach (var player in _players.Values)
            {
                if (!player.IsReady)
                    continue;

                player.IsReady = false;
                changed = true;
            }

            if (changed)
                StateVersion++;
        }
    }

    public LobbyState CaptureState()
    {
        lock (_sync)
        {
            var players = _players.Values
                .Select(player => new LobbyPlayerState(
                    player.Id,
                    player.DisplayName,
                    player.IsHost,
                    player.Status,
                    player.IsReady,
                    player.AssignedSlotId)
                {
                    ConfirmedConfigurationVersion = player.ConfirmedConfigurationVersion,
                    SelectionKey = player.SelectionKey
                })
                .ToArray();

            return new LobbyState(Id, StateVersion, HostPlayerId, Configuration.Slots, players, CanStartUnsafe())
            {
                LobbyName = Configuration.LobbyName,

                Visibility = Configuration.Visibility,

                RequiresPassword = Configuration.RequiresPassword,

                GameConfiguration = Configuration.GameConfiguration?.Descriptor,
                PlayerSelection = Configuration.PlayerSelection
            };
        }
    }

    public int RemoveDisconnectedPlayers()
    {
        lock (_sync)
        {
            var disconnectedPlayers = _players.Values
                .Where(player => !player.IsHost && player.Status == LobbyPlayerStatus.Disconnected)
                .Select(player => player.Id)
                .ToArray();

            foreach (var playerId in disconnectedPlayers)
            {
                RemovePlayer(playerId);
            }

            return disconnectedPlayers.Length;
        }
    }

    internal void IncrementStateVersion()
    {
        lock (_sync)
        {
            StateVersion++;
        }
    }

    #endregion

}
