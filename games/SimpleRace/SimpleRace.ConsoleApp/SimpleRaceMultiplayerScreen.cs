using System.Text;
using SimpleRace.Actions;
using TableTop.ConsoleApp.Multiplayer.Screens;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Lobbies.Players;
using TableTop.Multiplayer.Sessions;

namespace SimpleRace.ConsoleApp;

internal sealed class SimpleRaceMultiplayerScreen
    : IMultiplayerGameScreen
{
    private readonly MultiplayerClient _client;

    private readonly Action<object> _send;

    private readonly Func<GameAction, string?>
        _submitAction;

    public SimpleRaceMultiplayerScreen(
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

        builder.AppendLine(
            "========== SIMPLE RACE ==========");

        builder.AppendLine();

        if (_client.PredictedController
            is not SimpleRaceGameController game)
        {
            builder.AppendLine(
                "Waiting for game state...");

            return builder.ToString();
        }

        builder.AppendLine(
            $"You: {GetPlayerName(_client.LocalGamePlayerId)}");

        builder.AppendLine(
            $"Status: {game.Status}");

        builder.AppendLine(
            $"Confirmed revision: {_client.ConfirmedRevision}");

        builder.AppendLine(
            $"Predicted revision: {_client.PredictedRevision}");

        builder.AppendLine(
            $"Synchronized: {_client.IsSynchronized}");

        builder.AppendLine(
            $"Pending action: {_client.HasPendingAction}");

        builder.AppendLine();

        builder.Append(
            SimpleRaceBoardRenderer.Build(game));

        builder.AppendLine();

        AppendPlayers(builder, game);

        builder.AppendLine();

        AppendGameStatus(builder, game);

        if (!string.IsNullOrEmpty(
                _client.LastRejectionReason))
        {
            builder.AppendLine(
                $"Last rejection: " +
                _client.LastRejectionReason);
        }

        builder.AppendLine();
        builder.AppendLine("COMMANDS");
        builder.AppendLine("roll");
        builder.AppendLine("leave");

        if (_client.IsHost)
        {
            builder.AppendLine("pause");
            builder.AppendLine("resume");
            builder.AppendLine("rematch");
            builder.AppendLine("lobby");
            builder.AppendLine("cancel");
        }

        return builder.ToString();
    }

    private void AppendPlayers(
        StringBuilder builder,
        SimpleRaceGameController game)
    {
        for (var i = 0; i < game.PlayerOrder.Count; i++)
        {
            var playerId = game.PlayerOrder[i];

            builder.Append(
                $"{i + 1}. {GetPlayerName(playerId)}");

            builder.Append(
                $" - Position " +
                game.GetPiecePosition(playerId).ToInt());

            if (playerId == _client.LocalGamePlayerId)
                builder.Append(" [You]");

            var lobbyPlayer = FindLobbyPlayer(playerId);

            if (lobbyPlayer?.IsHost == true)
                builder.Append(" [Host]");

            if (lobbyPlayer?.Status
                == LobbyPlayerStatus.Disconnected)
            {
                builder.Append(" [Disconnected]");
            }

            builder.AppendLine();
        }
    }

    private void AppendGameStatus(
        StringBuilder builder,
        SimpleRaceGameController game)
    {
        builder.AppendLine(
            $"Last dice result: " +
            $"{game.LastDiceResult?.ToString() ?? "-"}");

        if (game.WinnerPlayerId is { } winner)
        {
            builder.AppendLine(
                $"Winner: {GetPlayerName(winner)}");

            return;
        }

        if (game.Status == GameStatus.Paused)
        {
            builder.AppendLine("Game is paused.");
            return;
        }

        if (_client.HasPendingAction)
        {
            builder.AppendLine(
                "Waiting for the host to resolve the dice roll...");
        }

        builder.AppendLine(
            $"Current turn: " +
            GetPlayerName(game.Turns.CurrentPlayerId));

        if (game.Turns.CurrentPlayerId
            == _client.LocalGamePlayerId)
        {
            builder.AppendLine("It is your turn.");
        }
    }

    public string? HandleCommand(string input)
    {
        return input.Trim().ToLowerInvariant() switch
        {
            "roll" => RollDice(),

            "pause" => ExecuteLifecycleCommand(
                SessionLifecycleCommand.Pause),

            "resume" => ExecuteLifecycleCommand(
                SessionLifecycleCommand.Resume),

            "rematch" => ExecuteLifecycleCommand(
                SessionLifecycleCommand.Rematch),

            "lobby" => ExecuteLifecycleCommand(
                SessionLifecycleCommand.ReturnToLobby),

            "cancel" => ExecuteLifecycleCommand(
                SessionLifecycleCommand.CancelGame),

            "" => null,

            _ => "Unknown command."
        };
    }

    private string? RollDice()
    {
        if (_client.LocalGamePlayerId is not { } playerId)
            return "You are not assigned to a game player.";

        if (_client.HasPendingAction)
            return "Waiting for the previous action.";

        if (!_client.IsSynchronized)
            return "Waiting for synchronization.";

        return _submitAction(
            new RollDiceAction(playerId));
    }

    private string? ExecuteLifecycleCommand(
        SessionLifecycleCommand command)
    {
        if (!_client.IsHost)
            return "Only the host can perform this command.";

        if (_client.HasPendingAction)
            return "Wait for the pending action to complete.";

        _send(
            _client.CreateLifecycleRequest(command));

        return null;
    }

    private LobbyPlayerState? FindLobbyPlayer(
        PlayerId playerId)
    {
        foreach (var mapping in _client.PlayerMappings)
        {
            if (mapping.PlayerId != playerId)
                continue;

            return _client.LobbyState?.Players
                .FirstOrDefault(
                    player =>
                        player.Id == mapping.LobbyPlayerId);
        }

        return null;
    }

    private string GetPlayerName(PlayerId? playerId)
    {
        if (playerId is not { } id)
            return "-";

        return FindLobbyPlayer(id)?.DisplayName
            ?? $"Player {id.ToInt() + 1}";
    }
}