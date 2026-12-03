using System.Text;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Lobbies.Players;

namespace TableTop.ConsoleApp.Multiplayer.Screens;

internal sealed class MultiplayerLobbyScreen
{
    private readonly MultiplayerClient _client;
    private readonly Action<object> _send;

    public MultiplayerLobbyScreen(MultiplayerClient client, Action<object> send)
    {
        _client = client;
        _send = send;
    }

    #region Lobby Rendering

    public string Build()
    {
        var builder = new StringBuilder();

        var state = _client.LobbyState;

        if (state is null)
            return "Waiting for lobby state...";

        AppendLobbyInformation(builder, state);
        AppendPlayerSlots(builder, state);
        AppendUnassignedPlayers(builder, state);
        AppendChat(builder);
        AppendCommands(builder, state);

        return builder.ToString();
    }

    private static void AppendLobbyInformation(StringBuilder builder, LobbyState state)
    {
        builder.AppendLine($"========== {state.LobbyName} ==========");

        builder.AppendLine($"Visibility: {state.Visibility}");

        builder.AppendLine($"Password protected: {state.RequiresPassword}");

        builder.AppendLine($"Players: {state.Players.Count}/{state.Slots.Count}");
    }

    private void AppendPlayerSlots(StringBuilder builder, LobbyState state)
    {
        builder.AppendLine();
        builder.AppendLine("PLAYER SLOTS");

        for (var i = 0; i < state.Slots.Count; i++)
        {
            var slot = state.Slots[i];

            var player = state.Players.FirstOrDefault(p => p.AssignedSlotId == slot.Id);

            builder.Append($"{i + 1}. ");

            if (player is null)
            {
                builder.AppendLine("[Empty]");
                continue;
            }

            builder.Append(player.DisplayName);

            if (player.IsHost)
                builder.Append(" [Host]");

            if (player.Id == _client.LocalPlayerId)
                builder.Append(" [You]");

            builder.Append(player.IsReady ? " [Ready]" : " [Not ready]");

            if (player.Status == LobbyPlayerStatus.Disconnected)
            {
                builder.Append(" [Disconnected]");
            }

            builder.AppendLine();
        }
    }

    private static void AppendUnassignedPlayers(StringBuilder builder, LobbyState state)
    {
        var unassigned = state.Players
            .Where(p => p.AssignedSlotId is null)
            .ToArray();

        if (unassigned.Length > 0)
        {
            builder.AppendLine();
            builder.AppendLine("UNASSIGNED PLAYERS");

            foreach (var player in unassigned)
            {
                builder.AppendLine($"- {player.DisplayName}");
            }
        }
    }

    private void AppendChat(StringBuilder builder)
    {
        builder.AppendLine();
        builder.AppendLine("CHAT");

        foreach (var message in _client.ChatMessages.TakeLast(5))
        {
            builder.AppendLine($"{message.SenderDisplayName}: " + message.Text);
        }
    }

    private void AppendCommands(StringBuilder builder, LobbyState state)
    {
        builder.AppendLine();
        builder.AppendLine("COMMANDS");

        builder.AppendLine($"slot <1-{state.Slots.Count}>");

        builder.AppendLine("ready");
        builder.AppendLine("chat <message>");
        builder.AppendLine("leave");

        if (_client.IsHost)
        {
            builder.AppendLine($"kick <1-{state.Slots.Count}>");

            builder.AppendLine(_client.CanStart ? "start [Available]" : "start [Waiting for players]");
        }
    }

    #endregion

    #region Lobby Commands

    public string? HandleCommand(string input)
    {
        var parts = input.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length == 0)
            return null;

        var command = parts[0].ToLowerInvariant();

        var argument = parts.Length == 2
            ? parts[1].Trim()
            : string.Empty;

        return command switch
        {
            "slot" => AssignSlot(argument),
            "ready" => ToggleReady(),
            "chat" => SendChat(argument),
            "kick" => KickPlayer(argument),
            "start" => StartGame(),
            _ => "Unknown command."
        };
    }

    private string? AssignSlot(string argument)
    {
        var state = _client.LobbyState;

        if (state is null)
            return "Lobby state is unavailable.";

        if (!TryParseSlotNumber(argument, state.Slots.Count, out var number))
        {
            return "Invalid slot number.";
        }

        var slot = state.Slots[number - 1];

        _send(_client.CreateAssignSlotRequest(slot.Id));

        return null;
    }

    private string? ToggleReady()
    {
        var player = _client.LobbyState?.Players
            .FirstOrDefault(p => p.Id == _client.LocalPlayerId);

        if (player is null)
            return "Local player is unavailable.";

        _send(_client.CreateSetReadyRequest(!player.IsReady));

        return null;
    }

    private string? SendChat(string argument)
    {
        if (string.IsNullOrWhiteSpace(argument))
            return "Enter a chat message.";

        _send(_client.CreateChatRequest(argument));

        return null;
    }

    private string? KickPlayer(string argument)
    {
        if (!_client.IsHost)
            return "Only the host can kick players.";

        var state = _client.LobbyState;

        if (state is null)
            return "Lobby state is unavailable.";

        if (!TryParseSlotNumber(argument, state.Slots.Count, out var number))
        {
            return "Invalid slot number.";
        }

        var slot = state.Slots[number - 1];

        var player = state.Players.FirstOrDefault(p => p.AssignedSlotId == slot.Id);

        if (player is null)
            return "The slot is empty.";

        if (player.IsHost)
            return "The host cannot be kicked.";

        _send(_client.CreateKickPlayerRequest(player.Id));

        return null;
    }

    private string? StartGame()
    {
        if (!_client.IsHost)
            return "Only the host can start the game.";

        if (!_client.CanStart)
            return "The lobby is not ready.";

        _send(_client.CreateStartGameRequest());

        return null;
    }
    private static bool TryParseSlotNumber(string argument, int slotCount, out int number)
    {
        return int.TryParse(argument, out number) && number >= 1 && number <= slotCount;
    }

    #endregion

}
