using TableTop.ConsoleApp.Input;
using TableTop.ConsoleApp.Multiplayer;
using SimpleRace.Multiplayer;

namespace SimpleRace.ConsoleApp;

internal sealed class MainMenu
{
    public void Run()
    {
        while (true)
        {
            Console.Clear();

            Console.WriteLine(
                "========== SIMPLE RACE ==========");

            Console.WriteLine();
            Console.WriteLine("1. Local game");
            Console.WriteLine("2. Multiplayer");
            Console.WriteLine("0. Exit");
            Console.WriteLine();
            Console.Write("> ");

            switch (Console.ReadLine()?.Trim())
            {
                case "1":
                    new SimpleRaceApplication().Run();
                    break;

                case "2":
                    CreateMultiplayerApplication().Run();
                    break;

                case "0":
                case null:
                    return;
            }
        }
    }

    private static MultiplayerApplication
        CreateMultiplayerApplication()
    {
        return new MultiplayerApplication(
            SimpleRaceMultiplayerFactory.GameTypeId,

            SimpleRaceMultiplayerFactory.TransportId,

            "Simple Race Lobby",

            (displayName, lobbyName, visibility, password) =>
            {
                var playerCount =
                    ConsolePrompts.ReadInteger(
                        "Number of players",
                        4,
                        SimpleRaceConfiguration.MinimumPlayerCount,
                        SimpleRaceConfiguration.MaximumPlayerCount);

                return SimpleRaceMultiplayerFactory.CreateServer(
                    new SimpleRaceConfiguration(playerCount),
                    displayName,
                    lobbyName,
                    visibility,
                    password);
            },

            SimpleRaceMultiplayerFactory
                .CreateNetworkedClient,

            (client, send, submitAction) =>
                new SimpleRaceMultiplayerScreen(
                    client,
                    send,
                    submitAction));
    }
}