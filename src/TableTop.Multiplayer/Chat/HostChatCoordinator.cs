using System;
using System.Collections.Generic;
using System.Diagnostics;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Sessions;

namespace TableTop.Multiplayer.Chat;

public sealed class HostChatCoordinator
{
    public const int MaximumMessageLength = 500;

    private readonly SessionManager _sessionManager;

    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private readonly Dictionary<LobbyPlayerId, long>
        _lastMessageTimes = new();

    private long _sequence;

    public TimeSpan MinimumMessageInterval { get; }

    public HostChatCoordinator(SessionManager sessionManager, TimeSpan? minimumMessageInterval = null)
    {
        _sessionManager = sessionManager ?? throw new ArgumentNullException(nameof(sessionManager));

        MinimumMessageInterval = minimumMessageInterval ?? TimeSpan.FromMilliseconds(250);

        if (MinimumMessageInterval < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumMessageInterval));
        }
    }

    public LobbyChatResult ReceiveRequest(ClientId clientId, LobbyChatRequest request)
    {
        if (request is null)
            throw new ArgumentNullException(nameof(request));

        var lobby = _sessionManager.Lobby;

        if (request.LobbyId != lobby.Id)
        {
            return LobbyChatResult.Failure("The message belongs to a different lobby.");
        }

        var player = lobby.GetPlayerByClient(clientId);

        if (player is null)
        {
            return LobbyChatResult.Failure("The client is not a lobby member.");
        }

        if (_sessionManager.HasActiveGame)
        {
            return LobbyChatResult.Failure("Lobby chat is unavailable during an active game.");
        }

        if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > MaximumMessageLength)
        {
            return LobbyChatResult.Failure($"Messages must contain between 1 and " + $"{MaximumMessageLength} characters.");
        }

        var now = _clock.ElapsedMilliseconds;

        if (_lastMessageTimes.TryGetValue(player.Id, out var previous) && now - previous < MinimumMessageInterval.TotalMilliseconds)
        {
            return LobbyChatResult.Failure("Messages are being sent too quickly.");
        }

        _lastMessageTimes[player.Id] = now;

        var message = new LobbyChatMessage(
            lobby.Id,
            ++_sequence,
            player.Id,
            player.DisplayName,
            request.Text.Trim(),
            DateTimeOffset.UtcNow);

        return LobbyChatResult.Success(message);
    }

    public void RemoveDepartedPlayers()
    {
        var removedPlayers = new List<LobbyPlayerId>();

        foreach (var playerId in _lastMessageTimes.Keys)
        {
            if (_sessionManager.Lobby.GetPlayer(playerId) is null)
            {
                removedPlayers.Add(playerId);
            }
        }

        foreach (var playerId in removedPlayers)
        {
            _lastMessageTimes.Remove(playerId);
        }
    }
}
