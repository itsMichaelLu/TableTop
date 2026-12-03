using System;
using System.Linq;
using TableTop.Multiplayer.Hosting;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Multiplayer.Lobbies.Players;
using TableTop.Networking.Protocol;

namespace TableTop.Networking.Discovery;

public static class LobbyAdvertisementFactory
{
    public static LobbyAdvertisement? Create(MultiplayerHost host, string gameTypeId, string transportId, int gamePort)
    {
        if (host is null)
            throw new ArgumentNullException(nameof(host));

        if (host.IsClosed)
            return null;

        var state = host.CaptureLobbyState();

        if (state.Visibility == LobbyVisibility.Private)
            return null;

        var hostPlayer = state.Players.Single(player => player.IsHost);

        var connectedPlayers = state.Players.Count(player => player.Status == LobbyPlayerStatus.Connected);

        var reconnectablePlayers = state.HasActiveGame
            ? state.Players.Count(
                player =>
                    !player.IsHost
                    && player.AssignedSlotId is not null
                    && player.Status
                        == LobbyPlayerStatus.Disconnected)
            : 0;

        var advertisement = new LobbyAdvertisement(
            LobbyId: state.LobbyId,

            LobbyName: state.LobbyName,

            GameTypeId: gameTypeId,

            HostDisplayName: hostPlayer.DisplayName,

            TransportId: transportId,

            GamePort: gamePort,

            GameProtocolVersion:
                MultiplayerProtocol.Version,

            ConnectedPlayerCount: connectedPlayers,

            MaximumPlayerCount: state.Slots.Count,

            HasActiveGame: state.HasActiveGame,

            RequiresPassword: state.RequiresPassword,

            AllowsJoining:
                !state.HasActiveGame
                && state.Players.Count < state.Slots.Count,

            AllowsReconnecting:
                state.HasActiveGame
                && reconnectablePlayers > 0,

            ReconnectablePlayerCount:
                reconnectablePlayers);

        if (!advertisement.IsValid())
        {
            throw new InvalidOperationException("The generated lobby advertisement is invalid.");
        }

        return advertisement;
    }
}
