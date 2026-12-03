using System.Text;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Identifiers;

namespace TicTacToe.ConsoleApp;

internal sealed class MultiplayerLobbyScreen
{
    private readonly MultiplayerClient _client;

    private readonly Action<object> _send;

    public MultiplayerLobbyScreen(
        MultiplayerClient client,
        Action<object> send)
    {
        _client = client;
        _send = send;
    }

    public string Build()
    {
        var builder = new StringBuilder();

        builder.AppendLine("========== MULTIPLAYER LOBBY ==========");
        builder.AppendLine();

        var state = _client.LobbyState;

        if (state is null)
        {
            builder.AppendLine("Waiting for lobby state...");
            return builder.ToString();
        }

        builder.AppendLine($"Lobby: {state.LobbyName}");
        builder.AppendLine($"Visibility: {state.Visibility}");

        builder.AppendLine(
            $"Password protected: {state.RequiresPassword}");

        builder.AppendLine(
            $"Players: {state.Players.Count}/{state.Slots.Count}");

        builder.AppendLine();

        foreach (var slot in state.Slots)
        {
            var player = state.Players.FirstOrDefault(
                player => player.AssignedSlotId == slot.Id);

            var slotNumber = slot.Id.Value + 1;

            if (player is null)
            {
                builder.AppendLine(
                    $"Slot {slotNumber}: [Empty]");

                continue;
            }

            var host = player.IsHost ? " [Host]" : "";

            var local = player.Id == _client.LocalPlayerId
                ? " [You]"
                : "";

            var ready = player.IsReady
                ? "Ready"
                : "Not ready";

            builder.AppendLine(
                $"Slot {slotNumber}: " +
                $"{player.DisplayName}{host}{local} " +
                $"[{ready}] [{player.Status}]");
        }

        var unassignedPlayers = state.Players
            .Where(player => player.AssignedSlotId is null)
            .ToArray();

        if (unassignedPlayers.Length > 0)
        {
            builder.AppendLine();
            builder.AppendLine("Unassigned players:");

            foreach (var player in unassignedPlayers)
            {
                var local = player.Id == _client.LocalPlayerId
                    ? " [You]"
                    : "";

                builder.AppendLine(
                    $"  {player.DisplayName}{local}");
            }
        }

        builder.AppendLine();
        builder.AppendLine("--------------- CHAT ---------------");

        foreach (var message in _client.ChatMessages.TakeLast(5))
        {
            builder.AppendLine(
                $"{message.SenderDisplayName}: {message.Text}");
        }

        builder.AppendLine("------------------------------------");
        builder.AppendLine();

        builder.AppendLine("Commands:");
        builder.AppendLine("  slot 1 / slot 2");
        builder.AppendLine("  ready");
        builder.AppendLine("  chat <message>");
        builder.AppendLine("  leave");

        if (_client.IsHost)
        {
            builder.AppendLine("  kick <slot>");
            builder.AppendLine("  start");

            builder.AppendLine();

            builder.AppendLine(
                _client.CanStart
                    ? "Game is ready to start."
                    : "Waiting for players to be ready.");
        }

        return builder.ToString();
    }

    public string? HandleCommand(string input)
    {
        var parts = input.Split(
            ' ',
            2,
            StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length == 0)
            return null;

        var command = parts[0].ToLowerInvariant();

        var argument = parts.Length > 1
            ? parts[1].Trim()
            : string.Empty;

        switch (command)
        {
            case "slot":
                return AssignSlot(argument);

            case "ready":
                return ToggleReady();

            case "chat":
                _send(_client.CreateChatRequest(argument));
                return null;

            case "start":
                _send(_client.CreateStartGameRequest());
                return null;

            case "kick":
                return KickPlayer(argument);

            default:
                return "Unknown command.";
        }
    }

    private string? AssignSlot(string argument)
    {
        if (!int.TryParse(argument, out var number)
            || number is < 1 or > 2)
        {
            return "Choose slot 1 or 2.";
        }

        _send(
            _client.CreateAssignSlotRequest(
                new PlayerSlotId(number - 1)));

        return null;
    }

    private string? ToggleReady()
    {
        var player = _client.LobbyState?.Players
            .FirstOrDefault(
                player => player.Id == _client.LocalPlayerId);

        if (player is null)
            return "Local player was not found.";

        _send(
            _client.CreateSetReadyRequest(
                !player.IsReady));

        return null;
    }

    private string? KickPlayer(string argument)
    {
        if (!_client.IsHost)
            return "Only the host can kick players.";

        if (!int.TryParse(argument, out var number)
            || number is < 1 or > 2)
        {
            return "Choose slot 1 or 2.";
        }

        var slotId = new PlayerSlotId(number - 1);

        var player = _client.LobbyState?.Players
            .FirstOrDefault(
                player => player.AssignedSlotId == slotId);

        if (player is null)
            return "The selected slot is empty.";

        _send(
            _client.CreateKickPlayerRequest(
                player.Id));

        return null;
    }
}