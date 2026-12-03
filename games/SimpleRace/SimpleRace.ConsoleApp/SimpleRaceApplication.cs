using SimpleRace.Actions;
using TableTop.ConsoleApp.Input;
using TableTop.Core;

namespace SimpleRace.ConsoleApp;

internal sealed class SimpleRaceApplication
{
    public void Run()
    {
        Console.Clear();

        var playerCount = ConsolePrompts.ReadInteger(
            "Number of players",
            2,
            SimpleRaceConfiguration.MinimumPlayerCount,
            SimpleRaceConfiguration.MaximumPlayerCount);

        var names = new string[playerCount];

        for (var i = 0; i < playerCount; i++)
        {
            names[i] = ConsolePrompts.ReadRequired(
                $"Player {i + 1} name",
                $"Player {i + 1}");
        }

        var game = new SimpleRaceGameController(
            new SimpleRaceConfiguration(playerCount));

        game.Start();

        string? status = null;

        while (true)
        {
            Console.Clear();

            Console.WriteLine(
                "========== SIMPLE RACE ==========");

            Console.WriteLine();

            Console.Write(
                SimpleRaceBoardRenderer.Build(game));

            Console.WriteLine();

            for (var i = 0; i < playerCount; i++)
            {
                var playerId = game.PlayerOrder[i];

                Console.WriteLine(
                    $"{i + 1}. {names[i]}: " +
                    $"Position {game.GetPiecePosition(playerId).ToInt()}");
            }

            Console.WriteLine();

            Console.WriteLine(
                $"Last dice result: " +
                $"{game.LastDiceResult?.ToString() ?? "-"}");

            Console.WriteLine(
                $"Revision: {game.Revision}");

            if (!string.IsNullOrEmpty(status))
                Console.WriteLine(status);

            Console.WriteLine();

            if (game.Status == GameStatus.Finished)
            {
                var winnerIndex = game.PlayerOrder
                    .ToList()
                    .IndexOf(game.WinnerPlayerId!.Value);

                Console.WriteLine(
                    $"{names[winnerIndex]} wins!");

                Console.WriteLine();
                Console.WriteLine("1. Rematch");
                Console.WriteLine("0. Back");
                Console.Write("> ");

                var choice = Console.ReadLine()?.Trim();

                if (choice is "0" or null)
                    return;

                if (choice == "1")
                {
                    game.Rematch();
                    status = null;
                }

                continue;
            }

            var currentPlayer =
                game.Turns.CurrentPlayerId!.Value;

            var currentIndex = game.PlayerOrder
                .ToList()
                .IndexOf(currentPlayer);

            Console.WriteLine(
                $"Current turn: {names[currentIndex]}");

            Console.WriteLine(
                "Press Enter to roll, or Q to leave.");

            Console.Write("> ");

            var command = Console.ReadLine()?.Trim();

            if (command is null
                || command.Equals(
                    "q",
                    StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (command.Length != 0
                && !command.Equals(
                    "roll",
                    StringComparison.OrdinalIgnoreCase))
            {
                status = "Unknown command.";
                continue;
            }

            var result = game.TryExecuteAction(
                new RollDiceAction(currentPlayer));

            status = result.IsSuccess
                ? $"{names[currentIndex]} rolled " +
                  $"{game.LastDiceResult}."
                : result.ErrorMessage;
        }
    }
}