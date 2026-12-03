using System.Diagnostics;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
using TableTop.Core.Randomness;
using TableTop.Multiplayer.Actions;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Players;
using TableTop.Multiplayer.Sessions;
using TableTop.Networking.Clients;
using TableTop.Networking.Servers;
using SimpleRace.Actions;
using SimpleRace.Multiplayer;

namespace SimpleRace.Tests;

public sealed class SimpleRaceNetworkIntegrationTests
{
    private sealed class CountingRandomSource
        : IRandomSource
    {
        private readonly int _value;

        public int CallCount { get; private set; }

        public CountingRandomSource(int value = 4)
        {
            _value = value;
        }

        public int Next(
            int minInclusive,
            int maxExclusive)
        {
            CallCount++;

            return _value;
        }
    }

    private sealed class TestContext : IDisposable
    {
        public MultiplayerServer Server { get; }

        public NetworkedGameClient[] Guests { get; }

        public CountingRandomSource Random { get; }

        public MultiplayerClient HostClient
            => Server.LocalClient;

        public int PlayerCount
            => Guests.Length + 1;

        public SimpleRaceGameController HostConfirmed
            => (SimpleRaceGameController)
                HostClient.ConfirmedController!;

        public IEnumerable<MultiplayerClient> Clients
        {
            get
            {
                yield return HostClient;

                foreach (var guest in Guests)
                    yield return guest.Client;
            }
        }

