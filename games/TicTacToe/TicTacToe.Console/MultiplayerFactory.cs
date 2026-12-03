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
using TicTacToe.Multiplayer.Adapters;
using TicTacToe.Persistence;

namespace TicTacToe.ConsoleApp;

internal static class MultiplayerFactory
{
    public static MultiplayerClient CreateClient()
    {
        return new MultiplayerClient(
            ClientId.New(),
            () => new TicTacToeGameController(),
            (controller, mappings) =>
                new TicTacToeMultiplayerAdapter(
                    (TicTacToeGameController)controller,
                    mappings));
    }

    public static MultiplayerMessageSerializer CreateSerializer()
    {
        var registry = new GameDataTypeRegistry();

        TicTacToePersistenceRegistration.Register(registry);

        return new MultiplayerMessageSerializer(
            MultiplayerMessageRegistration.CreateRegistry(),
            registry);
    }

    public static MultiplayerServer CreateServer(
        string displayName,
        string lobbyName,
        LobbyVisibility visibility,
        string? password)
    {
        var configuration = new LobbyConfiguration(
        [
            new PlayerSlotDefinition(
                new PlayerSlotId(0),
                "Player X"),

            new PlayerSlotDefinition(
                new PlayerSlotId(1),
                "Player O")
        ],
        lobbyName,
        visibility,
        password);

        var client = CreateClient();

        var host = new MultiplayerHost(
            configuration,
            displayName,
            client.ClientId,
            () => new TicTacToeGameController(),
            (controller, lobby) =>
                new TicTacToeMultiplayerAdapter(
                    (TicTacToeGameController)controller,
                    lobby));

        return new MultiplayerServer(
            host,
            client,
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