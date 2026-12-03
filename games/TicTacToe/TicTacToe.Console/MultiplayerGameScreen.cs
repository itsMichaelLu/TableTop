using System.Text;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Sessions;
using TicTacToe.Actions;

namespace TicTacToe.ConsoleApp;

internal sealed class MultiplayerGameScreen
{
    private readonly MultiplayerClient _client;

    private readonly Action<object> _send;

    private readonly Func<GameAction, string?> _submitAction;

    public MultiplayerGameScreen(
        MultiplayerClient client,
        Action<object> send,
        Func<GameAction, string?> submitAction)
    {
        _client = client;
        _send = send;
        _submitAction = submitAction;
    }

    public string Build()
    {
        var builder = new StringBuilder();

        builder.AppendLine("========== TIC TAC TOE ==========");
        builder.AppendLine();

        var game =
            _client.PredictedController
                as TicTacToeGameController;

        if (game is null)
        {
            builder.AppendLine("Waiting for game state...");
            return builder.ToString();
        }

        builder.AppendLine(
            $"You: {GetPlayerName(_client.LocalGamePlayerId)}");

        builder.AppendLine($"Status: {game.Status}");

        builder.AppendLine(
            $"Confirmed revision: {_client.ConfirmedRevision}");

        builder.AppendLine(
            $"Predicted revision: {_client.PredictedRevision}");

        builder.AppendLine(
            $"Synchronized: {_client.IsSynchronized}");

        if (_client.HasPendingAction)
        {
            builder.AppendLine(
                "Waiting for host confirmation...");
        }

        builder.AppendLine();
        builder.AppendLine("Players:");

        if (_client.LobbyState is { } lobby)
        {
            foreach (var player in lobby.Players)
            {
                builder.AppendLine(
                    $"  {player.DisplayName}: {player.Status}");
            }
        }

        builder.AppendLine();

        AppendBoard(builder, game);

        builder.AppendLine();

        AppendGameStatus(builder, game);

        if (!string.IsNullOrEmpty(_client.LastRejectionReason))
        {
            builder.AppendLine();

            builder.AppendLine(
                $"Rejected: {_client.LastRejectionReason}");
        }

        builder.AppendLine();
        builder.AppendLine("Commands:");

        builder.AppendLine("  1-9     Place mark");
        builder.AppendLine("  leave   Disconnect");

        if (_client.IsHost)
        {
            builder.AppendLine("  pause   Pause game");
            builder.AppendLine("  resume  Resume game");
            builder.AppendLine("  rematch Start rematch");
            builder.AppendLine("  lobby   Return to lobby");
            builder.AppendLine("  cancel  Cancel game");
        }

        return builder.ToString();
    }

    public string? HandleCommand(string input)
    {
        var command = input.Trim().ToLowerInvariant();

        if (int.TryParse(command, out var position))
        {
            return PlaceMark(position);
        }

        switch (command)
        {
            case "pause":
                return ExecuteLifecycleCommand(
                    SessionLifecycleCommand.Pause);

            case "resume":
                return ExecuteLifecycleCommand(
                    SessionLifecycleCommand.Resume);

            case "rematch":
                return ExecuteLifecycleCommand(
                    SessionLifecycleCommand.Rematch);

            case "lobby":
                return ExecuteLifecycleCommand(
                    SessionLifecycleCommand.ReturnToLobby);

            case "cancel":
                return ExecuteLifecycleCommand(
                    SessionLifecycleCommand.CancelGame);

            default:
                return "Unknown command.";
        }
    }

    private string? PlaceMark(int position)
    {
        if (position is < 1 or > 9)
            return "Choose a position from 1 to 9.";

        if (_client.LocalGamePlayerId is not { } playerId)
            return "You are not assigned to the game.";

        if (_client.HasPendingAction)
            return "Wait for your previous move to be confirmed.";

        if (!_client.IsSynchronized)
            return "Waiting for synchronization.";

        var action = new PlaceMarkAction(
            playerId,
            new PositionId(position - 1));

        return _submitAction(action);
    }

    private string? ExecuteLifecycleCommand(
        SessionLifecycleCommand command)
    {
        if (!_client.IsHost)
            return "Only the host can control the game.";

        if (_client.HasPendingAction)
            return "Wait for the pending action to complete.";

        _send(
            _client.CreateLifecycleRequest(command));

        return null;
    }

    private static void AppendBoard(
        StringBuilder builder,
        TicTacToeGameController game)
    {
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                var index = row * 3 + column;

                var mark = game.GetMarkAt(
                    new PositionId(index));

                var display = mark switch
                {
                    MarkSymbol.X => " X ",
                    MarkSymbol.O => " O ",
                    _ => $" {index + 1} "
                };

                builder.Append(display);

                if (column < 2)
                    builder.Append('|');
            }

            builder.AppendLine();

            if (row < 2)
                builder.AppendLine("---+---+---");
        }
    }

    private void AppendGameStatus(
        StringBuilder builder,
        TicTacToeGameController game)
    {
        if (game.Status == GameStatus.Paused)
        {
            builder.AppendLine("The game is paused.");
            return;
        }

        if (game.WinnerPlayerId is { } winner)
        {
            builder.AppendLine(
                $"{GetPlayerName(winner)} wins!");

            return;
        }

        if (game.IsDraw)
        {
            builder.AppendLine("It's a draw!");
            return;
        }

        var currentPlayerId = game.Turns.CurrentPlayerId;

        builder.AppendLine(
            $"Current turn: {GetPlayerName(currentPlayerId)}");

        if (currentPlayerId == _client.LocalGamePlayerId)
        {
            builder.AppendLine("It's your turn.");
        }
        else
        {
            builder.AppendLine("Waiting for the other player.");
        }
    }

    private string GetPlayerName(PlayerId? playerId)
    {
        if (playerId is null)
            return "Unknown";

        var game =
            _client.PredictedController
                as TicTacToeGameController;

        if (game is null)
            return playerId.Value.ToString();

        var symbol = playerId == game.PlayerOneId
            ? "X"
            : "O";

        foreach (var mapping in _client.PlayerMappings)
        {
            if (mapping.PlayerId != playerId)
                continue;

            var player = _client.LobbyState?.Players
                .FirstOrDefault(
                    player => player.Id == mapping.LobbyPlayerId);

            if (player is not null)
            {
                return $"{player.DisplayName} ({symbol})";
            }
        }

        return $"Player {playerId} ({symbol})";
    }
}