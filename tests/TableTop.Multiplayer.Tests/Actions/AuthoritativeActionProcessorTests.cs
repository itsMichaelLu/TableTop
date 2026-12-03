using System;
using System.Collections.Generic;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
using TableTop.Core.Players;
using TableTop.Multiplayer.Actions;
using TableTop.Multiplayer.Adapters;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Multiplayer.Sessions;
using Xunit;

namespace TableTop.Multiplayer.Tests.Actions;

public sealed class AuthoritativeActionProcessorTests
{
    #region Test Infrastructure

    private sealed record TestActionData(
        PlayerId? Actor,
        int Value)
        : GameActionData("test.action", 1, Actor);

    private sealed record OtherActionData()
        : GameActionData("test.other", 1, null);

    private sealed class TestAction : GameAction
    {
        public int Value { get; }

        public TestAction(PlayerId? actor, int value)
            : base(actor)
        {
            Value = value;
        }

        public override GameActionData ToData() => new TestActionData(ActorPlayerId, Value);
    }

    private sealed class TestGameController : GameController
    {
        public PlayerId TestPlayerId { get; private set; }

        public int Total { get; private set; }

        public void Finish()
        {
            FinishGame();
        }

        protected override void InitializeGame()
        {
            TestPlayerId = State.Ids.CreatePlayerId();

            RegisterPlayer(new Player(TestPlayerId));
            StartTurn(TestPlayerId);
        }

        protected override bool ValidateAction(GameAction action, out string? errorMessage)
        {
            errorMessage = null;

            if (action is not TestAction testAction)
            {
                errorMessage = "Unsupported action.";
                return false;
            }

            if (testAction.ActorPlayerId != TestPlayerId)
            {
                errorMessage = "Invalid acting player.";
                return false;
            }

            if (testAction.Value <= 0)
            {
                errorMessage = "Value must be positive.";
                return false;
            }

            return true;
        }

        protected override void ExecuteAction(GameAction action)
        {
            Total += ((TestAction)action).Value;
        }

        protected override GameAction CreateActionFromData(GameActionData actionData)
        {
            if (actionData is not TestActionData data)
                throw new NotSupportedException();

            return new TestAction(data.Actor, data.Value);
        }

    }

    private sealed class TestAdapter : IGameMultiplayerAdapter
    {
        private readonly Dictionary<LobbyPlayerId, PlayerId> _mappings;

        public bool AllowActions { get; set; } = true;

        public IReadOnlyDictionary<LobbyPlayerId, PlayerId> PlayerMappings => _mappings;

        public TestAdapter(Lobby lobby, TestGameController controller, bool allowActions = true)
        {
            _mappings = new Dictionary<LobbyPlayerId, PlayerId>
            {
                [lobby.HostPlayerId] = controller.TestPlayerId
            };

            AllowActions = allowActions;
        }

        public bool TryGetGamePlayerId(LobbyPlayerId lobbyPlayerId, out PlayerId playerId)
        {
            return _mappings.TryGetValue(lobbyPlayerId, out playerId);
        }

        public GameAction CreateAction(GameActionData actionData)
        {
            if (actionData is not TestActionData data)
            {
                throw new InvalidGameActionDataException("Unsupported test action data.");
            }

            if (data.Actor is null)
            {
                throw new InvalidGameActionDataException("An acting player is required.");
            }

            return new TestAction(data.Actor, data.Value);
        }

        public bool CanPlayerSubmitAction(LobbyPlayerId lobbyPlayerId, GameAction action, out string? errorMessage)
        {
            if (!AllowActions)
            {
                errorMessage = "Actions are disabled.";
                return false;
            }

            if (!_mappings.TryGetValue(lobbyPlayerId, out var playerId))
            {
                errorMessage = "Player is not mapped to the game.";
                return false;
            }

            if (action.ActorPlayerId != playerId)
            {
                errorMessage = "Player cannot submit actions for another player.";
                return false;
            }

            errorMessage = null;
            return true;
        }
    }

    private sealed record TestContext(
        Lobby Lobby,
        ClientId ClientId,
        TestGameController Controller,
        TestAdapter Adapter,
        SessionManager SessionManager,
        GameSession Session,
        AuthoritativeActionProcessor Processor);