        public TestContext(
            int playerCount = 2,
            int diceResult = 4)
        {
            Random = new CountingRandomSource(
                diceResult);

            Server =
                SimpleRaceMultiplayerFactory.CreateServer(
                    new SimpleRaceConfiguration(playerCount),
                    "Host",
                    random: Random);

            Guests = Enumerable
                .Range(0, playerCount - 1)
                .Select(_ =>
                    SimpleRaceMultiplayerFactory
                        .CreateNetworkedClient())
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

                if (stopwatch.ElapsedMilliseconds
                    >= timeoutMilliseconds)
                {
                    var errors = string.Join(
                        Environment.NewLine,
                        Guests.Select(
                            (guest, index) =>
                                $"Guest {index + 1}: " +
                                guest.LastErrorMessage));

                    throw new TimeoutException(
                        "Expected multiplayer state " +
                        "was not reached." +
                        Environment.NewLine +
                        errors);
                }

                Thread.Sleep(5);
            }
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
                    client.LobbyState?.Players.Count
                        == PlayerCount));
        }

        public void Send(
            int clientIndex,
            object message)
        {
            if (clientIndex == 0)
            {
                Server.SendLocal(message);
                return;
            }

            Guests[clientIndex - 1].Send(message);
        }

        public MultiplayerClient GetClient(
            int clientIndex)
        {
            return clientIndex == 0
                ? HostClient
                : Guests[clientIndex - 1].Client;
        }

        public void PrepareLobby(
            bool reverseSlots = false)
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
                    client.LobbyState!.Players.All(
                        player =>
                            player.AssignedSlotId is not null)));

            for (var i = 0; i < PlayerCount; i++)
            {
                Send(
                    i,
                    GetClient(i).CreateSetReadyRequest(true));
            }

            PumpUntil(() =>
                HostClient.CanStart
                && Clients.All(client =>
                    client.LobbyState!.CanStart));
        }

        public void StartGame(
            bool reverseSlots = false)
        {
            JoinAll();
            PrepareLobby(reverseSlots);

            Server.SendLocal(
                HostClient.CreateStartGameRequest());

            PumpUntil(() =>
                Clients.All(client =>
                    client.HasActiveGame
                    && client.IsSynchronized));

            AssertSynchronized();
        }

        public int GetCurrentClientIndex()
        {
            var currentPlayer =
                HostConfirmed.Turns.CurrentPlayerId;

            for (var i = 0; i < PlayerCount; i++)
            {
                if (GetClient(i).LocalGamePlayerId
                    == currentPlayer)
                {
                    return i;
                }
            }

            throw new InvalidOperationException(
                "No client controls the current player.");
        }

        public ActionRequest SubmitRoll(
            int clientIndex)
        {
            var client = GetClient(clientIndex);

            var result = client.SubmitAction(
                new RollDiceAction(
                    client.LocalGamePlayerId!.Value));

            Assert.True(
                result.IsSuccess,
                result.ErrorMessage);

            var request = result.Request!;

            Send(clientIndex, request);

            return request;
        }

        public void RollCurrentPlayer()
        {
            var expectedRevision =
                HostConfirmed.Revision + 1;

            SubmitRoll(GetCurrentClientIndex());

            WaitForRevision(expectedRevision);

            AssertSynchronized();
        }

        public void WaitForRevision(long revision)
        {
            PumpUntil(() =>
                Clients.All(client =>
                    client.ConfirmedRevision == revision
                    && client.PredictedRevision == revision
                    && client.IsSynchronized
                    && !client.HasPendingAction));
        }

        public void AssertSynchronized()
        {
            var expected = HostConfirmed;

            foreach (var client in Clients)
            {
                Assert.True(client.IsSynchronized);
                Assert.False(client.HasPendingAction);

                var confirmed =
                    Assert.IsType<SimpleRaceGameController>(
                        client.ConfirmedController);

                var predicted =
                    Assert.IsType<SimpleRaceGameController>(
                        client.PredictedController);

                AssertEquivalent(expected, confirmed);
                AssertEquivalent(expected, predicted);
            }
        }

        private static void AssertEquivalent(
            SimpleRaceGameController expected,
            SimpleRaceGameController actual)
        {
            Assert.Equal(
                expected.Configuration,
                actual.Configuration);

            Assert.Equal(expected.Status, actual.Status);
            Assert.Equal(expected.Revision, actual.Revision);

            Assert.Equal(
                expected.LastDiceResult,
                actual.LastDiceResult);

            Assert.Equal(
                expected.WinnerPlayerId,
                actual.WinnerPlayerId);

            Assert.Equal(
                expected.Turns.CurrentPlayerId,
                actual.Turns.CurrentPlayerId);

            Assert.Equal(
                expected.PlayerOrder.ToArray(),
                actual.PlayerOrder.ToArray());

            Assert.Equal(
                expected.ActionHistory.ToArray(),
                actual.ActionHistory.ToArray());

            foreach (var playerId in expected.PlayerOrder)
            {
                Assert.Equal(
                    expected.GetPiece(playerId).Id,
                    actual.GetPiece(playerId).Id);

                Assert.Equal(
                    expected.GetPiecePosition(playerId),
                    actual.GetPiecePosition(playerId));
            }
        }

        public void Dispose()
        {
            foreach (var guest in Guests)
                guest.Dispose();

            Server.Dispose();
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void StartGame_AllClientsRestoreConfiguration(
        int playerCount)
    {
        using var context = new TestContext(playerCount);

        context.StartGame();

        foreach (var client in context.Clients)
        {
            var game =
                (SimpleRaceGameController)
                    client.ConfirmedController!;

            Assert.Equal(
                playerCount,
                game.Configuration.PlayerCount);

            Assert.Equal(
                playerCount,
                client.PlayerMappings.Count);

            Assert.Equal(
                playerCount,
                game.Board.GetPosition(new PositionId(0))
                    .Objects.Count);
        }

        Assert.Equal(0, context.Random.CallCount);
    }

    [Fact]
    public void StartGame_EveryClientControlsUniquePlayer()
    {
        using var context = new TestContext(8);

        context.StartGame();

        var playerIds = context.Clients
            .Select(client => client.LocalGamePlayerId)
            .ToArray();

        Assert.All(
            playerIds,
            playerId => Assert.NotNull(playerId));

        Assert.Equal(
            8,
            playerIds.Distinct().Count());
    }

    [Fact]
    public void StartGame_HostDoesNotNeedFirstSlot()
    {
        using var context = new TestContext(8);

        context.StartGame(reverseSlots: true);

        Assert.Equal(
            context.HostConfirmed.PlayerOrder[7],
            context.HostClient.LocalGamePlayerId);

        Assert.Equal(
            context.Guests[6].Client.LocalGamePlayerId,
            context.HostConfirmed.Turns.CurrentPlayerId);

        Assert.Equal(
            7,
            context.GetCurrentClientIndex());

        context.RollCurrentPlayer();

        Assert.Equal(1L, context.HostConfirmed.Revision);
        Assert.Equal(1, context.Random.CallCount);
    }

    [Fact]
    public void HostRoll_IsNotPredicted()
    {
        using var context = new TestContext(8);

        context.StartGame();

        var playerId =
            context.HostClient.LocalGamePlayerId!.Value;

        context.SubmitRoll(0);

        Assert.True(
            context.HostClient.HasPendingAction);

        Assert.Equal(
            0L,
            context.HostClient.ConfirmedRevision);

        Assert.Equal(
            0L,
            context.HostClient.PredictedRevision);

        var predicted =
            (SimpleRaceGameController)
                context.HostClient.PredictedController!;

        Assert.Equal(
            new PositionId(0),
            predicted.GetPiecePosition(playerId));

        Assert.Null(predicted.LastDiceResult);
        Assert.Equal(0, context.Random.CallCount);

        context.WaitForRevision(1);

        Assert.Equal(1, context.Random.CallCount);

        context.AssertSynchronized();
    }

    [Fact]
    public void GuestRoll_IsNotPredicted()
    {
        using var context = new TestContext(8);

        context.StartGame();

        context.RollCurrentPlayer();

        var guest = context.Guests[0];

        var playerId =
            guest.Client.LocalGamePlayerId!.Value;

        var result = guest.SubmitAction(
            new RollDiceAction(playerId));

        Assert.True(result.IsSuccess);
        Assert.True(guest.Client.HasPendingAction);

        Assert.Equal(
            1L,
            guest.Client.ConfirmedRevision);

        Assert.Equal(
            1L,
            guest.Client.PredictedRevision);

        Assert.Equal(1, context.Random.CallCount);

        var predicted =
            (SimpleRaceGameController)
                guest.Client.PredictedController!;

        Assert.Equal(
            new PositionId(0),
            predicted.GetPiecePosition(playerId));

        context.WaitForRevision(2);

        Assert.Equal(2, context.Random.CallCount);

        context.AssertSynchronized();
    }

    [Fact]
    public void RollDice_AllEightClientsReceiveSameOutcome()
    {
        using var context = new TestContext(
            8,
            diceResult: 5);

        context.StartGame();

        context.RollCurrentPlayer();

        foreach (var client in context.Clients)
        {
            var game =
                (SimpleRaceGameController)
                    client.ConfirmedController!;

            var entry = Assert.Single(
                game.ActionHistory);

            var data =
                Assert.IsType<DiceRolledActionData>(
                    entry.ActionData);

            Assert.Equal(5, data.DiceResult);
            Assert.Equal(5, game.LastDiceResult);

            Assert.Equal(
                new PositionId(5),
                game.GetPiecePosition(
                    game.PlayerOrder[0]));
        }

        Assert.Equal(1, context.Random.CallCount);
    }

    [Fact]
    public void RollDice_EightPlayersCompleteTwoRounds()
    {
        using var context = new TestContext(8);

        context.StartGame();

        for (var i = 0; i < 16; i++)
        {
            Assert.Equal(
                context.HostConfirmed.PlayerOrder[i % 8],
                context.HostConfirmed.Turns.CurrentPlayerId);

            context.RollCurrentPlayer();
        }

        Assert.Equal(16, context.Random.CallCount);
        Assert.Equal(16L, context.HostConfirmed.Revision);

        foreach (var playerId
                 in context.HostConfirmed.PlayerOrder)
        {
            Assert.Equal(
                new PositionId(8),
                context.HostConfirmed
                    .GetPiecePosition(playerId));
        }

        Assert.Equal(
            8,
            context.HostConfirmed.Board
                .GetPosition(new PositionId(8))
                .Objects.Count);
    }

    [Fact]
    public void RollDice_WrongTurn_IsRejectedLocally()
    {
        using var context = new TestContext(8);

        context.StartGame();

        var guest = context.Guests[0];

        var result = guest.SubmitAction(
            new RollDiceAction(
                guest.Client.LocalGamePlayerId!.Value));

        Assert.False(result.IsSuccess);
        Assert.False(guest.Client.HasPendingAction);

        Assert.Equal(0, context.Random.CallCount);

        context.AssertSynchronized();
    }

    [Fact]
    public void RollDice_AnotherPlayersIdentity_IsRejected()
    {
        using var context = new TestContext(8);

        context.StartGame();

        var result = context.Guests[0].SubmitAction(
            new RollDiceAction(
                context.HostClient.LocalGamePlayerId!.Value));

        Assert.False(result.IsSuccess);
        Assert.Equal(0, context.Random.CallCount);

        context.AssertSynchronized();
    }

    [Fact]
    public void DiceRolled_FabricatedOutcome_IsRejectedLocally()
    {
        using var context = new TestContext(8);

        context.StartGame();

        var result = context.HostClient.SubmitAction(
            new DiceRolledAction(
                context.HostClient.LocalGamePlayerId!.Value,
                6));

        Assert.False(result.IsSuccess);
        Assert.False(context.HostClient.HasPendingAction);
        Assert.Equal(0, context.Random.CallCount);

        context.AssertSynchronized();
    }

    [Fact]
    public void PendingRoll_SecondRequest_IsRejected()
    {
        using var context = new TestContext(8);

        context.StartGame();

        context.SubmitRoll(0);

        var second = context.HostClient.SubmitAction(
            new RollDiceAction(
                context.HostClient.LocalGamePlayerId!.Value));

        Assert.False(second.IsSuccess);

        context.WaitForRevision(1);

        Assert.Equal(1, context.Random.CallCount);

        context.AssertSynchronized();
    }

    [Fact]
    public void DuplicateRollRequest_DoesNotRollAgain()
    {
        using var context = new TestContext(8);

        context.StartGame();

        var request = context.SubmitRoll(0);

        // Submit the exact same request again.
        context.Server.SendLocal(request);

        context.WaitForRevision(1);

        // Advance through the other seven players.
        for (var i = 0; i < 7; i++)
            context.RollCurrentPlayer();

        Assert.Equal(8, context.Random.CallCount);

        // The host is now eligible to roll again.
        // Resend the original request before a new one.
        context.Server.SendLocal(request);

        context.RollCurrentPlayer();

        Assert.Equal(9, context.Random.CallCount);
        Assert.Equal(9L, context.HostConfirmed.Revision);

        context.AssertSynchronized();
    }

    [Fact]
    public void RollDice_CompleteEightPlayerGame()
    {
        using var context = new TestContext(
            8,
            diceResult: 6);

        context.StartGame();

        // Three complete rounds, then player one wins.
        for (var i = 0; i < 25; i++)
            context.RollCurrentPlayer();

        Assert.Equal(
            GameStatus.Finished,
            context.HostConfirmed.Status);

        Assert.Equal(
            context.HostConfirmed.PlayerOrder[0],
            context.HostConfirmed.WinnerPlayerId);

        Assert.Equal(25, context.Random.CallCount);
        Assert.Equal(25L, context.HostConfirmed.Revision);

        context.AssertSynchronized();
    }

    [Fact]
    public void Rematch_AllEightPlayersReset()
    {
        using var context = new TestContext(
            8,
            diceResult: 6);

        context.StartGame();

        for (var i = 0; i < 25; i++)
            context.RollCurrentPlayer();

        var previousRoundId =
            context.HostClient.RoundId;

        context.Server.SendLocal(
            context.HostClient.CreateLifecycleRequest(
                SessionLifecycleCommand.Rematch));

        context.PumpUntil(() =>
            context.Clients.All(client =>
                client.RoundId != previousRoundId
                && client.ConfirmedRevision == 0
                && client.ConfirmedController?.Status
                    == GameStatus.InProgress
                && client.IsSynchronized));

        foreach (var playerId
                 in context.HostConfirmed.PlayerOrder)
        {
            Assert.Equal(
                new PositionId(0),
                context.HostConfirmed
                    .GetPiecePosition(playerId));
        }

        Assert.Null(context.HostConfirmed.LastDiceResult);
        Assert.Null(context.HostConfirmed.WinnerPlayerId);

        Assert.Equal(
            8,
            context.HostConfirmed.Configuration.PlayerCount);

        Assert.Equal(25, context.Random.CallCount);

        context.RollCurrentPlayer();

        Assert.Equal(26, context.Random.CallCount);

        context.AssertSynchronized();
    }

    [Fact]
    public void MultipleDisconnectedPlayers_ReconnectInReverseOrder()
    {
        using var context = new TestContext(8);

        context.StartGame();

        for (var i = 0; i < 10; i++)
            context.RollCurrentPlayer();

        var firstGuest = context.Guests[1];
        var secondGuest = context.Guests[5];

        var firstLobbyPlayerId =
            firstGuest.Client.LocalPlayerId;

        var secondLobbyPlayerId =
            secondGuest.Client.LocalPlayerId;

        var firstGamePlayerId =
            firstGuest.Client.LocalGamePlayerId;

        var secondGamePlayerId =
            secondGuest.Client.LocalGamePlayerId;

        firstGuest.Disconnect();
        secondGuest.Disconnect();

        context.PumpUntil(() =>
            context.HostClient.LobbyState!.Players.Count(
                player =>
                    player.Status
                        == LobbyPlayerStatus.Disconnected)
                == 2);

        context.Server.SendLocal(
            context.HostClient.CreateLifecycleRequest(
                SessionLifecycleCommand.Pause));

        context.PumpUntil(() =>
            context.HostConfirmed.Status
                == GameStatus.Paused);

        // Reconnect in the opposite order.
        secondGuest.Reconnect(
            "127.0.0.1",
            context.Server.LocalPort);

        context.PumpUntil(() =>
            secondGuest.IsConnected
            && secondGuest.Client.IsSynchronized);

        firstGuest.Reconnect(
            "127.0.0.1",
            context.Server.LocalPort);

        context.PumpUntil(() =>
            firstGuest.IsConnected
            && firstGuest.Client.IsSynchronized);

        Assert.Equal(
            firstLobbyPlayerId,
            firstGuest.Client.LocalPlayerId);

        Assert.Equal(
            secondLobbyPlayerId,
            secondGuest.Client.LocalPlayerId);

        Assert.Equal(
            firstGamePlayerId,
            firstGuest.Client.LocalGamePlayerId);

        Assert.Equal(
            secondGamePlayerId,
            secondGuest.Client.LocalGamePlayerId);

        context.PumpUntil(() =>
            context.Clients.All(client =>
                client.LobbyState!.Players.All(
                    player =>
                        player.Status
                            == LobbyPlayerStatus.Connected)
                && client.ConfirmedController?.Status
                    == GameStatus.Paused));

        context.AssertSynchronized();

        context.Server.SendLocal(
            context.HostClient.CreateLifecycleRequest(
                SessionLifecycleCommand.Resume));

        context.PumpUntil(() =>
            context.Clients.All(client =>
                client.ConfirmedController?.Status
                    == GameStatus.InProgress
                && client.IsSynchronized));

        context.RollCurrentPlayer();

        Assert.Equal(11, context.Random.CallCount);
        Assert.Equal(11L, context.HostConfirmed.Revision);

        context.AssertSynchronized();
    }

    [Fact]
    public void FabricatedDiceOutcome_HostRejectsRawRequest()
    {
        using var context = new TestContext(8);

        context.StartGame();

        // Advance to the first guest's turn.
        context.RollCurrentPlayer();

        var guest = context.Guests[0];

        var request = new ActionRequest(
            guest.Client.SessionId!.Value,
            guest.Client.RoundId!.Value,
            ActionRequestId.New(),
            guest.Client.ConfirmedRevision!.Value,
            new DiceRolledActionData(
                guest.Client.LocalGamePlayerId!.Value,
                6),
            guest.Client.LifecycleVersion!.Value);

        // Bypass local action validation.
        guest.Send(request);

        // Follow the invalid request with a legitimate request.
        // Both travel through the same reliable ordered connection.
        context.RollCurrentPlayer();

        Assert.Equal(2, context.Random.CallCount);
        Assert.Equal(2L, context.HostConfirmed.Revision);

        var data = Assert.IsType<DiceRolledActionData>(
            context.HostConfirmed.ActionHistory[1].ActionData);

        Assert.Equal(4, data.DiceResult);

        context.AssertSynchronized();
    }

    [Fact]
    public void ImpersonatedPlayer_HostRejectsRawRequest()
    {
        using var context = new TestContext(8);

        context.StartGame();

        var guest = context.Guests[0];

        var request = new ActionRequest(
            guest.Client.SessionId!.Value,
            guest.Client.RoundId!.Value,
            ActionRequestId.New(),
            guest.Client.ConfirmedRevision!.Value,
            new RollDiceActionData(
                context.HostClient.LocalGamePlayerId!.Value),
            guest.Client.LifecycleVersion!.Value);

        guest.Send(request);

        // Send a valid host request.
        context.RollCurrentPlayer();

        // Send a valid request from the same guest connection.
        context.RollCurrentPlayer();

        Assert.Equal(2, context.Random.CallCount);
        Assert.Equal(2L, context.HostConfirmed.Revision);

        context.AssertSynchronized();
    }

    [Fact]
    public void StaleRevision_DoesNotGenerateRandomness()
    {
        using var context = new TestContext(8);

        context.StartGame();

        context.RollCurrentPlayer();

        var guest = context.Guests[0];

        var request = new ActionRequest(
            guest.Client.SessionId!.Value,
            guest.Client.RoundId!.Value,
            ActionRequestId.New(),
            0,
            new RollDiceActionData(
                guest.Client.LocalGamePlayerId!.Value),
            guest.Client.LifecycleVersion!.Value);

        guest.Send(request);

        context.RollCurrentPlayer();

        Assert.Equal(2, context.Random.CallCount);
        Assert.Equal(2L, context.HostConfirmed.Revision);

        context.AssertSynchronized();
    }

    [Fact]
    public void DuplicateGuestRequest_DoesNotGenerateAnotherOutcome()
    {
        using var context = new TestContext(8);

        context.StartGame();

        context.RollCurrentPlayer();

        var request = context.SubmitRoll(1);

        context.Guests[0].Send(request);

        context.WaitForRevision(2);

        // Advance until it is the first guest's turn again.
        for (var i = 0; i < 7; i++)
            context.RollCurrentPlayer();

        Assert.Equal(9, context.Random.CallCount);

        context.Guests[0].Send(request);

        context.RollCurrentPlayer();

        Assert.Equal(10, context.Random.CallCount);
        Assert.Equal(10L, context.HostConfirmed.Revision);

        context.AssertSynchronized();
    }

}