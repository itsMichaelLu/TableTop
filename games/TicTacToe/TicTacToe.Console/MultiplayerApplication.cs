using System.Diagnostics;
using System.Text;
using TableTop.Core.Actions;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Networking.Clients;
using TableTop.Networking.Discovery;
using TableTop.Networking.Protocol;
using TableTop.Networking.Servers;
using TableTop.Networking.Transports;

namespace TicTacToe.ConsoleApp;

internal sealed class MultiplayerApplication
{
    public void Run()
    {
        while (true)
        {
            Console.Clear();

            Console.WriteLine("========== MULTIPLAYER ==========");
            Console.WriteLine();
            Console.WriteLine("1. Host game");
            Console.WriteLine("2. Browse LAN lobbies");
            Console.WriteLine("3. Join by IP");
            Console.WriteLine("0. Back");
            Console.WriteLine();
            Console.Write("> ");

            var choice = Console.ReadLine()?.Trim();

            try
            {
                switch (choice)
                {
                    case "1":
                        HostGame();
                        break;

                    case "2":
                        BrowseLobbies();
                        break;

                    case "3":
                        JoinByAddress();
                        break;

                    case "0":
                    case null:
                        return;
                }
            }
            catch (Exception exception)
            {
                ShowMessage(exception.Message);
            }
        }
    }

    private void HostGame()
    {
        Console.Clear();

        Console.WriteLine("========== HOST GAME ==========");
        Console.WriteLine();

        var displayName = ReadRequired(
            "Your name",
            "Host");

        var lobbyName = ReadRequired(
            "Lobby name",
            "TicTacToe Lobby");

        var port = ReadPort();

        Console.Write("Private lobby? (y/N): ");

        var visibility =
            string.Equals(
                Console.ReadLine()?.Trim(),
                "y",
                StringComparison.OrdinalIgnoreCase)
                ? LobbyVisibility.Private
                : LobbyVisibility.Public;

        var password = ReadPassword();

        using var server = MultiplayerFactory.CreateServer(
            displayName,
            lobbyName,
            visibility,
            password);

        server.Start(port);

        string? networkError = null;

        server.NetworkError +=
            error => networkError = error;

        using var advertiser = new LanLobbyAdvertiser(
            () => server.IsRunning
                ? LobbyAdvertisementFactory.Create(
                    server.Host,
                    "tictactoe",
                    "litenetlib",
                    server.LocalPort)
                : null);

        if (visibility == LobbyVisibility.Public)
        {
            advertiser.Start();
        }

        try
        {
            RunSession(
                server.LocalClient,

                server.SendLocal,

                action =>
                {
                    var result =
                        server.LocalClient.SubmitAction(action);

                    if (!result.IsSuccess)
                        return result.ErrorMessage;

                    server.SendLocal(result.Request!);

                    return null;
                },

                () =>
                {
                    server.Update();

                    if (advertiser.IsRunning)
                        advertiser.Update();
                },

                () => server.IsRunning,

                $"Hosting on port {server.LocalPort}",

                () => networkError);
        }
        finally
        {
            server.BeginStop();

            while (server.IsStopping)
            {
                server.Update();

                Thread.Sleep(10);
            }
        }
    }

    private void JoinByAddress()
    {
        Console.Clear();

        Console.WriteLine("========== JOIN BY IP ==========");
        Console.WriteLine();

        var address = ReadRequired(
            "Host IP address",
            "127.0.0.1");

        var port = ReadPort();

        JoinGame(address, port);
    }

    private void JoinGame(
        string address,
        int port)
    {
        var displayName = ReadRequired(
            "Your name",
            "Guest");

        var password = ReadPassword();

        using var guest =
            MultiplayerFactory.CreateNetworkedClient();

        guest.Join(
            address,
            port,
            displayName,
            password);

        if (!WaitForAdmission(guest))
        {
            ShowMessage(
                guest.LastErrorMessage
                    ?? "Unable to connect.");

            return;
        }

        RunGuestSession(
            guest,
            address,
            port,
            password);
    }