    private static TestContext CreateContext(bool allowActions = true, int maxCachedRequests = 4096)
    {
        var clientId = ClientId.New();
        var slotId = new PlayerSlotId(0);

        var configuration = new LobbyConfiguration(
        [
            new PlayerSlotDefinition(slotId, "Player")
        ]);

        var lobby = new Lobby(configuration, "Host", clientId);

        Assert.True(lobby.AssignSlot(lobby.HostPlayerId, slotId));
        Assert.True(lobby.SetReady(lobby.HostPlayerId, true));

        TestGameController? controller = null;
        TestAdapter? adapter = null;

        var sessionManager = new SessionManager(
            lobby,
            () => controller = new TestGameController(),
            (gameController, gameLobby) =>
                adapter = new TestAdapter(
                    gameLobby,
                    (TestGameController)gameController,
                    allowActions));

        var session = sessionManager.StartGame();

        Assert.NotNull(controller);
        Assert.NotNull(adapter);

        var processor = new AuthoritativeActionProcessor(session, lobby, maxCachedRequests);

        return new TestContext(lobby, clientId, controller, adapter, sessionManager, session, processor);
    }

    private static ActionRequest CreateRequest(TestContext context, long expectedRevision = 0, int value = 1)
    {
        return new ActionRequest(
            context.Session.Id,
            context.Session.RoundId,
            ActionRequestId.New(),
            expectedRevision,
            new TestActionData(context.Controller.TestPlayerId, value),
            context.Session.LifecycleVersion);
    }

    #endregion

    #region Action Submission and Deduplication Tests

    [Fact]
    public void Submit_ValidAction_CommitsAndReturnsHistoryEntry()
    {
        var context = CreateContext();
        var request = CreateRequest(context, value: 5);

        var result = context.Processor.Submit(context.ClientId, request);

        Assert.True(result.IsAccepted);
        Assert.False(result.WasDuplicate);
        Assert.Null(result.ErrorMessage);

        Assert.Equal(1, result.Revision);
        Assert.NotNull(result.CommittedEntry);
        Assert.Equal(1, context.Controller.Revision);
        Assert.Single(context.Controller.ActionHistory);

        Assert.Equal(result.CommittedEntry, context.Controller.ActionHistory[0]);

        Assert.Equal(5, context.Controller.Total);
    }

    [Fact]
    public void Submit_DuplicateRequest_DoesNotExecuteActionAgain()
    {
        var context = CreateContext();
        var request = CreateRequest(context, value: 5);

        var first = context.Processor.Submit(context.ClientId, request);

        var duplicate = context.Processor.Submit(context.ClientId, request);

        Assert.True(first.IsAccepted);
        Assert.True(duplicate.IsAccepted);
        Assert.True(duplicate.WasDuplicate);

        Assert.Equal(first.Revision, duplicate.Revision);
        Assert.Equal(first.CommittedEntry, duplicate.CommittedEntry);

        Assert.Equal(1, context.Controller.Revision);
        Assert.Single(context.Controller.ActionHistory);
        Assert.Equal(5, context.Controller.Total);
    }

    [Fact]
    public void Submit_ReusedRequestIdWithDifferentAction_IsRejected()
    {
        var context = CreateContext();
        var requestId = ActionRequestId.New();

        var firstRequest = new ActionRequest(
            context.Session.Id,
            context.Session.RoundId,
            requestId,
            0,
            new TestActionData(
                context.Controller.TestPlayerId,
                5));

        var differentRequest = new ActionRequest(
            context.Session.Id,
            context.Session.RoundId,
            requestId,
            0,
            new TestActionData(
                context.Controller.TestPlayerId,
                10));

        var first = context.Processor.Submit(context.ClientId, firstRequest);

        var second = context.Processor.Submit(context.ClientId, differentRequest);

        Assert.True(first.IsAccepted);
        Assert.False(second.IsAccepted);
        Assert.False(second.WasDuplicate);

        Assert.Equal(1, context.Controller.Revision);
        Assert.Equal(5, context.Controller.Total);
    }

