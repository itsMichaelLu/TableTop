using System.Diagnostics;
using TableTop.ConsoleApp.Multiplayer.Screens;
using TableTop.Core.Actions;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Networking.Clients;
using TableTop.Networking.Discovery;
using TableTop.Networking.Protocol;
using TableTop.Networking.Servers;
using TableTop.Networking.Transports;
using static TableTop.ConsoleApp.Input.ConsolePrompts;

namespace TableTop.ConsoleApp.Multiplayer;

public sealed class MultiplayerApplication
{
    private readonly string _gameTypeId;
    private readonly string _transportId;
    private readonly string _defaultLobbyName;

    private readonly Func<string, string, LobbyVisibility, string?, MultiplayerServer> _createServer;

    private readonly Func<NetworkedGameClient> _createNetworkedClient;

    private readonly Func<MultiplayerClient, Action<object>, Func<GameAction, string?>, IMultiplayerGameScreen> _createGameScreen;

    public MultiplayerApplication(
        string gameTypeId,
        string transportId,
        string defaultLobbyName,
        Func<string, string, LobbyVisibility, string?, MultiplayerServer> createServer,
        Func<NetworkedGameClient> createNetworkedClient,
        Func<MultiplayerClient, Action<object>, Func<GameAction, string?>, IMultiplayerGameScreen> createGameScreen)
    {
        _gameTypeId = gameTypeId;
        _transportId = transportId;
        _defaultLobbyName = defaultLobbyName;

        _createServer = createServer;
        _createNetworkedClient = createNetworkedClient;
        _createGameScreen = createGameScreen;
    }

    #region Menu Navigation and Hosting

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

        var displayName = ReadRequired("Your name", "Host");

        var lobbyName = ReadRequired("Lobby name", _defaultLobbyName);

        var port = ReadPort();

        Console.Write("Private lobby? (y/N): ");

