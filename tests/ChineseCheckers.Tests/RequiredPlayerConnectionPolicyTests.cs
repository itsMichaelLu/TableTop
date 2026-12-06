using System.Diagnostics;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using Xunit;
using ChineseCheckers.Actions;
using ChineseCheckers.Multiplayer;
using TableTop.Core;
using TableTop.Core.Identifiers;
using TableTop.Multiplayer.Actions;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Players;
using TableTop.Multiplayer.Sessions;
using TableTop.Networking.Clients;
using TableTop.Networking.Servers;

namespace ChineseCheckers.Tests;

public sealed class RequiredPlayerConnectionPolicyTests
{
    private sealed class TestContext : IDisposable
    {
        public MultiplayerServer Server { get; }

        public NetworkedGameClient[] Guests { get; }

        public MultiplayerClient HostClient => Server.LocalClient;

        public int PlayerCount => Guests.Length + 1;

        public ChineseCheckersGameController HostConfirmed
            => (ChineseCheckersGameController)HostClient.ConfirmedController!;

        public IEnumerable<MultiplayerClient> Clients
        {
            get
            {
                yield return HostClient;

                foreach (var guest in Guests)
                    yield return guest.Client;
            }
        }

        public TestContext(int playerCount = 2, int armDepth = 2)
        {
            Server = ChineseCheckersMultiplayerFactory.CreateServer(
                new ChineseCheckersConfiguration(playerCount, armDepth),
                "Host");

            Guests = Enumerable.Range(0, playerCount - 1)
                .Select(_ => ChineseCheckersMultiplayerFactory.CreateNetworkedClient())
                .ToArray();

            Server.Start(0);
        }

        public void Pump()
        {
            Server.Update();

            foreach (var guest in Guests)
                guest.Update();
        }

        public void PumpUntil(
            Func<bool> condition,
            int timeoutMilliseconds = 15000)
        {
            var stopwatch = Stopwatch.StartNew();

            while (true)
            {
                Pump();

                if (condition())
                    return;

                if (stopwatch.ElapsedMilliseconds >= timeoutMilliseconds)
                {
                    var errors = string.Join(
                        Environment.NewLine,
                        Guests.Select((guest, index) =>
                            $"Guest {index + 1}: {guest.LastErrorMessage}"));

                    throw new TimeoutException(
                        "Expected multiplayer state was not reached."
                        + Environment.NewLine
                        + errors);
                }

                Thread.Sleep(5);
            }
        }

        public MultiplayerClient GetClient(int clientIndex)
        {
            return clientIndex == 0
                ? HostClient
                : Guests[clientIndex - 1].Client;
        }

        public void Send(int clientIndex, object message)
        {
            if (clientIndex == 0)
                Server.SendLocal(message);
            else
                Guests[clientIndex - 1].Send(message);
        }

        public void JoinAll()
        {
            for (var i = 0; i < Guests.Length; i++)
            {
                Guests[i].Join(
                    "127.0.0.1",
                    Server.LocalPort,
                    $"Guest {i + 1}");
            }

            PumpUntil(() =>
                Guests.All(guest => guest.IsConnected)
                && Clients.All(client =>
                    client.LobbyState?.Players.Count == PlayerCount));
        }

        public void PrepareLobby(bool reverseSlots = false)
        {
            for (var i = 0; i < PlayerCount; i++)
            {
                var slotIndex = reverseSlots
                    ? PlayerCount - 1 - i
                    : i;

                Send(
                    i,
                    GetClient(i).CreateAssignSlotRequest(
                        new PlayerSlotId(slotIndex)));
            }

            PumpUntil(() =>
                Clients.All(client =>
                    client.LobbyState!.Players.All(player =>
                        player.AssignedSlotId is not null)));

            for (var i = 0; i < PlayerCount; i++)
            {
                Send(
                    i,
                    GetClient(i).CreateSetReadyRequest(true));
            }

            PumpUntil(() =>
                HostClient.CanStart
                && Clients.All(client => client.LobbyState!.CanStart));
        }

        public void StartGame(bool reverseSlots = false)
        {
            JoinAll();
            PrepareLobby(reverseSlots);

            Server.SendLocal(HostClient.CreateStartGameRequest());

            PumpUntil(() =>
                Clients.All(client =>
                    client.HasActiveGame && client.IsSynchronized));

        }

