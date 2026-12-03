using System;
using System.Collections.Generic;
using ChineseCheckers.Multiplayer.Adapters;
using ChineseCheckers.Persistence;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Hosting;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Networking.Clients;
using TableTop.Networking.LiteNetLib;
using TableTop.Networking.Protocol;
using TableTop.Networking.Serialization;
using TableTop.Networking.Servers;
using TableTop.Persistence.Serialization;

namespace ChineseCheckers.Multiplayer;

public static class ChineseCheckersMultiplayerFactory
{
    public const string GameTypeId = "chinesecheckers";

    public const string TransportId = "litenetlib";

    public static MultiplayerClient CreateClient()
    {
        return new MultiplayerClient(
            ClientId.New(),
            () => new ChineseCheckersGameController(),
            (controller, mappings) =>
                new ChineseCheckersMultiplayerAdapter(
                    (ChineseCheckersGameController)controller,
                    mappings));
    }

    public static MultiplayerMessageSerializer CreateSerializer()
    {
        var registry = new GameDataTypeRegistry();

        ChineseCheckersPersistenceRegistration.Register(registry);

        return new MultiplayerMessageSerializer(
            MultiplayerMessageRegistration.CreateRegistry(),
            registry);
    }

    public static MultiplayerServer CreateServer(
        ChineseCheckersConfiguration gameConfiguration,
        string hostDisplayName,
        string lobbyName = "Chinese Checkers Lobby",
        LobbyVisibility visibility = LobbyVisibility.Public,
        string? password = null)
    {
        if (gameConfiguration is null)
            throw new ArgumentNullException(nameof(gameConfiguration));

        var localClient = CreateClient();

        var slots = new List<PlayerSlotDefinition>(
            gameConfiguration.PlayerCount);

        for (var i = 0; i < gameConfiguration.PlayerCount; i++)
        {
            slots.Add(new PlayerSlotDefinition(
                new PlayerSlotId(i),
                $"Player {i + 1}"));
        }

        var lobbyConfiguration = new LobbyConfiguration(
            slots,
            lobbyName,
            visibility,
            password);

        var host = new MultiplayerHost(
            lobbyConfiguration,
            hostDisplayName,
            localClient.ClientId,
            () => new ChineseCheckersGameController(gameConfiguration),
            (controller, lobby) =>
                new ChineseCheckersMultiplayerAdapter(
                    (ChineseCheckersGameController)controller,
                    lobby));

        return new MultiplayerServer(
            host,
            localClient,
            CreateSerializer(),
            new LiteNetLibHostTransport());
    }

    public static NetworkedGameClient CreateNetworkedClient()
    {
        return new NetworkedGameClient(
            CreateClient(),
            CreateSerializer(),
            new LiteNetLibClientTransport());
    }
}
