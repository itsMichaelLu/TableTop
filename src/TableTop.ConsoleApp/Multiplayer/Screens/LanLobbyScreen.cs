using System.Text;
using TableTop.ConsoleApp.Input;
using static TableTop.ConsoleApp.Input.ConsolePrompts;
using TableTop.Networking.Discovery;
using TableTop.Networking.Protocol;

namespace TableTop.ConsoleApp.Multiplayer.Screens;

internal sealed class LanLobbyScreen
{
    private readonly string _gameTypeId;
    private readonly string _transportId;

    public LanLobbyScreen(string gameTypeId, string transportId)
    {
        _gameTypeId = gameTypeId;
        _transportId = transportId;
    }

    public DiscoveredLobby? Run()
    {
        using var browser = new LanLobbyBrowser();

        browser.Start();

        var input = new ConsoleInput();

        string? previousContent = null;

        var status = string.Empty;

        while (true)
        {
            browser.Update();

            var lobbies = browser.Lobbies
                .Where(lobby =>
                    lobby.Advertisement.GameTypeId == _gameTypeId
                    && lobby.Advertisement.TransportId == _transportId && lobby.Advertisement.GameProtocolVersion
                        == MultiplayerProtocol.Version)
                .OrderBy(lobby => lobby.Advertisement.LobbyName)
                .ThenBy(lobby => lobby.LobbyId)
                .ToArray();

            Render(Build(lobbies, status, input.Text), ref previousContent);

            if (input.TryReadLine(out var command))
            {
                if (command.Equals("q", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                if (command.Equals("r", StringComparison.OrdinalIgnoreCase))
                {
                    browser.Refresh();
                    status = "Refreshing...";
                    continue;
                }

                if (!int.TryParse(command, out var number) || number < 1 || number > lobbies.Length)
                {
                    status = "Invalid lobby selection.";
                    continue;
                }

                var selected = lobbies[number - 1];

                if (!selected.Advertisement.AllowsJoining && !selected.Advertisement.AllowsReconnecting)
                {
                    status = "This lobby is not accepting players.";
                    continue;
                }

                browser.Stop();
                return selected;
            }

            Thread.Sleep(10);
        }
    }

    private static string Build(DiscoveredLobby[] lobbies, string status, string inputText)
    {
        var builder = new StringBuilder();

        builder.AppendLine("========== LAN LOBBIES ==========");
        builder.AppendLine();

        if (lobbies.Length == 0)
        {
            builder.AppendLine("Searching for lobbies...");
        }

        for (var i = 0; i < lobbies.Length; i++)
        {
            var lobby = lobbies[i];
            var advertisement = lobby.Advertisement;

            var password = advertisement.RequiresPassword
                ? " [Password]"
                : "";

            var gameStatus = advertisement.HasActiveGame
                ? advertisement.AllowsReconnecting
                    ? " [Reconnection available]"
                    : " [In game]"
                : "";

            builder.AppendLine(
                $"{i + 1}. {advertisement.LobbyName} " +
                $"({advertisement.ConnectedPlayerCount}/" +
                $"{advertisement.MaximumPlayerCount})" +
                password +
                gameStatus);

            builder.AppendLine($"   Host: {advertisement.HostDisplayName}");

            builder.AppendLine($"   Address: {lobby.GameEndpoint}");
        }

        builder.AppendLine();
        builder.AppendLine("Enter a lobby number to join or reconnect");
        builder.AppendLine("Enter R to refresh.");
        builder.AppendLine("Enter Q to go back.");

        if (!string.IsNullOrEmpty(status))
        {
            builder.AppendLine();
            builder.AppendLine(status);
        }

        builder.AppendLine();
        builder.Append($"> {inputText}");
        return builder.ToString();
    }
}