        var visibility = string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase)
                ? LobbyVisibility.Private
                : LobbyVisibility.Public;

        var password = ReadPassword();

        using var server = _createServer(displayName, lobbyName, visibility, password);

        server.Start(port);

        string? networkError = null;

        server.NetworkError += error => networkError = error;

        using var advertiser = new LanLobbyAdvertiser(
            () => server.IsRunning
                ? LobbyAdvertisementFactory.Create(server.Host, _gameTypeId, _transportId, server.LocalPort)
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
                    var result = server.LocalClient.SubmitAction(action);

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

    #endregion

    #region Joining and Lobby Discovery

    private void JoinByAddress()
    {
        Console.Clear();

        Console.WriteLine("========== JOIN BY IP ==========");
        Console.WriteLine();

        var address = ReadRequired("Host IP address", "127.0.0.1");

        var port = ReadPort();

        JoinGame(address, port);
    }

    private void JoinGame(string address, int port)
    {
        var displayName = ReadRequired("Your name", "Guest");

        var password = ReadPassword();

        using var guest = _createNetworkedClient();

        guest.Join(address, port, displayName, password);

        if (!WaitForAdmission(guest))
        {
            ShowMessage(guest.LastErrorMessage ?? "Unable to connect.");

            return;
        }

        RunGuestSession(guest, address, port, password);
    }

    private static bool WaitForAdmission(NetworkedGameClient guest)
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
        var screen = new LanLobbyScreen(_gameTypeId, _transportId);
        var selected = screen.Run();
        if (selected is null)
            return;

        Console.Clear();
        if (selected.Advertisement.HasActiveGame)
            ReconnectToDiscoveredLobby(selected);
        else
            JoinGame(selected.GameEndpoint.Address.ToString(), selected.GameEndpoint.Port);
    }

    #endregion

    #region Guest Session Management

    private void RunGuestSession(NetworkedGameClient guest, string address, int port, string? password)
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
                ShowMessage(guest.LastErrorMessage ?? "Disconnected from the lobby.");

                return;
            }

            // The connection was lost during an active game.
            // The client still retains its game identity.
            if (!PromptReconnect(guest, address, port, password))
            {
                return;
            }
        }
    }

    private static void LeaveGuestSession(NetworkedGameClient guest)
    {
        if (guest.IsConnected && guest.Client.IsInLobby && !guest.Client.HasActiveGame)
        {
            guest.Send(guest.Client.CreateLeaveRequest());

            var timer = Stopwatch.StartNew();

            while (guest.IsConnected && timer.Elapsed < TimeSpan.FromSeconds(1))
            {
                guest.Update();

                Thread.Sleep(10);
            }
        }

        guest.Disconnect();
    }

    #endregion

    #region Reconnection and Session Screen

    private void ReconnectToDiscoveredLobby(DiscoveredLobby lobby)
    {
        Console.Clear();

        Console.WriteLine("========== RECONNECT ==========");
        Console.WriteLine();

        Console.WriteLine($"Lobby: {lobby.Advertisement.LobbyName}");

        var address = lobby.GameEndpoint.Address.ToString();

        var port = lobby.GameEndpoint.Port;

        var password = lobby.Advertisement.RequiresPassword
            ? ReadPassword()
            : null;

        using var guest = _createNetworkedClient();

        guest.DiscoverReconnectSlots(address, port, lobby.LobbyId, password);

        Console.WriteLine();
        Console.WriteLine("Retrieving available player slots...");

        while (guest.IsDiscoveringReconnectSlots || guest.TransportState != TransportConnectionState.Disconnected)
        {
            guest.Update();

            Thread.Sleep(10);
        }

        var result = guest.ReconnectSlots;

        if (result is null || !result.IsSuccess)
        {
            ShowMessage(result?.ErrorMessage ?? guest.LastErrorMessage ?? "Unable to retrieve player slots.");

            return;
        }

        if (result.Slots.Count == 0)
        {
            ShowMessage("There are no disconnected players.");

            return;
        }

        var slots = result.Slots.ToArray();

        while (true)
        {
            Console.Clear();

            Console.WriteLine("========== RECONNECT TO GAME ==========");

            Console.WriteLine();

            for (var i = 0; i < slots.Length; i++)
            {
                Console.WriteLine($"{i + 1}. {slots[i].DisplayName} " + $"(Slot {slots[i].SlotId.Value + 1})");
            }

            Console.WriteLine("0. Back");
            Console.WriteLine();
            Console.Write("> ");

            var input = Console.ReadLine()?.Trim();

            if (input is "0" or null)
                return;

            if (!int.TryParse(input, out var number) || number < 1 || number > slots.Length)
            {
                continue;
            }

            var selectedSlot = slots[number - 1];

            guest.ReconnectToSlot(address, port, selectedSlot.SlotId, password);

            if (!WaitForAdmission(guest))
            {
                ShowMessage(guest.LastErrorMessage ?? "Reconnection failed.");

                return;
            }

            RunGuestSession(guest, address, port, password);

            return;
        }
    }

    private static bool PromptReconnect(NetworkedGameClient guest, string address, int port, string? password)
    {
        while (true)
        {
            Console.Clear();

            Console.WriteLine("========== DISCONNECTED ==========");
            Console.WriteLine();

            Console.WriteLine(guest.LastErrorMessage ?? "Connection to the host was lost.");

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
                guest.Reconnect(address, port, password);

                if (WaitForAdmission(guest))
                    return true;

                ShowMessage(guest.LastErrorMessage ?? "Reconnection failed.");
            }
            catch (Exception exception)
            {
                ShowMessage(exception.Message);
            }

            if (!guest.Client.HasActiveGame)
                return false;
        }
    }

    private void RunSession(
        MultiplayerClient client,
        Action<object> send,
        Func<GameAction, string?> submitAction,
        Action update,
        Func<bool> isConnected,
        string connectionDescription,
        Func<string?>? getNetworkError = null)
    {
        var screen = new MultiplayerSessionScreen(_createGameScreen);
        screen.Run(client, send, submitAction, update, isConnected, connectionDescription, getNetworkError);
    }

    #endregion

}
