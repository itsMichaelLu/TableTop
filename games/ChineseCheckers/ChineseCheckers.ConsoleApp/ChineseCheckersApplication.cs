using System.Text.Json;
using ChineseCheckers.Persistence;
using TableTop.Core;
using TableTop.Core.Identifiers;
using TableTop.Persistence;
using TableTop.Persistence.Serialization;

namespace ChineseCheckers.ConsoleApp;

internal sealed class ChineseCheckersApplication
{
    private readonly ChineseCheckersMoveInput _moveInput = new();

    private readonly GameSnapshotSerializer _serializer;

    private ChineseCheckersGameController _game = null!;

    private string? _message;

    public ChineseCheckersApplication()
    {
        var registry = new GameDataTypeRegistry();

        ChineseCheckersPersistenceRegistration.Register(registry);

        _serializer = new GameSnapshotSerializer(
            registry,
            writeIndented: true);
    }

    #region Application Lifecycle

    public void Run()
    {
        Console.Clear();

        Console.WriteLine("========== NEW GAME ==========");
        Console.WriteLine();

        var playerCount = ReadInteger(
            "Number of players",
            ChineseCheckersConfiguration.MinimumPlayerCount,
            ChineseCheckersConfiguration.MaximumPlayerCount,
            2);

        if (!playerCount.HasValue)
            return;

        var armDepth = ReadInteger(
            "Board arm depth",
            ChineseCheckersConfiguration.MinimumArmDepth,
            ChineseCheckersConfiguration.MaximumArmDepth,
            ChineseCheckersConfiguration.DefaultArmDepth);

        if (!armDepth.HasValue)
            return;

        var configuration = new ChineseCheckersConfiguration(
            playerCount.Value,
            armDepth.Value);

        _game = new ChineseCheckersGameController(configuration);

        _game.Start();

        _moveInput.Clear();

        RunGameLoop();
    }

    public void LoadAndRun()
    {
        Console.Clear();

        if (!LoadGame())
        {
            if (_message is not null)
            {
                Console.WriteLine(_message);
                Console.WriteLine("Press Enter to continue.");
                Console.ReadLine();
            }

            return;
        }

        RunGameLoop();
    }

    private void RunGameLoop()
    {
        while (true)
        {
            _moveInput.Synchronize(_game);

            Render();

            Console.Write("> ");

            var command = Console.ReadLine()?.Trim();

            if (command is null)
                return;

            if (command.Length == 0)
                continue;

            _message = null;

            if (!HandleCommand(command))
                return;
        }
    }

    #endregion

    #region Command Handling

    private bool HandleCommand(string command)
    {
        switch (command.ToLowerInvariant())
        {
            case "q":
            case "quit":
                _moveInput.Clear();
                return false;

            case "save":
                SaveGame();
                return true;

            case "load":
                LoadGame();
                return true;

            case "rematch":
                Rematch();
                return true;

            case "pause":
                PauseGame();
                return true;

            case "resume":
                ResumeGame();
                return true;

            case "help":
                _message = BuildHelp();
                return true;
        }

        if (_game.Status != GameStatus.InProgress
            || _game.Turns.CurrentPlayerId is not { } playerId)
        {
            _message = "The game is not currently accepting moves.";
            return true;
        }

        if (!_moveInput.TryHandleCommand(
                _game,
                playerId,
                command,
                out var action,
                out var message))
        {
            _message = "Unknown command. Enter help for available commands.";
            return true;
        }

        _message = message;

        if (action is null)
            return true;

        var result = _game.TryExecuteAction(action);

        _moveInput.Clear();

        _message = result.IsSuccess
            ? $"{GetPlayerName(playerId)} completed their turn."
            : result.ErrorMessage ?? "The action was rejected.";

        return true;
    }

    private void Rematch()
    {
        if (_game.Status != GameStatus.Finished)
        {
            _message = "A rematch is only available after the game finishes.";
            return;
        }

        _moveInput.Clear();

        _game.Rematch();

        _message = "A new game has started.";
    }

