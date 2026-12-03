using ChineseCheckers.Multiplayer;
using TableTop.ConsoleApp.Input;
using TableTop.ConsoleApp.Multiplayer;

namespace ChineseCheckers.ConsoleApp;

internal sealed class MainMenu
{
    public void Run()
    {
        while (true)
        {
            Console.Clear();

            Console.WriteLine("========== CHINESE CHECKERS ==========");
            Console.WriteLine();
            Console.WriteLine("1. Local game");
            Console.WriteLine("2. Load game");
            Console.WriteLine("3. Multiplayer");
            Console.WriteLine("0. Exit");
            Console.WriteLine();
            Console.Write("> ");

            switch (Console.ReadLine()?.Trim())
            {
                case "1":
                    new ChineseCheckersApplication().Run();
                    break;

                case "2":
                    new ChineseCheckersApplication().LoadAndRun();
                    break;

                case "3":
                    CreateMultiplayerApplication().Run();
                    break;

                case "0":
                case null:
                    return;
            }
        }
    }

    private static MultiplayerApplication CreateMultiplayerApplication()
    {
        return new MultiplayerApplication(
            ChineseCheckersMultiplayerFactory.GameTypeId,

            ChineseCheckersMultiplayerFactory.TransportId,

            "Chinese Checkers Lobby",

            (displayName, lobbyName, visibility, password) =>
            {
                var playerCount = ConsolePrompts.ReadInteger(
                    "Number of players",
                    2,
                    ChineseCheckersConfiguration.MinimumPlayerCount,
                    ChineseCheckersConfiguration.MaximumPlayerCount);

                var armDepth = ConsolePrompts.ReadInteger(
                    "Board arm depth",
                    ChineseCheckersConfiguration.DefaultArmDepth,
                    ChineseCheckersConfiguration.MinimumArmDepth,
                    ChineseCheckersConfiguration.MaximumArmDepth);

                var configuration = new ChineseCheckersConfiguration(
                    playerCount,
                    armDepth);

                return ChineseCheckersMultiplayerFactory.CreateServer(
                    configuration,
                    displayName,
                    lobbyName,
                    visibility,
                    password);
            },

            ChineseCheckersMultiplayerFactory.CreateNetworkedClient,

            (client, send, submitAction) =>
                new ChineseCheckersMultiplayerScreen(
                    client,
                    send,
                    submitAction));
    }
}