    [Fact]
    public void Submit_UnknownClient_IsRejected()
    {
        var context = CreateContext();
        var request = CreateRequest(context);

        var result = context.Processor.Submit(ClientId.New(), request);

        Assert.False(result.IsAccepted);
        Assert.False(result.WasDuplicate);
        Assert.NotNull(result.ErrorMessage);

        Assert.Equal(0, context.Controller.Revision);
        Assert.Empty(context.Controller.ActionHistory);
    }

    [Fact]
    public void Submit_StaleRevision_IsRejected()
    {
        var context = CreateContext();
        var request = CreateRequest(context, expectedRevision: 1);

        var result = context.Processor.Submit(context.ClientId, request);

        Assert.False(result.IsAccepted);
        Assert.Equal(0, result.Revision);
        Assert.NotNull(result.ErrorMessage);

        Assert.Equal(0, context.Controller.Revision);
        Assert.Equal(0, context.Controller.Total);
    }

    [Fact]
    public void Submit_InvalidActionData_IsRejected()
    {
        var context = CreateContext();

        var request = new ActionRequest(
            context.Session.Id,
            context.Session.RoundId,
            ActionRequestId.New(),
            0,
            new OtherActionData(),
            context.Session.LifecycleVersion);

        var result = context.Processor.Submit(context.ClientId, request);

        Assert.False(result.IsAccepted);
        Assert.NotNull(result.ErrorMessage);

        Assert.Equal(0, context.Controller.Revision);
        Assert.Empty(context.Controller.ActionHistory);
    }

    [Fact]
    public void Submit_PlayerWithoutPermission_IsRejected()
    {
        var context = CreateContext(allowActions: false);
        var request = CreateRequest(context);

        var result = context.Processor.Submit(context.ClientId, request);

        Assert.False(result.IsAccepted);
        Assert.Equal("Actions are disabled.", result.ErrorMessage);

        Assert.Equal(0, context.Controller.Revision);
        Assert.Empty(context.Controller.ActionHistory);
    }

    [Fact]
    public void Submit_CoreRejectedAction_IsRejected()
    {
        var context = CreateContext();

        var request = CreateRequest(context, value: -1);

        var result = context.Processor.Submit(context.ClientId, request);

        Assert.False(result.IsAccepted);
        Assert.Equal(0, result.Revision);
        Assert.NotNull(result.ErrorMessage);

        Assert.Equal(0, context.Controller.Revision);
        Assert.Empty(context.Controller.ActionHistory);
    }

    [Fact]
    public void Submit_RejectedRequest_IsDeduplicated()
    {
        var context = CreateContext();

        var request = CreateRequest(context, expectedRevision: 5);

        var first = context.Processor.Submit(context.ClientId, request);

        // Advance the game revision after the first rejection.
        var validRequest = CreateRequest(context);

        var accepted = context.Processor.Submit(context.ClientId, validRequest);

        var duplicate = context.Processor.Submit(context.ClientId, request);

        Assert.False(first.IsAccepted);
        Assert.True(accepted.IsAccepted);

        Assert.False(duplicate.IsAccepted);
        Assert.True(duplicate.WasDuplicate);

        // The cached rejection is returned rather than reprocessed.
        Assert.Equal(first.Revision, duplicate.Revision);
        Assert.Equal(1, context.Controller.Revision);
    }

    #endregion

    #region Session and Round Validation Tests

    [Fact]
    public void Submit_PausedSession_IsRejected()
    {
        var context = CreateContext();

        context.Session.Pause();

        var pausedResult = context.Processor.Submit(context.ClientId, CreateRequest(context));

        Assert.False(pausedResult.IsAccepted);
        Assert.Equal(0, context.Controller.Revision);

        context.Session.Resume();

        var resumedResult = context.Processor.Submit(context.ClientId, CreateRequest(context));

        Assert.True(resumedResult.IsAccepted);
        Assert.Equal(1, context.Controller.Revision);
    }

    [Fact]
    public void Submit_ClosedSession_IsRejected()
    {
        var context = CreateContext();

        context.SessionManager.CancelGame();

        var result = context.Processor.Submit(context.ClientId, CreateRequest(context));

        Assert.False(result.IsAccepted);
        Assert.NotNull(result.ErrorMessage);

        Assert.Equal(0, context.Controller.Revision);
    }