    private void PauseGame()
    {
        if (_game.Status != GameStatus.InProgress)
        {
            _message = "The game cannot currently be paused.";
            return;
        }

        _moveInput.Clear();

        _game.Pause();

        _message = "Game paused.";
    }

    private void ResumeGame()
    {
        if (_game.Status != GameStatus.Paused)
        {
            _message = "The game is not paused.";
            return;
        }

        _game.Resume();

        _message = "Game resumed.";
    }

    #endregion

    #region Persistence

    private bool SaveGame()
    {
        var path = ReadSavePath("Save file");

        if (path is null)
        {
            _message = "Save cancelled.";
            return false;
        }

        string? temporaryPath = null;

        try
        {
            path = Path.GetFullPath(path);

            if (File.Exists(path))
            {
                Console.Write("File already exists. Overwrite? [y/N]: ");

                if (!string.Equals(
                        Console.ReadLine()?.Trim(),
                        "y",
                        StringComparison.OrdinalIgnoreCase))
                {
                    _message = "Save cancelled.";
                    return false;
                }
            }

            temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

            using (var stream = new FileStream(
                       temporaryPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None))
            {
                _serializer.SaveAsync(
                        stream,
                        _game.CaptureSnapshot())
                    .GetAwaiter()
                    .GetResult();
            }

            File.Move(temporaryPath, path, overwrite: true);

            temporaryPath = null;

            _message = $"Game saved to {path}.";

            return true;
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or InvalidOperationException
            or NotSupportedException
            or JsonException)
        {
            _message = $"Failed to save game: {exception.Message}";

            return false;
        }
        finally
        {
            if (temporaryPath is not null)
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
    }

    private bool LoadGame()
    {
        var path = ReadSavePath("Load file");

        if (path is null)
        {
            _message = "Load cancelled.";
            return false;
        }

        try
        {
            using var stream = File.OpenRead(path);

            var snapshot = _serializer.LoadAsync(stream)
                .GetAwaiter()
                .GetResult();

            var restored = new ChineseCheckersGameController();

            restored.RestoreSnapshot(snapshot);

            _moveInput.Clear();

            _game = restored;

            _message = $"Game loaded from {path}.";

            return true;
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or InvalidOperationException
            or NotSupportedException
            or JsonException)
        {
            _message = $"Failed to load game: {exception.Message}";

            return false;
        }
    }

    private static string? ReadSavePath(string prompt)
    {
        Console.Write($"{prompt} [chinesecheckers.json, q to cancel]: ");

        var input = Console.ReadLine()?.Trim();

        if (input is null
            || input.Equals("q", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (input.Length == 0)
            return "chinesecheckers.json";

        return input.Trim('"');
    }

    #endregion

    #region Rendering

    private void Render()
    {
        ClearScreen();

        Console.WriteLine("========== CHINESE CHECKERS ==========");
        Console.WriteLine();

        Console.WriteLine($"Players: {_game.Configuration.PlayerCount}");
        Console.WriteLine($"Arm depth: {_game.Configuration.ArmDepth}");
        Console.WriteLine($"Revision: {_game.Revision}");
        Console.WriteLine($"Status: {_game.Status}");

        Console.WriteLine();

        Console.Write(_moveInput.BuildBoard(_game));

        RenderPlayers();
        RenderTurn();
        RenderPreview();
        RenderCommands();

        if (!string.IsNullOrWhiteSpace(_message))
        {
            Console.WriteLine();
            Console.WriteLine(_message);
        }

        Console.WriteLine();
    }

    private void RenderPlayers()
    {
        Console.WriteLine();

        foreach (var playerId in _game.PlayerOrder)
        {
            var name = GetPlayerName(playerId);

            var completed = _game.GetCompletedPieceCount(playerId);

            var total = _game.Configuration.PiecesPerPlayer;

            var destination = _game.GetDestinationRegion(playerId);

            Console.WriteLine(
                $"{name}: {completed}/{total} completed"
                + $" | Destination: {destination}");
        }
    }

    private void RenderTurn()
    {
        Console.WriteLine();

        if (_game.WinnerPlayerId is { } winnerId)
        {
            Console.WriteLine($"{GetPlayerName(winnerId)} wins!");
            return;
        }

        if (_game.Turns.CurrentPlayerId is { } playerId)
        {
            Console.WriteLine($"Current turn: {GetPlayerName(playerId)}");

            if (_game.CanPassTurn(playerId))
                Console.WriteLine("No legal moves. Enter pass.");
        }

        if (_game.Status == GameStatus.Paused)
            Console.WriteLine("The game is paused.");
    }

    private void RenderPreview()
    {
        var preview = _moveInput.Preview;

        if (preview is null)
            return;

        Console.WriteLine();
        Console.WriteLine("---------- MOVEMENT PREVIEW ----------");

        Console.WriteLine(
            $"Original position: {preview.OriginalPositionId.ToInt()}");

        Console.WriteLine(
            $"Current position: {preview.CurrentPositionId.ToInt()}");

        if (preview.Path.Count > 0)
        {
            var path = new[] { preview.OriginalPositionId }
                .Concat(preview.Path)
                .Select(position => position.ToInt());

            Console.WriteLine($"Path: {string.Join(" -> ", path)}");
        }

        var destinations = preview.GetLegalDestinations();

        if (destinations.Count > 0)
        {
            Console.WriteLine(
                $"Legal destinations: {string.Join(", ",
                    destinations.Select(position => position.ToInt()))}");
        }
        else
        {
            Console.WriteLine("No further legal destinations.");
        }

        Console.WriteLine(
            $"Can undo: {(preview.CanUndo ? "Yes" : "No")}");

        Console.WriteLine(
            $"Can submit: {(preview.CanSubmit ? "Yes" : "No")}");

        Console.WriteLine("This movement has not been submitted.");
    }

    private void RenderCommands()
    {
        Console.WriteLine();

        switch (_game.Status)
        {
            case GameStatus.InProgress:
                Console.WriteLine(
                    "select <id> | move <id> | undo | reset | deselect");

                Console.WriteLine(
                    "submit | pass | pause | save | load | help | q");

                break;

            case GameStatus.Paused:
                Console.WriteLine("resume | save | load | help | q");
                break;

            case GameStatus.Finished:
                Console.WriteLine("rematch | save | load | help | q");
                break;
        }
    }

    private string GetPlayerName(PlayerId playerId)
    {
        for (var i = 0; i < _game.PlayerOrder.Count; i++)
        {
            if (_game.PlayerOrder[i] == playerId)
                return $"Player {i + 1}";
        }

        return $"Player ID {playerId.ToInt()}";
    }

    private static void ClearScreen()
    {
        if (Console.IsOutputRedirected)
            return;

        Console.Write("\u001b[3J\u001b[2J\u001b[H");
    }

    private static string BuildHelp()
    {
        return """
            select <id>  Select your piece at the specified position.
            move <id>    Preview a movement to the specified position.
            undo         Undo the most recent preview movement.
            reset        Return the selected piece to its original position.
            deselect     Discard the preview and deselect the piece.
            submit       Commit the complete movement path.
            pass         Pass when no legal moves are available.
            pause        Pause the game and discard the preview.
            resume       Resume a paused game.
            save         Save the confirmed game state.
            load         Load a previously saved game.
            rematch      Restart a finished game.
            q            Return to the main menu.
            """;
    }

    #endregion

    #region Configuration Input

    private static int? ReadInteger(
        string prompt,
        int minimum,
        int maximum,
        int defaultValue)
    {
        while (true)
        {
            Console.Write(
                $"{prompt} ({minimum}-{maximum}) [{defaultValue}]: ");

            var input = Console.ReadLine()?.Trim();

            if (input is null
                || input.Equals("q", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (input.Length == 0)
                return defaultValue;

            if (int.TryParse(input, out var value)
                && value >= minimum
                && value <= maximum)
            {
                return value;
            }

            Console.WriteLine(
                $"Enter a number between {minimum} and {maximum},"
                + " or q to cancel.");
        }
    }

    #endregion
}
