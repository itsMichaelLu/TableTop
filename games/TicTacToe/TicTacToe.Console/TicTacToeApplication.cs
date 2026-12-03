
using TableTop.Core.Identifiers;
using TicTacToe.Actions;

namespace TicTacToe.ConsoleApp;

public sealed class TicTacToeApplication
{
    private string _playerOneName = "Player 1";
    private string _playerTwoName = "Player 2";

    private int _playerOneWins;
    private int _playerTwoWins;
    private int _draws;

    public void Run()
    {
        var game = new TicTacToeGameController();

        DisplayTitle();
        GetPlayerNames();

        game.Start();

        while (true)
        {
            if (!PlayGame(game))
                break;

            UpdateScore(game);
            DisplayResult(game);
            DisplayScore();

            if (!PromptPlayAgain())
                break;

            game.Rematch();

            Console.Clear();
            DisplayTitle();
        }

        Console.WriteLine();
        Console.WriteLine("Thanks for playing!");
    }

    private void GetPlayerNames()
    {
        Console.WriteLine("Enter player names.");
        Console.WriteLine();

        _playerOneName = ReadPlayerName("Player X");
        _playerTwoName = ReadPlayerName("Player O");

        Console.Clear();
        DisplayTitle();
    }

    private static string ReadPlayerName(string playerLabel)
    {
        while (true)
        {
            Console.Write($"{playerLabel} name: ");

            var name = Console.ReadLine()?.Trim();

            if (!string.IsNullOrWhiteSpace(name))
                return name;

            Console.WriteLine("Please enter a name.");
        }
    }

    private bool PlayGame(TicTacToeGameController game)
    {
        while (game.WinnerPlayerId is null && !game.IsDraw)
        {
            DisplayBoard(game);

            var currentPlayerId = game.Turns.CurrentPlayerId
                ?? throw new InvalidOperationException("No active player.");

            var isPlayerOne = currentPlayerId == game.PlayerOneId;

            var playerName = isPlayerOne
                ? _playerOneName
                : _playerTwoName;

            var symbol = isPlayerOne
                ? MarkSymbol.X
                : MarkSymbol.O;

            Console.WriteLine($"{playerName} ({symbol})'s turn");
            Console.Write("Choose a position (1-9), or enter Q to quit: ");

            var input = Console.ReadLine();

            if (string.Equals(input, "q", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Game abandoned.");
                return false;
            }

            if (!int.TryParse(input, out var selectedPosition)
                || selectedPosition is < 1 or > 9)
            {
                Console.WriteLine("Invalid input. Please enter a number from 1 to 9.");
                continue;
            }

            var action = new PlaceMarkAction(
                currentPlayerId,
                new PositionId(selectedPosition - 1));

            var result = game.TryExecuteAction(action);

            if (!result.IsSuccess)
                Console.WriteLine($"Invalid move: {result.ErrorMessage}");
        }

        DisplayBoard(game);
        return true;
    }

    private void UpdateScore(TicTacToeGameController game)
    {
        if (game.WinnerPlayerId == game.PlayerOneId)
            _playerOneWins++;
        else if (game.WinnerPlayerId == game.PlayerTwoId)
            _playerTwoWins++;
        else if (game.IsDraw)
            _draws++;
    }

    private void DisplayResult(TicTacToeGameController game)
    {
        Console.WriteLine();

        if (game.WinnerPlayerId == game.PlayerOneId)
            Console.WriteLine($"{_playerOneName} (X) wins!");
        else if (game.WinnerPlayerId == game.PlayerTwoId)
            Console.WriteLine($"{_playerTwoName} (O) wins!");
        else if (game.IsDraw)
            Console.WriteLine("It's a draw!");
    }

    private void DisplayScore()
    {
        Console.WriteLine();
        Console.WriteLine("========== SCORE ==========");
        Console.WriteLine($"{_playerOneName} (X): {_playerOneWins}");
        Console.WriteLine($"{_playerTwoName} (O): {_playerTwoWins}");
        Console.WriteLine($"Draws: {_draws}");
        Console.WriteLine("===========================");
    }

    private static bool PromptPlayAgain()
    {
        while (true)
        {
            Console.WriteLine();
            Console.Write("Play again? (Y/N): ");

            var input = Console.ReadLine();

            if (string.Equals(input, "y", StringComparison.OrdinalIgnoreCase))
                return true;

            if (string.Equals(input, "n", StringComparison.OrdinalIgnoreCase))
                return false;

            Console.WriteLine("Please enter Y or N.");
        }
    }

    private static void DisplayTitle()
    {
        Console.WriteLine("================================");
        Console.WriteLine("          TIC TAC TOE");
        Console.WriteLine("================================");
        Console.WriteLine();
    }

    private static void DisplayBoard(TicTacToeGameController game)
    {
        Console.WriteLine();

        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                var positionIndex = row * 3 + column;
                var mark = game.GetMarkAt(new PositionId(positionIndex));

                var display = mark switch
                {
                    MarkSymbol.X => " X ",
                    MarkSymbol.O => " O ",
                    _ => $" {positionIndex + 1} "
                };

                Console.Write(display);

                if (column < 2)
                    Console.Write("|");
            }

            Console.WriteLine();

            if (row < 2)
                Console.WriteLine("---+---+---");
        }

        Console.WriteLine();
    }
}