    [Fact]
    public void Submit_PreviouslyAcceptedRequestAfterSessionClosure_IsRejected()
    {
        var context = CreateContext();
        var request = CreateRequest(context, value: 5);

        var accepted = context.Processor.Submit(context.ClientId, request);

        Assert.True(accepted.IsAccepted);
        Assert.Equal(1L, context.Controller.Revision);

        context.SessionManager.CancelGame();

        var duplicate = context.Processor.Submit(context.ClientId, request);

        Assert.False(duplicate.IsAccepted);
        Assert.False(duplicate.WasDuplicate);
        Assert.Null(duplicate.CommittedEntry);
        Assert.Equal("The game session is no longer active.", duplicate.ErrorMessage);

        Assert.Equal(1L, context.Controller.Revision);
        Assert.Single(context.Controller.ActionHistory);
        Assert.Equal(5, context.Controller.Total);
    }

    [Fact]
    public void Submit_OldRoundRequestAfterRematch_IsRejected()
    {
        var context = CreateContext();

        // Finish the first round.
        context.Controller.Finish();

        var oldRoundId = context.Session.RoundId;

        // Start a new round within the same session.
        var rematch = context.SessionManager.StartRematch();

        Assert.Same(context.Session, rematch);
        Assert.NotEqual(oldRoundId, rematch.RoundId);
        Assert.Equal(0, context.Controller.Revision);
        Assert.Equal(GameStatus.InProgress, context.Controller.Status);

        // Submit a request belonging to the previous round.
        var request = new ActionRequest(
            context.Session.Id,
            oldRoundId,
            ActionRequestId.New(),
            0,
            new TestActionData(
                context.Controller.TestPlayerId,
                5));

        var result = context.Processor.Submit(context.ClientId, request);

        Assert.False(result.IsAccepted);
        Assert.False(result.WasDuplicate);
        Assert.NotNull(result.ErrorMessage);

        // The new round must remain untouched.
        Assert.Equal(0, context.Controller.Revision);
        Assert.Empty(context.Controller.ActionHistory);
        Assert.Equal(0, context.Controller.Total);
    }

    [Fact]
    public void Submit_NewRoundRequestAfterRematch_IsAccepted()
    {
        var context = CreateContext();

        // Finish the first round.
        context.Controller.Finish();

        var oldRoundId = context.Session.RoundId;

        // Start a new round.
        var rematch = context.SessionManager.StartRematch();

        Assert.NotEqual(oldRoundId, rematch.RoundId);
        Assert.Equal(0, context.Controller.Revision);

        var request = CreateRequest(context, value: 5);

        var result = context.Processor.Submit(context.ClientId, request);

        Assert.True(result.IsAccepted);
        Assert.False(result.WasDuplicate);
        Assert.Null(result.ErrorMessage);

        Assert.Equal(1, result.Revision);
        Assert.NotNull(result.CommittedEntry);

        Assert.Equal(1, context.Controller.Revision);
        Assert.Single(context.Controller.ActionHistory);
        Assert.Equal(5, context.Controller.Total);
    }

    [Fact]
    public void Submit_RequestFromDifferentSession_IsRejected()
    {
        var context = CreateContext();

        var differentSessionId = Guid.NewGuid();

        Assert.NotEqual(Guid.Empty, differentSessionId);
        Assert.NotEqual(context.Session.Id, differentSessionId);

        var request = new ActionRequest(
            differentSessionId,
            context.Session.RoundId,
            ActionRequestId.New(),
            0,
            new TestActionData(
                context.Controller.TestPlayerId,
                5));

        var result = context.Processor.Submit(context.ClientId, request);

        Assert.False(result.IsAccepted);
        Assert.False(result.WasDuplicate);
        Assert.NotNull(result.ErrorMessage);

        Assert.Equal(0, context.Controller.Revision);
        Assert.Empty(context.Controller.ActionHistory);
        Assert.Equal(0, context.Controller.Total);
    }

    #endregion

}