        public int GetCurrentClientIndex()
        {
            var currentPlayer = HostConfirmed.Turns.CurrentPlayerId;

            for (var i = 0; i < PlayerCount; i++)
            {
                if (GetClient(i).LocalGamePlayerId == currentPlayer)
                    return i;
            }

            throw new InvalidOperationException(
                "No client controls the current player.");
        }

        public ChineseCheckersGameController GetPredictedGame(int clientIndex)
        {
            return (ChineseCheckersGameController)
                GetClient(clientIndex).PredictedController!;
        }

        public void Dispose()
        {
            foreach (var guest in Guests)
                guest.Dispose();

            Server.Dispose();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisconnectPolicy_IsOptionalAndPausesOnlyWhenEnabled(bool enabled)
    {
        using var context = new TestContext();
        if (enabled)
        {
            context.Server.Host.SetRequiredPlayerConnectionPolicy(
                (controller, playerId) => controller.Turns.CurrentPlayerId == playerId);
        }

        context.StartGame(reverseSlots: true);
        var host = context.HostClient;
        var guest = context.Guests[0];
        Assert.Equal(guest.Client.LocalGamePlayerId, context.HostConfirmed.Turns.CurrentPlayerId);
        var playerId = guest.Client.LocalPlayerId;
        guest.Disconnect();
        context.PumpUntil(() => host.LobbyState!.Players.Any(p => p.Id == playerId && p.Status == LobbyPlayerStatus.Disconnected));

        if (enabled)
        {
            context.PumpUntil(() => context.HostConfirmed.Status == GameStatus.Paused);
            var blocked = context.Server.Host.ReceiveLifecycleRequest(host.ClientId,
                host.CreateLifecycleRequest(SessionLifecycleCommand.Resume));
            Assert.False(blocked.IsSuccess);
            Assert.Equal(GameStatus.Paused, context.HostConfirmed.Status);
            Assert.Equal(0L, host.ConfirmedRevision);
        }
        else
        {
            Assert.Equal(GameStatus.InProgress, context.HostConfirmed.Status);
        }

        guest.Reconnect("127.0.0.1", context.Server.LocalPort);
        context.PumpUntil(() => guest.IsConnected && guest.Client.IsSynchronized
            && host.LobbyState!.Players.All(p => p.Status == LobbyPlayerStatus.Connected));
        Assert.Equal(context.HostConfirmed.Status, guest.Client.ConfirmedController!.Status);
        Assert.Equal(host.ConfirmedRevision, guest.Client.ConfirmedRevision);
        if (enabled)
        {
            context.Server.SendLocal(host.CreateLifecycleRequest(SessionLifecycleCommand.Resume));
            context.PumpUntil(() => context.Clients.All(c => c.ConfirmedController!.Status == GameStatus.InProgress));
        }
    }

    [Fact]
    public void Policy_PausesWhenCommittedMoveMakesDisconnectedPlayerRequired()
    {
        using var context = new TestContext();
        context.Server.Host.SetRequiredPlayerConnectionPolicy((controller, playerId) => controller.Turns.CurrentPlayerId == playerId);
        context.StartGame();
        var host = context.HostClient;
        var guest = context.Guests[0];
        var disconnected = guest.Client.LocalPlayerId;
        var guestPlayerId = guest.Client.LocalGamePlayerId;
        guest.Disconnect();
        context.PumpUntil(() => host.LobbyState!.Players.Any(p => p.Id == disconnected && p.Status == LobbyPlayerStatus.Disconnected));
        Assert.Equal(GameStatus.InProgress, context.HostConfirmed.Status);

        var game = context.HostConfirmed;
        var actor = host.LocalGamePlayerId!.Value;
        var piece = game.GetPieces(actor).First(p => game.GetLegalMoveDestinations(p).Count > 0);
        var move = new MovePieceAction(actor, piece.Id, new[] { game.GetLegalMoveDestinations(piece)[0] });
        var result = host.SubmitAction(move);
        Assert.True(result.IsSuccess, result.ErrorMessage);
        context.Server.SendLocal(result.Request!);
        context.PumpUntil(() => host.ConfirmedRevision == 1 && context.HostConfirmed.Status == GameStatus.Paused);
        Assert.Equal(guestPlayerId, context.HostConfirmed.Turns.CurrentPlayerId);
        Assert.False(host.HasPendingAction);
        Assert.True(host.IsSynchronized);
    }
}
