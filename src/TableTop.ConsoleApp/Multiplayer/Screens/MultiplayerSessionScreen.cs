using System.Text;
using TableTop.ConsoleApp.Input;
using static TableTop.ConsoleApp.Input.ConsolePrompts;
using TableTop.Core.Actions;
using TableTop.Multiplayer.Clients;

namespace TableTop.ConsoleApp.Multiplayer.Screens;

internal sealed class MultiplayerSessionScreen
{
    private readonly Func<MultiplayerClient, Action<object>, Func<GameAction, string?>, IMultiplayerGameScreen> _createGameScreen;

    public MultiplayerSessionScreen(Func<MultiplayerClient, Action<object>, Func<GameAction, string?>, IMultiplayerGameScreen> createGameScreen)
    {
        _createGameScreen = createGameScreen;
    }

    public void Run(
        MultiplayerClient client,
        Action<object> send,
        Func<GameAction, string?> submitAction,
        Action update,
        Func<bool> isConnected,
        string connectionDescription,
        Func<string?>? getNetworkError = null)
    {
        var lobbyScreen = new MultiplayerLobbyScreen(client, send);

        var gameScreen = _createGameScreen(client, send, submitAction);

        var input = new ConsoleInput();

        string? previousContent = null;

        var status = string.Empty;

        var wasInGame = client.HasActiveGame;

        while (isConnected())
        {
            update();

            if (!isConnected())
                break;

            var isInGame = client.HasActiveGame;

            if (wasInGame != isInGame)
            {
                input = new ConsoleInput();

                status = string.Empty;

                wasInGame = isInGame;
            }

            if (input.TryReadLine(out var command))
            {
                if (command.Equals("leave", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                try
                {
                    status = (isInGame ? gameScreen.HandleCommand(command) : lobbyScreen.HandleCommand(command)) ?? string.Empty;
                }
                catch (Exception exception)
                {
                    status = exception.Message;
                }
            }

            var builder = new StringBuilder();

            builder.AppendLine(connectionDescription);
            builder.AppendLine();

            builder.Append(isInGame ? gameScreen.Build() : lobbyScreen.Build());

            if (!string.IsNullOrEmpty(status))
            {
                builder.AppendLine();
                builder.AppendLine(status);
            }

            var networkError = getNetworkError?.Invoke();

            if (!string.IsNullOrEmpty(networkError))
            {
                builder.AppendLine();
                builder.AppendLine($"Network: {networkError}");
            }

            builder.AppendLine();
            builder.Append($"> {input.Text}");

            Render(builder.ToString(), ref previousContent);

            Thread.Sleep(10);
        }
    }

}