    private static bool WaitForAdmission(
    NetworkedGameClient guest)
    {
        Console.Clear();

        Console.WriteLine("Connecting...");

        while (guest.IsJoining)
        {
            guest.Update();

            Thread.Sleep(10);
        }

        return guest.IsConnected;
    }

    private void BrowseLobbies()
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
                    lobby.Advertisement.GameTypeId == "tictactoe"
                    && lobby.Advertisement.TransportId == "litenetlib"
                    && lobby.Advertisement.GameProtocolVersion
                        == MultiplayerProtocol.Version)
                .OrderBy(lobby => lobby.Advertisement.LobbyName)
                .ThenBy(lobby => lobby.LobbyId)
                .ToArray();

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
            builder.Append($"> {input.Text}");

            Render(
                builder.ToString(),
                ref previousContent);

            if (input.TryReadLine(out var command))
            {
                if (command.Equals(
                        "q",
                        StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                if (command.Equals(
                        "r",
                        StringComparison.OrdinalIgnoreCase))
                {
                    browser.Refresh();
                    status = "Refreshing...";
                    continue;
                }

                if (!int.TryParse(command, out var number)
                    || number < 1
                    || number > lobbies.Length)
                {
                    status = "Invalid lobby selection.";
                    continue;
                }

                var selected = lobbies[number - 1];

                if (!selected.Advertisement.AllowsJoining
                    && !selected.Advertisement.AllowsReconnecting)
                {
                    status = "This lobby is not accepting players.";
                    continue;
                }

                browser.Stop();

                Console.Clear();

                if (selected.Advertisement.HasActiveGame)
                {
                    ReconnectToDiscoveredLobby(selected);
                }
                else
                {
                    JoinGame(
                        selected.GameEndpoint.Address.ToString(),
                        selected.GameEndpoint.Port);
                }

                return;
            }

            Thread.Sleep(10);
        }
    }

    private static void RunGuestSession(
    NetworkedGameClient guest,
    string address,
    int port,
    string? password)
    {
        while (true)
        {
            RunSession(
                guest.Client,

                guest.Send,

                action =>
                {
                    var result = guest.SubmitAction(action);

                    return result.IsSuccess
                        ? null
                        : result.ErrorMessage;
                },

                guest.Update,

                () => guest.IsConnected,

                $"Connected to {address}:{port}",

                () => guest.LastErrorMessage);

            // The player voluntarily left.
            if (guest.IsConnected)
            {
                LeaveGuestSession(guest);

                return;
            }

            // The host closed the lobby, kicked the player,
            // or the player disconnected before a game started.
            if (!guest.Client.HasActiveGame)
            {
                ShowMessage(
                    guest.LastErrorMessage
                        ?? "Disconnected from the lobby.");

                return;
            }

            // The connection was lost during an active game.
            // The client still retains its game identity.
            if (!PromptReconnect(
                    guest,
                    address,
                    port,
                    password))
            {
                return;
            }
        }
    }

    private static void LeaveGuestSession(
    NetworkedGameClient guest)
    {
        if (guest.IsConnected
            && guest.Client.IsInLobby
            && !guest.Client.HasActiveGame)
        {
            guest.Send(
                guest.Client.CreateLeaveRequest());

            var timer = Stopwatch.StartNew();

            while (guest.IsConnected
                && timer.Elapsed < TimeSpan.FromSeconds(1))
            {
                guest.Update();

                Thread.Sleep(10);
            }
        }

        guest.Disconnect();
    }

    private static void ReconnectToDiscoveredLobby(
    DiscoveredLobby lobby)
    {
        Console.Clear();

        Console.WriteLine("========== RECONNECT ==========");
        Console.WriteLine();

        Console.WriteLine(
            $"Lobby: {lobby.Advertisement.LobbyName}");

        var address =
            lobby.GameEndpoint.Address.ToString();

        var port = lobby.GameEndpoint.Port;

        var password = lobby.Advertisement.RequiresPassword
            ? ReadPassword()
            : null;

        using var guest =
            MultiplayerFactory.CreateNetworkedClient();

        guest.DiscoverReconnectSlots(
            address,
            port,
            lobby.LobbyId,
            password);

        Console.WriteLine();
        Console.WriteLine("Retrieving available player slots...");

        while (guest.IsDiscoveringReconnectSlots
            || guest.TransportState
                != TransportConnectionState.Disconnected)
        {
            guest.Update();

            Thread.Sleep(10);
        }

        var result = guest.ReconnectSlots;

        if (result is null || !result.IsSuccess)
        {
            ShowMessage(
                result?.ErrorMessage
                    ?? guest.LastErrorMessage
                    ?? "Unable to retrieve player slots.");

            return;
        }

        if (result.Slots.Count == 0)
        {
            ShowMessage(
                "There are no disconnected players.");

            return;
        }

        Console.Clear();

        Console.WriteLine("========== SELECT PLAYER ==========");
        Console.WriteLine();

        foreach (var slot in result.Slots)
        {
            Console.WriteLine(
                $"{slot.SlotId.Value + 1}. {slot.DisplayName}");
        }

        Console.WriteLine();
        Console.WriteLine("0. Cancel");

        while (true)
        {
            Console.Write("> ");

            var input = Console.ReadLine()?.Trim();

            if (input is "0" or null)
                return;

            if (!int.TryParse(input, out var number)
                || number is < 1 or > 2)
            {
                Console.WriteLine("Invalid selection.");
                continue;
            }

            var slotId = new PlayerSlotId(number - 1);

            if (!result.Slots.Any(
                    slot => slot.SlotId == slotId))
            {
                Console.WriteLine(
                    "The selected slot is unavailable.");

                continue;
            }

            guest.ReconnectToSlot(
                address,
                port,
                slotId,
                password);

            if (!WaitForAdmission(guest))
            {
                ShowMessage(
                    guest.LastErrorMessage
                        ?? "Reconnection failed.");

                return;
            }

            RunGuestSession(
                guest,
                address,
                port,
                password);

            return;
        }
    }

    private static bool PromptReconnect(
    NetworkedGameClient guest,
    string address,
    int port,
    string? password)
    {
        while (true)
        {
            Console.Clear();

            Console.WriteLine("========== DISCONNECTED ==========");
            Console.WriteLine();

            Console.WriteLine(
                guest.LastErrorMessage
                    ?? "Connection to the host was lost.");

            Console.WriteLine();
            Console.WriteLine("1. Reconnect");
            Console.WriteLine("0. Return to menu");
            Console.WriteLine();
            Console.Write("> ");

            var choice = Console.ReadLine()?.Trim();

            if (choice is "0" or null)
                return false;

            if (choice != "1")
                continue;

            try
            {
                guest.Reconnect(
                    address,
                    port,
                    password);

                if (WaitForAdmission(guest))
                    return true;

                ShowMessage(
                    guest.LastErrorMessage
                        ?? "Reconnection failed.");
            }
            catch (Exception exception)
            {
                ShowMessage(exception.Message);
            }

            if (!guest.Client.HasActiveGame)
                return false;
        }
    }

    [Obsolete]
    private static void RunLobby(
        MultiplayerClient client,
        Action<object> send,
        Action update,
        Func<bool> isConnected,
        string connectionDescription,
        Func<string?>? getNetworkError = null)
    {
        var screen = new MultiplayerLobbyScreen(
            client,
            send);

        var input = new ConsoleInput();

        string? previousContent = null;

        var status = string.Empty;

        while (isConnected())
        {
            update();

            if (!isConnected())
                break;

            if (client.HasActiveGame)
            {
                RunGamePlaceholder(
                    client,
                    update,
                    isConnected);

                return;
            }

            if (input.TryReadLine(out var command))
            {
                if (command.Equals(
                        "leave",
                        StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                try
                {
                    status = screen.HandleCommand(command)
                        ?? string.Empty;
                }
                catch (Exception exception)
                {
                    status = exception.Message;
                }
            }

            var builder = new StringBuilder();

            builder.AppendLine(connectionDescription);
            builder.AppendLine();

            builder.Append(screen.Build());

            if (!string.IsNullOrEmpty(status))
            {
                builder.AppendLine();
                builder.AppendLine(status);
            }

            var networkError = getNetworkError?.Invoke();

            if (!string.IsNullOrEmpty(networkError))
            {
                builder.AppendLine();
                builder.AppendLine(
                    $"Network: {networkError}");
            }

            builder.AppendLine();
            builder.Append($"> {input.Text}");

            Render(
                builder.ToString(),
                ref previousContent);

            Thread.Sleep(10);
        }

        ShowMessage(
            getNetworkError?.Invoke()
                ?? "Disconnected from lobby.");
    }

    [Obsolete]
    private static void RunGamePlaceholder(
        MultiplayerClient client,
        Action update,
        Func<bool> isConnected)
    {
        var input = new ConsoleInput();

        string? previousContent = null;

        while (isConnected() && client.HasActiveGame)
        {
            update();

            var content =
                "========== GAME STARTED ==========\n\n" +
                $"Session: {client.SessionId}\n" +
                $"Your player ID: {client.LocalGamePlayerId}\n" +
                $"Revision: {client.ConfirmedRevision}\n" +
                $"Synchronized: {client.IsSynchronized}\n\n" +
                "Gameplay will be implemented in the next batch.\n" +
                "Enter Q to leave.\n\n" +
                $"> {input.Text}";

            Render(
                content,
                ref previousContent);

            if (input.TryReadLine(out var command)
                && command.Equals(
                    "q",
                    StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            Thread.Sleep(10);
        }
    }

    private static void RunSession(
    MultiplayerClient client,
    Action<object> send,
    Func<GameAction, string?> submitAction,
    Action update,
    Func<bool> isConnected,
    string connectionDescription,
    Func<string?>? getNetworkError = null)
    {
        var lobbyScreen = new MultiplayerLobbyScreen(
            client,
            send);

        var gameScreen = new MultiplayerGameScreen(
            client,
            send,
            submitAction);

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
                if (command.Equals(
                        "leave",
                        StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                try
                {
                    status = (
                        isInGame
                            ? gameScreen.HandleCommand(command)
                            : lobbyScreen.HandleCommand(command))
                        ?? string.Empty;
                }
                catch (Exception exception)
                {
                    status = exception.Message;
                }
            }

            var builder = new StringBuilder();

            builder.AppendLine(connectionDescription);
            builder.AppendLine();

            builder.Append(
                isInGame
                    ? gameScreen.Build()
                    : lobbyScreen.Build());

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

            Render(
                builder.ToString(),
                ref previousContent);

            Thread.Sleep(10);
        }
    }

    private static void Render(
        string content,
        ref string? previousContent)
    {
        if (content == previousContent)
            return;

        Console.Clear();
        Console.Write(content);

        previousContent = content;
    }

    private static string ReadRequired(
        string label,
        string defaultValue)
    {
        Console.Write($"{label} [{defaultValue}]: ");

        var input = Console.ReadLine()?.Trim();

        return string.IsNullOrWhiteSpace(input)
            ? defaultValue
            : input;
    }

    private static int ReadPort()
    {
        while (true)
        {
            var input = ReadRequired(
                "Port",
                LanDiscoveryDefaults.GamePort.ToString());

            if (int.TryParse(input, out var port)
                && port is >= 1 and <= 65535)
            {
                return port;
            }

            Console.WriteLine("Invalid port.");
        }
    }

    private static string? ReadPassword()
    {
        Console.Write("Password (leave empty for none): ");

        var password = Console.ReadLine();

        return string.IsNullOrEmpty(password)
            ? null
            : password;
    }

    private static void ShowMessage(string message)
    {
        Console.WriteLine();
        Console.WriteLine(message);
        Console.WriteLine();
        Console.WriteLine("Press Enter to continue.");

        Console.ReadLine();
    }
}