using System.Text;
using TableTop.ConsoleApp.Multiplayer.Screens;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Lobbies.Players;
using TableTop.Multiplayer.Sessions;

namespace ChineseCheckers.ConsoleApp;

internal sealed class ChineseCheckersMultiplayerScreen
    : IMultiplayerGameScreen
{
    private readonly MultiplayerClient _client;

    private readonly Action<object> _send;

    private readonly Func<GameAction, string?> _submitAction;

    private readonly ChineseCheckersMoveInput _moveInput = new();

    private Guid? _sessionId;

    private Guid? _roundId;

    private long? _lifecycleVersion;

    public ChineseCheckersMultiplayerScreen(
        MultiplayerClient client,
        Action<object> send,
        Func<GameAction, string?> submitAction)
    {
        _client = client;
        _send = send;
        _submitAction = submitAction;
    }

    #region Preview Synchronization

    private bool CanPlanMovement(ChineseCheckersGameController game)
    {
        return _client.IsConnected
            && _client.HasActiveGame
            && _client.IsSynchronized
            && !_client.HasPendingAction
            && game.Status == GameStatus.InProgress
            && _client.LocalGamePlayerId is { } playerId
            && game.Turns.CurrentPlayerId == playerId;
    }

    private void SynchronizePreview(ChineseCheckersGameController game)
    {
        if (_sessionId != _client.SessionId
            || _roundId != _client.RoundId
            || _lifecycleVersion != _client.LifecycleVersion)
        {
            _moveInput.Clear();

            _sessionId = _client.SessionId;
            _roundId = _client.RoundId;
            _lifecycleVersion = _client.LifecycleVersion;
        }

        _moveInput.Synchronize(game);

        if (!CanPlanMovement(game))
            _moveInput.Clear();
    }

    #endregion

    #region Rendering

    public string Build()
    {
        var builder = new StringBuilder();

        builder.AppendLine("========== CHINESE CHECKERS ==========");
        builder.AppendLine();

        if (_client.PredictedController is not ChineseCheckersGameController game)
        {
            _moveInput.Clear();

            builder.AppendLine("Waiting for game state...");

            return builder.ToString();
        }

        SynchronizePreview(game);

        builder.AppendLine($"You: {GetPlayerName(_client.LocalGamePlayerId)}");
        builder.AppendLine($"Status: {game.Status}");
        builder.AppendLine($"Players: {game.Configuration.PlayerCount}");
        builder.AppendLine($"Arm depth: {game.Configuration.ArmDepth}");
        builder.AppendLine($"Confirmed revision: {_client.ConfirmedRevision}");
        builder.AppendLine($"Predicted revision: {_client.PredictedRevision}");
        builder.AppendLine($"Synchronized: {_client.IsSynchronized}");
        builder.AppendLine($"Pending action: {_client.HasPendingAction}");

        builder.AppendLine();

        builder.Append(_moveInput.BuildBoard(game));

        builder.AppendLine();

        AppendPlayers(builder, game);

        builder.AppendLine();

        AppendGameStatus(builder, game);

        AppendPreview(builder);

        if (!string.IsNullOrEmpty(_client.LastRejectionReason))
        {
            builder.AppendLine();
            builder.AppendLine($"Last rejection: {_client.LastRejectionReason}");
        }

        AppendCommands(builder, game);

        return builder.ToString();
    }

    private void AppendPlayers(
        StringBuilder builder,
        ChineseCheckersGameController game)
    {
        foreach (var playerId in game.PlayerOrder)
        {
            var completed = game.GetCompletedPieceCount(playerId);

            var total = game.Configuration.PiecesPerPlayer;

            var destination = game.GetDestinationRegion(playerId);

            builder.Append(
                $"{GetPlayerName(playerId)}: {completed}/{total} completed");

            builder.Append($" | Destination: {destination}");

            if (playerId == _client.LocalGamePlayerId)
                builder.Append(" [You]");

            var lobbyPlayer = FindLobbyPlayer(playerId);

            if (lobbyPlayer?.IsHost == true)
                builder.Append(" [Host]");

            if (lobbyPlayer?.Status == LobbyPlayerStatus.Disconnected)
                builder.Append(" [Disconnected]");

            builder.AppendLine();
        }
    }

    private void AppendGameStatus(
        StringBuilder builder,
        ChineseCheckersGameController game)
    {
        if (!_client.IsConnected)
        {
            builder.AppendLine("Disconnected from the host.");

            return;
        }

        if (!_client.IsSynchronized)
        {
            builder.AppendLine("Waiting for synchronization.");

            return;
        }

        if (_client.HasPendingAction)
        {
            builder.AppendLine("Waiting for the host to confirm your movement.");

            return;
        }

        if (game.WinnerPlayerId is { } winner)
        {
            builder.AppendLine($"Winner: {GetPlayerName(winner)}");

            return;
        }

        if (game.Status == GameStatus.Paused)
        {
            builder.AppendLine("Game is paused.");

            return;
        }

        builder.AppendLine(
            $"Current turn: {GetPlayerName(game.Turns.CurrentPlayerId)}");

        if (CanPlanMovement(game))
        {
            builder.AppendLine("It is your turn.");

            if (_client.LocalGamePlayerId is { } playerId
                && game.CanPassTurn(playerId))
            {
                builder.AppendLine("No legal moves. Enter pass.");
            }
        }
    }

    private void AppendPreview(StringBuilder builder)
    {
        var preview = _moveInput.Preview;

        if (preview is null)
            return;

        builder.AppendLine();
        builder.AppendLine("---------- PRIVATE MOVEMENT PREVIEW ----------");

        builder.AppendLine(
            $"Original position: {preview.OriginalPositionId.ToInt()}");

        builder.AppendLine(
            $"Current position: {preview.CurrentPositionId.ToInt()}");

        var path = new[] { preview.OriginalPositionId }
            .Concat(preview.Path)
            .Select(position => position.ToInt());

        builder.AppendLine($"Path: {string.Join(" -> ", path)}");

        var destinations = preview.GetLegalDestinations();

        if (destinations.Count > 0)
        {
            builder.AppendLine(
                $"Legal destinations: {string.Join(", ",
                    destinations.Select(position => position.ToInt()))}");
        }
        else
        {
            builder.AppendLine("No further legal destinations.");
        }

        builder.AppendLine($"Can undo: {(preview.CanUndo ? "Yes" : "No")}");
        builder.AppendLine($"Can submit: {(preview.CanSubmit ? "Yes" : "No")}");

        builder.AppendLine("Other players cannot see this preview.");
    }

    private void AppendCommands(
        StringBuilder builder,
        ChineseCheckersGameController game)
    {
        builder.AppendLine();
        builder.AppendLine("COMMANDS");

        if (CanPlanMovement(game))
        {
            builder.AppendLine("select <id> | move <id> | undo | reset | deselect");
            builder.AppendLine("submit | pass");
        }

        builder.AppendLine("leave");

        if (_client.IsHost)
        {
            switch (game.Status)
            {
                case GameStatus.InProgress:
                    builder.AppendLine("pause");
                    break;

                case GameStatus.Paused:
                    builder.AppendLine("resume");
                    break;

                case GameStatus.Finished:
                    builder.AppendLine("rematch");
                    break;
            }

            if (game.Status == GameStatus.Finished)
                builder.AppendLine("lobby");
            else
                builder.AppendLine("cancel");
        }
    }

    #endregion

    #region Command Handling

    public string? HandleCommand(string input)
    {
        var command = input.Trim();

        switch (command.ToLowerInvariant())
        {
            case "":
                return null;

            case "pause":
                return ExecuteLifecycleCommand(SessionLifecycleCommand.Pause);

            case "resume":
                return ExecuteLifecycleCommand(SessionLifecycleCommand.Resume);

            case "rematch":
                return ExecuteLifecycleCommand(SessionLifecycleCommand.Rematch);

            case "lobby":
                return ExecuteLifecycleCommand(SessionLifecycleCommand.ReturnToLobby);

            case "cancel":
                return ExecuteLifecycleCommand(SessionLifecycleCommand.CancelGame);
        }

        if (_client.PredictedController is not ChineseCheckersGameController game)
        {
            _moveInput.Clear();

            return "Waiting for game state.";
        }

        SynchronizePreview(game);

        if (!_client.IsConnected)
            return "You are disconnected.";

        if (_client.HasPendingAction)
            return "Waiting for the previous action.";

        if (!_client.IsSynchronized)
            return "Waiting for synchronization.";

        if (_client.LocalGamePlayerId is not { } playerId)
            return "You are not assigned to a game player.";

        if (!CanPlanMovement(game))
            return "You cannot currently perform a movement.";

        if (!_moveInput.TryHandleCommand(
                game,
                playerId,
                command,
                out var action,
                out var message))
        {
            return "Unknown command.";
        }

        if (action is null)
            return message;

        var result = _submitAction(action);

        _moveInput.Clear();

        return result;
    }

    private string? ExecuteLifecycleCommand(SessionLifecycleCommand command)
    {
        if (!_client.IsHost)
            return "Only the host can perform this command.";

        if (!_client.IsConnected)
            return "You are disconnected.";

        if (!_client.HasActiveGame)
            return "There is no active game.";

        if (_client.HasPendingAction)
            return "Wait for the pending action to complete.";

        _moveInput.Clear();

        _send(_client.CreateLifecycleRequest(command));

        return null;
    }

    #endregion

    #region Player Information

    private LobbyPlayerState? FindLobbyPlayer(PlayerId playerId)
    {
        foreach (var mapping in _client.PlayerMappings)
        {
            if (mapping.PlayerId != playerId)
                continue;

            return _client.LobbyState?.Players
                .FirstOrDefault(player => player.Id == mapping.LobbyPlayerId);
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

    #endregion
}
