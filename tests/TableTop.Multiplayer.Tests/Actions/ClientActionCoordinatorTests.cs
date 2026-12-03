using System;
using System.Collections.Generic;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
using TableTop.Core.Players;
using TableTop.Core.Snapshots;
using TableTop.Multiplayer.Actions;
using TableTop.Multiplayer.Adapters;
using TableTop.Multiplayer.Connections;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Lobbies.Commands;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Multiplayer.Sessions;
using TableTop.Multiplayer.Synchronization;
using TableTop.Multiplayer.Lobbies.Players;
using TableTop.Multiplayer.Hosting;
using Xunit;

namespace TableTop.Multiplayer.Tests.Actions;

public sealed class ClientActionCoordinatorTests
{
    #region Test Infrastructure

    private sealed record TestActionData(
        PlayerId Player,
        int Amount,
        bool SupportsPrediction = true)
        : GameActionData("test.add", 1, Player);

    private sealed class TestAction : GameAction
    {
        public int Amount { get; }

        public override bool SupportsPrediction { get; }

        public TestAction(PlayerId playerId, int amount, bool supportsPrediction = true)
            : base(playerId)
        {
            Amount = amount;
            SupportsPrediction = supportsPrediction;
        }

        public override GameActionData ToData()
        {
            return new TestActionData(ActorPlayerId!.Value, Amount, SupportsPrediction);
        }
    }

    private sealed record TestSnapshotData(
        PlayerId PlayerId,
        int Total)
        : GameSnapshotData;

    private sealed class TestController : GameController
    {
        public PlayerId PlayerId { get; private set; }

        public int Total { get; private set; }

        protected override void InitializeGame()
        {
            Total = 0;

            PlayerId = State.Ids.CreatePlayerId();

            RegisterPlayer(new Player(PlayerId));

            StartTurn(PlayerId);
        }

        public void Finish()
        {
            FinishGame();
        }

        protected override bool ValidateAction(GameAction action, out string? errorMessage)
        {
            if (action is not TestAction testAction || testAction.ActorPlayerId != PlayerId || testAction.Amount <= 0)
            {
                errorMessage = "Invalid test action.";
                return false;
            }

            errorMessage = null;
            return true;
        }

        protected override void ExecuteAction(GameAction action)
        {
            Total += ((TestAction)action).Amount;
        }

        protected override GameAction CreateActionFromData(GameActionData actionData)
        {
            var data = (TestActionData)actionData;

            return new TestAction(data.Player, data.Amount, data.SupportsPrediction);
        }

        protected override object
            CaptureGameSpecificTransactionState()
        {
            return Total;
        }

        protected override void
            RestoreGameSpecificTransactionState(object? state)
        {
            Total = (int)state!;
        }

        protected override GameSnapshotData
            CaptureGameSnapshotData()
        {
            return new TestSnapshotData(PlayerId, Total);
        }

        protected override void RestoreGameSnapshotData(GameSnapshotData gameData)
        {
            var snapshot = (TestSnapshotData)gameData;

            PlayerId = snapshot.PlayerId;

            Total = snapshot.Total;

            RegisterPlayer(new Player(PlayerId));
        }
    }

    private sealed class TestAdapter : IGameMultiplayerAdapter
    {
        public IReadOnlyDictionary<LobbyPlayerId, PlayerId>
            PlayerMappings
        { get; }

        public TestAdapter(LobbyPlayerId lobbyPlayerId, PlayerId playerId)
        {
            PlayerMappings = new Dictionary<LobbyPlayerId, PlayerId>
                {
                    [lobbyPlayerId] = playerId
                };
        }

        public bool TryGetGamePlayerId(LobbyPlayerId lobbyPlayerId, out PlayerId playerId)
        {
            return PlayerMappings.TryGetValue(lobbyPlayerId, out playerId);
        }

        public GameAction CreateAction(GameActionData actionData)
        {
            if (actionData is not TestActionData data)
            {
                throw new InvalidGameActionDataException("Unsupported action data.");
            }

            return new TestAction(data.Player, data.Amount, data.SupportsPrediction);
        }

        public bool CanPlayerSubmitAction(LobbyPlayerId lobbyPlayerId, GameAction action, out string? errorMessage)
        {
            if (!TryGetGamePlayerId(lobbyPlayerId, out var playerId) || action.ActorPlayerId != playerId)
            {
                errorMessage = "Invalid acting player.";
                return false;
            }

            errorMessage = null;
            return true;
        }
    }

    private sealed class TestContext
    {
        public TestController Host { get; } = new();

        public LobbyPlayerId LobbyPlayerId { get; }
            = new(Guid.NewGuid());

        public ClientActionCoordinator Client { get; }

        public TestController Confirmed => (TestController)Client.ConfirmedController;

        public TestController Predicted => (TestController)Client.PredictedController;

        public TestContext()
        {
            Host.Start();

            Client = new ClientActionCoordinator(
                Guid.NewGuid(),
                Guid.NewGuid(),
                LobbyPlayerId,
                Host.CaptureSnapshot(),
                () => new TestController(),
                controller => new TestAdapter(
                    LobbyPlayerId,
                    ((TestController)controller).PlayerId));
        }

        public ClientActionSubmissionResult Submit(int amount)
        {
            return Client.Submit(new TestAction(Host.PlayerId, amount));
        }

        public CommittedAction Commit(int amount, ActionRequestId? requestId = null)
        {
            var result = Host.TryExecuteAction(new TestAction(Host.PlayerId, amount));

            Assert.True(result.IsSuccess);

            return new CommittedAction(
                Client.SessionId,
                Client.RoundId,
                LobbyPlayerId,
                requestId ?? ActionRequestId.New(),
                Host.ActionHistory[
                    Host.ActionHistory.Count - 1]);
        }

        public ActionResponse Accept(ActionRequest request)
        {
            var data = (TestActionData)request.ActionData;

            var committed = Commit(data.Amount, request.RequestId);

            return new ActionResponse(
                Client.SessionId,
                Client.RoundId,
                request.RequestId,
                ActionSubmissionResult.Accepted(
                    committed.Entry));
        }

        public ActionResponse Reject(ActionRequest request)
        {
            return new ActionResponse(
                Client.SessionId,
                Client.RoundId,
                request.RequestId,
                ActionSubmissionResult.Rejected(
                    Host.Revision,
                    "Rejected by host."));
        }
    }

    private sealed class IntegrationContext
    {
        public ClientId ClientId { get; }
            = ClientId.New();

        public Lobby Lobby { get; }

        public SessionManager SessionManager { get; }

        public GameSession Session { get; }

        public HostActionCoordinator Host { get; }

        public ClientActionCoordinator Client { get; }

        public ClientActionCoordinator Observer { get; }

        public TestController HostController => (TestController)Session.Controller;

        public TestController Confirmed => (TestController)Client.ConfirmedController;

        public TestController Predicted => (TestController)Client.PredictedController;

        public HostSessionCoordinator Lifecycle { get; }

        public IntegrationContext()
        {
            var slotId = new PlayerSlotId(0);

            var configuration = new LobbyConfiguration(
            [
                new PlayerSlotDefinition(slotId, "Player")
            ]);

            Lobby = new Lobby(configuration, "Host", ClientId);

            Assert.True(Lobby.AssignSlot(Lobby.HostPlayerId, slotId));

            Assert.True(Lobby.SetReady(Lobby.HostPlayerId, true));

            SessionManager = new SessionManager(
                Lobby,
                () => new TestController(),
                (controller, lobby) => new TestAdapter(
                    lobby.HostPlayerId,
                    ((TestController)controller).PlayerId));

            Session = SessionManager.StartGame();

            Host = new HostActionCoordinator(Session, Lobby);

            Lifecycle = new HostSessionCoordinator(SessionManager);

            Client = CreateClient();

            Observer = CreateClient();
        }

        private ClientActionCoordinator CreateClient()
        {
            return new ClientActionCoordinator(
                Session.Id,
                Session.RoundId,
                Lobby.HostPlayerId,
                HostController.CaptureSnapshot(),
                () => new TestController(),
                controller => new TestAdapter(
                    Lobby.HostPlayerId,
                    ((TestController)controller).PlayerId));
        }

        public ActionRequest CreateRequest(int amount)
        {
            return new ActionRequest(
                Session.Id,
                Session.RoundId,
                ActionRequestId.New(),
                HostController.Revision,
                new TestActionData(HostController.PlayerId, amount),
                Session.LifecycleVersion);
        }

        public HostActionDispatch Commit(int amount)
        {
            var dispatch = Host.ReceiveActionRequest(ClientId, CreateRequest(amount));

            Assert.True(dispatch.Response.Result.IsAccepted);
            Assert.NotNull(dispatch.Broadcast);

            return dispatch;
        }

        public SessionLifecycleResult ExecuteLifecycle(SessionLifecycleCommand command)
        {
            return Lifecycle.ReceiveRequest(ClientId, Client.CreateLifecycleRequest(command));
        }

        public void BroadcastLifecycle(SessionLifecycleResult result)
        {
            Assert.True(result.IsSuccess);

            Assert.NotNull(result.State);

            Assert.True(Client.ReceiveLifecycleState(result.State!));

            Assert.True(Observer.ReceiveLifecycleState(result.State!));
        }
    }

    private sealed class MultiplayerHostContext
    {
        public ClientId HostClientId { get; }
            = ClientId.New();

        public MultiplayerHost Host { get; }

        public LobbyPlayerId HostPlayerId => Host.HostPlayerId;

        public MultiplayerHostContext()
        {
            var configuration = new LobbyConfiguration(
            [
                new PlayerSlotDefinition(new PlayerSlotId(0), "Player")
            ]);

            Host = new MultiplayerHost(
                configuration,
                "Host",
                HostClientId,
                () => new TestController(),
                (controller, lobby) =>
                    new TestAdapter(
                        lobby.HostPlayerId,
                        ((TestController)controller).PlayerId));
        }

        public void PrepareLobby()
        {
            var assignment = Host.ReceiveLobbyCommand(
                HostClientId,
                new LobbyCommandRequest(
                    Host.LobbyId,
                    LobbyCommand.AssignSlot,
                    SlotId: new PlayerSlotId(0)));

            Assert.True(assignment.IsSuccess);

            var readiness = Host.ReceiveLobbyCommand(
                HostClientId,
                new LobbyCommandRequest(
                    Host.LobbyId,
                    LobbyCommand.SetReady,
                    IsReady: true));

            Assert.True(readiness.IsSuccess);
        }

        public GameStartRequest CreateStartRequest()
        {
            var lobbyState = Host.CaptureLobbyState();

            return new GameStartRequest(lobbyState.LobbyId, lobbyState.StateVersion);
        }

        public GameSessionState StartGame()
        {
            PrepareLobby();

            var result = Host.StartGame(HostClientId, CreateStartRequest());

            Assert.True(result.IsSuccess);

            Assert.NotNull(result.SessionState);

            return result.SessionState!;
        }

        public ClientActionCoordinator CreateClient(GameSessionState state)
        {
            var mapping = Assert.Single(state.PlayerMappings);

            return new ClientActionCoordinator(
                state.SessionId,
                state.RoundId,
                HostPlayerId,
                state.Snapshot,
                () => new TestController(),
                controller => new TestAdapter(mapping.LobbyPlayerId, mapping.PlayerId),
                state.LifecycleVersion);
        }
    }

    #endregion

    #region Prediction and Reconciliation Tests

    [Fact]
    public void Submit_ValidAction_UpdatesOnlyPrediction()
    {
        var context = new TestContext();

        var result = context.Submit(5);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Request);

        Assert.Equal(0, context.Confirmed.Total);
        Assert.Equal(5, context.Predicted.Total);

        Assert.Equal(0L, context.Client.ConfirmedRevision);
        Assert.Equal(1L, context.Client.PredictedRevision);

        Assert.Empty(context.Confirmed.ActionHistory);
        Assert.True(context.Client.HasPendingAction);
    }

    [Fact]
    public void Submit_NonPredictableAction_PreservesConfirmedState()
    {
        var context = new TestContext();

        var result = context.Client.Submit(new TestAction(context.Host.PlayerId, 5, supportsPrediction: false));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Request);
        Assert.True(context.Client.HasPendingAction);

        Assert.Equal(0, context.Confirmed.Total);
        Assert.Equal(0, context.Predicted.Total);

        Assert.Equal(0L, context.Client.ConfirmedRevision);
        Assert.Equal(0L, context.Client.PredictedRevision);

        Assert.Empty(context.Predicted.ActionHistory);
    }

    [Fact]
    public void ReceiveHistoryResponse_NonPredictablePendingAction_PreservesConfirmedState()
    {
        var context = new TestContext();

        var submission = context.Client.Submit(new TestAction(context.Host.PlayerId, 5, supportsPrediction: false));

        Assert.True(submission.IsSuccess);

        var response = new HistoryResponse(
            context.Client.SessionId,
            context.Client.RoundId,
            context.Host.Revision,
            Array.Empty<CommittedAction>(),
            lifecycleVersion: context.Client.LifecycleVersion);

        context.Client.ReceiveHistoryResponse(response);

        Assert.True(context.Client.IsSynchronized);
        Assert.True(context.Client.HasPendingAction);
        Assert.Equal(submission.Request, context.Client.PendingRequest);

        Assert.Equal(context.Confirmed.Total, context.Predicted.Total);
        Assert.Equal(context.Client.ConfirmedRevision, context.Client.PredictedRevision);
        Assert.Empty(context.Predicted.ActionHistory);
    }

    [Fact]
    public void ReceiveResponse_RejectedNonPredictableAction_ClearsPendingRequest()
    {
        var context = new TestContext();

        var submission = context.Client.Submit(new TestAction(context.Host.PlayerId, 5, supportsPrediction: false));

        Assert.True(submission.IsSuccess);

        context.Client.ReceiveResponse(context.Reject(submission.Request!));

        Assert.False(context.Client.HasPendingAction);
        Assert.True(context.Client.IsSynchronized);

        Assert.Equal(0, context.Confirmed.Total);
        Assert.Equal(0, context.Predicted.Total);
        Assert.Equal(0L, context.Client.PredictedRevision);

        Assert.Equal("Rejected by host.", context.Client.LastRejectionReason);
    }

    [Fact]
    public void Submit_InvalidAction_DoesNotCreateRequest()
    {
        var context = new TestContext();

        var result = context.Submit(-5);

        Assert.False(result.IsSuccess);
        Assert.Null(result.Request);

        Assert.False(context.Client.HasPendingAction);
        Assert.Equal(0, context.Predicted.Total);
        Assert.Equal(0L, context.Client.PredictedRevision);
    }

    [Fact]
    public void Submit_PendingActionExists_RejectsSecondAction()
    {
        var context = new TestContext();

        Assert.True(context.Submit(5).IsSuccess);

        var result = context.Submit(10);

        Assert.False(result.IsSuccess);
        Assert.Equal(5, context.Predicted.Total);
        Assert.Equal(1L, context.Client.PredictedRevision);
    }

    [Fact]
    public void ReceiveResponse_Accepted_ConfirmsPrediction()
    {
        var context = new TestContext();

        var request = context.Submit(5).Request!;

        var response = context.Accept(request);

        context.Client.ReceiveResponse(response);

        Assert.False(context.Client.HasPendingAction);

        Assert.Equal(5, context.Confirmed.Total);
        Assert.Equal(5, context.Predicted.Total);

        Assert.Equal(1L, context.Client.ConfirmedRevision);
        Assert.Equal(1L, context.Client.PredictedRevision);
    }

    [Fact]
    public void ReceiveResponse_Rejected_RemovesPrediction()
    {
        var context = new TestContext();

        var request = context.Submit(5).Request!;

        context.Client.ReceiveResponse(context.Reject(request));

        Assert.False(context.Client.HasPendingAction);

        Assert.Equal(0, context.Confirmed.Total);
        Assert.Equal(0, context.Predicted.Total);

        Assert.Equal(0L, context.Client.PredictedRevision);

        Assert.Equal("Rejected by host.", context.Client.LastRejectionReason);
    }

    [Fact]
    public void ReceiveResponse_Duplicate_DoesNotApplyTwice()
    {
        var context = new TestContext();

        var request = context.Submit(5).Request!;

        var response = context.Accept(request);

        context.Client.ReceiveResponse(response);
        context.Client.ReceiveResponse(response);

        Assert.Equal(5, context.Confirmed.Total);
        Assert.Equal(1L, context.Client.ConfirmedRevision);
    }

    [Fact]
    public void ReceiveCommittedAction_BeforeResponse_ConfirmsOnce()
    {
        var context = new TestContext();

        var request = context.Submit(5).Request!;

        var committed = context.Commit(5, request.RequestId);

        context.Client.ReceiveCommittedAction(committed);

        context.Client.ReceiveResponse(
            new ActionResponse(
                context.Client.SessionId,
                context.Client.RoundId,
                request.RequestId,
                ActionSubmissionResult.Accepted(
                    committed.Entry)));

        Assert.False(context.Client.HasPendingAction);
        Assert.Equal(5, context.Confirmed.Total);
        Assert.Equal(1L, context.Client.ConfirmedRevision);
    }

    [Fact]
    public void ReceiveCommittedAction_AfterResponse_ConfirmsOnce()
    {
        var context = new TestContext();

        var request = context.Submit(5).Request!;

        var response = context.Accept(request);

        context.Client.ReceiveResponse(response);

        context.Client.ReceiveCommittedAction(
            new CommittedAction(
                context.Client.SessionId,
                context.Client.RoundId,
                context.LobbyPlayerId,
                request.RequestId,
                response.Result.CommittedEntry!));

        Assert.False(context.Client.HasPendingAction);
        Assert.Equal(5, context.Confirmed.Total);
        Assert.Equal(1L, context.Client.ConfirmedRevision);
    }

    [Fact]
    public void ReceiveCommittedAction_OutOfOrder_BuffersUntilGapFilled()
    {
        var context = new TestContext();

        var first = context.Commit(1);
        var second = context.Commit(2);
        var third = context.Commit(3);

        context.Client.ReceiveCommittedAction(third);

        Assert.True(context.Client.RequiresHistory);
        Assert.Equal(0L, context.Client.ConfirmedRevision);

        context.Client.ReceiveCommittedAction(second);

        Assert.Equal(0L, context.Client.ConfirmedRevision);

        context.Client.ReceiveCommittedAction(first);

        Assert.Equal(3L, context.Client.ConfirmedRevision);
        Assert.Equal(6, context.Confirmed.Total);
        Assert.Equal(6, context.Predicted.Total);

        Assert.False(context.Client.RequiresHistory);
        Assert.True(context.Client.IsSynchronized);
    }

    [Fact]
    public void ReceiveCommittedAction_AnotherRequest_RemovesStalePrediction()
    {
        var context = new TestContext();

        var request = context.Submit(10).Request!;

        var committed = context.Commit(5);

        context.Client.ReceiveCommittedAction(committed);

        Assert.Equal(5, context.Confirmed.Total);
        Assert.Equal(5, context.Predicted.Total);

        Assert.True(context.Client.HasPendingAction);

        context.Client.ReceiveResponse(context.Reject(request));

        Assert.False(context.Client.HasPendingAction);
        Assert.Equal(5, context.Predicted.Total);
    }

    [Fact]
    public void ReceiveResponse_HostAhead_RequiresHistory()
    {
        var context = new TestContext();

        var request = context.Submit(10).Request!;

        var committed = context.Commit(5);

        context.Client.ReceiveResponse(context.Reject(request));

        Assert.True(context.Client.RequiresHistory);

        Assert.False(context.Submit(2).IsSuccess);

        context.Client.ReceiveCommittedAction(committed);

        Assert.False(context.Client.RequiresHistory);
        Assert.Equal(5, context.Confirmed.Total);
    }

    [Fact]
    public void ReceiveCommittedAction_InvalidAction_RequiresSnapshot()
    {
        var context = new TestContext();

        var committed = new CommittedAction(
            context.Client.SessionId,
            context.Client.RoundId,
            context.LobbyPlayerId,
            ActionRequestId.New(),
            new GameActionHistoryEntry(
                1,
                new TestActionData(
                    context.Host.PlayerId,
                    -10)));

        context.Client.ReceiveCommittedAction(committed);

        Assert.True(context.Client.RequiresSnapshot);
        Assert.False(context.Client.IsSynchronized);
        Assert.Equal(0L, context.Client.ConfirmedRevision);
        Assert.False(context.Submit(5).IsSuccess);
    }

    [Fact]
    public void ApplySnapshot_RestoresSynchronization()
    {
        var context = new TestContext();

        var request = context.Submit(10).Request!;

        context.Commit(5);

        context.Client.ReceiveResponse(context.Reject(request));

        Assert.True(context.Client.RequiresHistory);

        var applied = context.Client.ApplySnapshot(context.Client.SessionId, context.Client.RoundId, context.Host.CaptureSnapshot());

        Assert.True(applied);
        Assert.True(context.Client.IsSynchronized);

        Assert.False(context.Client.HasPendingAction);

        Assert.Equal(5, context.Confirmed.Total);
        Assert.Equal(5, context.Predicted.Total);
    }

    [Fact]
    public void ReceiveCommittedAction_DifferentSession_IsIgnored()
    {
        var context = new TestContext();

        var committed = context.Commit(5) with
        {
            SessionId = Guid.NewGuid()
        };

        context.Client.ReceiveCommittedAction(committed);

        Assert.Equal(0L, context.Client.ConfirmedRevision);
        Assert.Equal(0, context.Confirmed.Total);
    }

    [Fact]
    public void ReceiveCommittedAction_PreviousRound_IsIgnored()
    {
        var context = new TestContext();

        var initialSnapshot = context.Host.CaptureSnapshot();

        var committed = context.Commit(5);

        context.Client.BeginRound(Guid.NewGuid(), initialSnapshot);

        context.Client.ReceiveCommittedAction(committed);

        Assert.Equal(0L, context.Client.ConfirmedRevision);
        Assert.Equal(0, context.Confirmed.Total);
    }

    [Fact]
    public void BeginRound_ClearsPendingAction()
    {
        var context = new TestContext();

        Assert.True(context.Submit(5).IsSuccess);

        var newRoundId = Guid.NewGuid();

        context.Client.BeginRound(newRoundId, context.Host.CaptureSnapshot());

        Assert.Equal(newRoundId, context.Client.RoundId);

        Assert.False(context.Client.HasPendingAction);
        Assert.Equal(0L, context.Client.ConfirmedRevision);
        Assert.Equal(0L, context.Client.PredictedRevision);
        Assert.Equal(0, context.Predicted.Total);
    }

    [Fact]
    public void Controllers_AreIndependentInstances()
    {
        var context = new TestContext();

        Assert.NotSame(context.Confirmed, context.Predicted);

        Assert.NotSame(context.Confirmed.State, context.Predicted.State);

        Assert.NotSame(context.Host, context.Confirmed);
    }

    #endregion

    #region Action Synchronization Integration Tests

    [Fact]
    public void Integration_AcceptedAction_SynchronizesHostAndClients()
    {
        var context = new IntegrationContext();

        var submission = context.Client.Submit(new TestAction(context.HostController.PlayerId, 5));

        Assert.True(submission.IsSuccess);

        Assert.Equal(5, context.Predicted.Total);
        Assert.Equal(0, context.Confirmed.Total);
        Assert.Equal(0, context.HostController.Total);

        var dispatch = context.Host.ReceiveActionRequest(context.ClientId, submission.Request!);

        Assert.True(dispatch.Response.Result.IsAccepted);
        Assert.NotNull(dispatch.Broadcast);

        context.Client.ReceiveResponse(dispatch.Response);

        context.Client.ReceiveCommittedAction(dispatch.Broadcast!);

        context.Observer.ReceiveCommittedAction(dispatch.Broadcast!);

        Assert.Equal(5, context.HostController.Total);
        Assert.Equal(5, context.Confirmed.Total);
        Assert.Equal(5, context.Predicted.Total);

        Assert.Equal(5, ((TestController) context.Observer.ConfirmedController).Total);

        Assert.False(context.Client.HasPendingAction);

        Assert.Equal(context.HostController.Revision, context.Client.ConfirmedRevision);

        Assert.Equal(context.HostController.Revision, context.Observer.ConfirmedRevision);
    }

    [Fact]
    public void Integration_RejectedAction_DoesNotBroadcast()
    {
        var context = new IntegrationContext();

        var request = context.CreateRequest(-5);

        var dispatch = context.Host.ReceiveActionRequest(context.ClientId, request);

        Assert.False(dispatch.Response.Result.IsAccepted);
        Assert.False(dispatch.HasBroadcast);

        Assert.Null(dispatch.Broadcast);

        Assert.Equal(0, context.HostController.Total);
        Assert.Equal(0L, context.HostController.Revision);
    }

    [Fact]
    public void Integration_DuplicateRequest_DoesNotBroadcastAgain()
    {
        var context = new IntegrationContext();

        var request = context.CreateRequest(5);

        var first = context.Host.ReceiveActionRequest(context.ClientId, request);

        var duplicate = context.Host.ReceiveActionRequest(context.ClientId, request);

        Assert.True(first.Response.Result.IsAccepted);
        Assert.True(first.HasBroadcast);

        Assert.True(duplicate.Response.Result.IsAccepted);
        Assert.True(duplicate.Response.Result.WasDuplicate);

        Assert.False(duplicate.HasBroadcast);

        Assert.Equal(5, context.HostController.Total);
        Assert.Equal(1L, context.HostController.Revision);

        Assert.Equal(first.Response.Result.CommittedEntry, duplicate.Response.Result.CommittedEntry);
    }

    [Fact]
    public void Integration_UnknownClient_CannotSubmitAction()
    {
        var context = new IntegrationContext();

        var dispatch = context.Host.ReceiveActionRequest(ClientId.New(), context.CreateRequest(5));

        Assert.False(dispatch.Response.Result.IsAccepted);
        Assert.False(dispatch.HasBroadcast);

        Assert.Equal(0L, context.HostController.Revision);
    }

    [Fact]
    public void Integration_MissingHistory_IsRecovered()
    {
        var context = new IntegrationContext();

        context.Commit(1);
        context.Commit(2);

        var third = context.Commit(3);

        // Simulate missing the first two broadcasts.
        context.Client.ReceiveCommittedAction(third.Broadcast!);

        Assert.True(context.Client.RequiresHistory);
        Assert.Equal(0L, context.Client.ConfirmedRevision);

        var request = context.Client.CreateHistoryRequest();

        var response = context.Host.ReceiveHistoryRequest(context.ClientId, request);

        Assert.False(response.RequiresSnapshot);
        Assert.Equal(3, response.Actions.Count);

        context.Client.ReceiveHistoryResponse(response);

        Assert.True(context.Client.IsSynchronized);

        Assert.Equal(3L, context.Client.ConfirmedRevision);
        Assert.Equal(6, context.Confirmed.Total);
        Assert.Equal(6, context.Predicted.Total);
    }

    [Fact]
    public void Integration_HistoryRequest_ReturnsOnlyMissingActions()
    {
        var context = new IntegrationContext();

        var first = context.Commit(1);

        context.Client.ReceiveCommittedAction(first.Broadcast!);

        context.Commit(2);

        var third = context.Commit(3);

        context.Client.ReceiveCommittedAction(third.Broadcast!);

        var request = context.Client.CreateHistoryRequest();

        Assert.Equal(1L, request.AfterRevision);

        var response = context.Host.ReceiveHistoryRequest(context.ClientId, request);

        Assert.Equal(2, response.Actions.Count);

        Assert.Equal(2L, response.Actions[0].Revision);
        Assert.Equal(3L, response.Actions[1].Revision);

        context.Client.ReceiveHistoryResponse(response);

        Assert.Equal(6, context.Confirmed.Total);
        Assert.True(context.Client.IsSynchronized);
    }

    [Fact]
    public void Integration_UnavailableHistory_RequiresSnapshot()
    {
        var context = new IntegrationContext();

        // Simulate an action committed before the host
        // coordinator began tracking multiplayer history.
        var result = context.HostController.TryExecuteAction(new TestAction(context.HostController.PlayerId, 5));

        Assert.True(result.IsSuccess);

        var second = context.Commit(10);

        context.Client.ReceiveCommittedAction(second.Broadcast!);

        Assert.True(context.Client.RequiresHistory);

        var historyResponse = context.Host.ReceiveHistoryRequest(context.ClientId, context.Client.CreateHistoryRequest());

        Assert.True(historyResponse.RequiresSnapshot);

        context.Client.ReceiveHistoryResponse(historyResponse);

        Assert.True(context.Client.RequiresSnapshot);

        var snapshotResponse = context.Host.ReceiveSnapshotRequest(context.ClientId, context.Client.CreateSnapshotRequest());

        Assert.True(context.Client.ReceiveSnapshotResponse(snapshotResponse));

        Assert.True(context.Client.IsSynchronized);

        Assert.Equal(2L, context.Client.ConfirmedRevision);
        Assert.Equal(15, context.Confirmed.Total);
        Assert.Equal(15, context.Predicted.Total);
    }

    [Fact]
    public void Integration_SnapshotRequest_RestoresClientState()
    {
        var context = new IntegrationContext();

        context.Commit(5);
        context.Commit(10);

        var response = context.Host.ReceiveSnapshotRequest(context.ClientId, context.Client.CreateSnapshotRequest());

        var applied = context.Client.ReceiveSnapshotResponse(response);

        Assert.True(applied);

        Assert.Equal(15, context.Confirmed.Total);
        Assert.Equal(15, context.Predicted.Total);

        Assert.Equal(2L, context.Client.ConfirmedRevision);

        Assert.True(context.Client.IsSynchronized);
    }

    [Fact]
    public void Integration_UnknownClient_CannotRetrieveHistory()
    {
        var context = new IntegrationContext();

        context.Commit(5);

        var request = new HistoryRequest(context.Session.Id, context.Session.RoundId, 0);

        Assert.Throws<InvalidOperationException>(() => context.Host.ReceiveHistoryRequest(ClientId.New(), request));
    }

    [Fact]
    public void Integration_UnknownClient_CannotRetrieveSnapshot()
    {
        var context = new IntegrationContext();

        var request = new SnapshotRequest(context.Session.Id, context.Session.RoundId);

        Assert.Throws<InvalidOperationException>(() => context.Host.ReceiveSnapshotRequest(ClientId.New(), request));
    }

    [Fact]
    public void Integration_HistoryRequest_WrongRound_IsRejected()
    {
        var context = new IntegrationContext();

        var request = new HistoryRequest(context.Session.Id, Guid.NewGuid(), 0);

        Assert.Throws<InvalidOperationException>(() => context.Host.ReceiveHistoryRequest(context.ClientId, request));
    }

    [Fact]
    public void Integration_SnapshotRequest_WrongSession_IsRejected()
    {
        var context = new IntegrationContext();

        var request = new SnapshotRequest(Guid.NewGuid(), context.Session.RoundId);

        Assert.Throws<InvalidOperationException>(() => context.Host.ReceiveSnapshotRequest(context.ClientId, request));
    }

    [Fact]
    public void Integration_HistoryRequest_AheadOfHost_RequiresSnapshot()
    {
        var context = new IntegrationContext();

        context.Commit(5);

        var response = context.Host.ReceiveHistoryRequest(
            context.ClientId,
            new HistoryRequest(
                context.Session.Id,
                context.Session.RoundId,
                10));

        Assert.True(response.RequiresSnapshot);
        Assert.Empty(response.Actions);

        Assert.Equal(1L, response.CurrentRevision);
    }

    [Fact]
    public void Integration_HistoryRequest_UpToDate_ReturnsEmptyHistory()
    {
        var context = new IntegrationContext();

        context.Commit(5);

        var response = context.Host.ReceiveHistoryRequest(
            context.ClientId,
            new HistoryRequest(
                context.Session.Id,
                context.Session.RoundId,
                1));

        Assert.False(response.RequiresSnapshot);
        Assert.Empty(response.Actions);

        Assert.Equal(1L, response.CurrentRevision);
    }

    #endregion

    #region Session Lifecycle Tests

    [Fact]
    public void Lifecycle_Pause_SynchronizesAllControllers()
    {
        var context = new IntegrationContext();

        var result = context.ExecuteLifecycle(SessionLifecycleCommand.Pause);

        context.BroadcastLifecycle(result);

        Assert.Equal(GameStatus.Paused, context.HostController.Status);

        Assert.Equal(GameStatus.Paused, context.Confirmed.Status);

        Assert.Equal(GameStatus.Paused, context.Predicted.Status);

        Assert.Equal(GameStatus.Paused, context.Observer.ConfirmedController.Status);

        Assert.Equal(1L, context.Session.LifecycleVersion);
        Assert.Equal(1L, context.Client.LifecycleVersion);

        Assert.Equal(0L, context.HostController.Revision);
        Assert.Equal(0L, context.Client.ConfirmedRevision);
    }

    [Fact]
    public void Lifecycle_Resume_SynchronizesAllControllers()
    {
        var context = new IntegrationContext();

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Pause));

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Resume));

        Assert.Equal(GameStatus.InProgress, context.HostController.Status);

        Assert.Equal(GameStatus.InProgress, context.Confirmed.Status);

        Assert.Equal(GameStatus.InProgress, context.Predicted.Status);

        Assert.Equal(2L, context.Session.LifecycleVersion);
        Assert.Equal(2L, context.Client.LifecycleVersion);

        Assert.Equal(0L, context.Client.ConfirmedRevision);
    }

    [Fact]
    public void Lifecycle_PausedClient_CannotSubmitAction()
    {
        var context = new IntegrationContext();

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Pause));

        var submission = context.Client.Submit(new TestAction(context.HostController.PlayerId, 5));

        Assert.False(submission.IsSuccess);
        Assert.Null(submission.Request);

        Assert.False(context.Client.HasPendingAction);
    }

    [Fact]
    public void Lifecycle_Pause_ClearsPendingPrediction()
    {
        var context = new IntegrationContext();

        var submission = context.Client.Submit(new TestAction(context.HostController.PlayerId, 5));

        Assert.True(submission.IsSuccess);
        Assert.Equal(5, context.Predicted.Total);

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Pause));

        Assert.False(context.Client.HasPendingAction);

        Assert.Equal(0, context.Confirmed.Total);
        Assert.Equal(0, context.Predicted.Total);

        Assert.Equal(GameStatus.Paused, context.Predicted.Status);
    }

    [Fact]
    public void Lifecycle_Pause_RecoversMissingGameplayActions()
    {
        var context = new IntegrationContext();

        // Do not deliver the committed-action broadcast.
        context.Commit(5);

        Assert.Equal(0L, context.Client.ConfirmedRevision);

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Pause));

        Assert.Equal(1L, context.Client.ConfirmedRevision);
        Assert.Equal(5, context.Confirmed.Total);

        Assert.Equal(GameStatus.Paused, context.Confirmed.Status);
    }

    [Fact]
    public void Lifecycle_OutdatedBroadcast_IsIgnored()
    {
        var context = new IntegrationContext();

        var pause = context.ExecuteLifecycle(SessionLifecycleCommand.Pause);

        context.BroadcastLifecycle(pause);

        var resume = context.ExecuteLifecycle(SessionLifecycleCommand.Resume);

        context.BroadcastLifecycle(resume);

        var applied = context.Client.ReceiveLifecycleState(pause.State!);

        Assert.False(applied);

        Assert.Equal(GameStatus.InProgress, context.Confirmed.Status);

        Assert.Equal(2L, context.Client.LifecycleVersion);
    }

    [Fact]
    public void Lifecycle_DuplicateBroadcast_IsIgnored()
    {
        var context = new IntegrationContext();

        var pause = context.ExecuteLifecycle(SessionLifecycleCommand.Pause);

        context.BroadcastLifecycle(pause);

        Assert.False(context.Client.ReceiveLifecycleState(pause.State!));

        Assert.Equal(1L, context.Client.LifecycleVersion);

        Assert.Equal(GameStatus.Paused, context.Confirmed.Status);
    }

    [Fact]
    public void Lifecycle_OutdatedRequest_IsRejected()
    {
        var context = new IntegrationContext();

        var request = context.Client.CreateLifecycleRequest(SessionLifecycleCommand.Pause);

        var first = context.Lifecycle.ReceiveRequest(context.ClientId, request);

        Assert.True(first.IsSuccess);

        var duplicate = context.Lifecycle.ReceiveRequest(context.ClientId, request);

        Assert.False(duplicate.IsSuccess);

        Assert.Equal(1L, context.Session.LifecycleVersion);
    }

    [Fact]
    public void Lifecycle_UnknownClient_IsRejected()
    {
        var context = new IntegrationContext();

        var request = context.Client.CreateLifecycleRequest(SessionLifecycleCommand.Pause);

        var result = context.Lifecycle.ReceiveRequest(ClientId.New(), request);

        Assert.False(result.IsSuccess);

        Assert.Equal(GameStatus.InProgress, context.HostController.Status);

        Assert.Equal(0L, context.Session.LifecycleVersion);
    }

    [Fact]
    public void Lifecycle_InvalidOperation_DoesNotIncrementVersion()
    {
        var context = new IntegrationContext();

        var result = context.ExecuteLifecycle(SessionLifecycleCommand.Resume);

        Assert.False(result.IsSuccess);

        Assert.Equal(0L, context.Session.LifecycleVersion);

        Assert.Equal(GameStatus.InProgress, context.HostController.Status);
    }

    [Fact]
    public void Lifecycle_Rematch_ResetsGameplayState()
    {
        var context = new IntegrationContext();

        var committed = context.Commit(5);

        context.Client.ReceiveCommittedAction(committed.Broadcast!);

        context.Observer.ReceiveCommittedAction(committed.Broadcast!);

        var previousRoundId = context.Session.RoundId;

        context.HostController.Finish();

        var result = context.ExecuteLifecycle(SessionLifecycleCommand.Rematch);

        context.BroadcastLifecycle(result);

        Assert.NotEqual(previousRoundId, context.Session.RoundId);

        Assert.Equal(context.Session.RoundId, context.Client.RoundId);

        Assert.Equal(context.Session.RoundId, context.Observer.RoundId);

        Assert.Equal(0, context.HostController.Total);
        Assert.Equal(0, context.Confirmed.Total);
        Assert.Equal(0, context.Predicted.Total);

        Assert.Equal(0L, context.Client.ConfirmedRevision);

        Assert.Empty(context.Confirmed.ActionHistory);

        Assert.Equal(1L, context.Client.LifecycleVersion);

        Assert.Equal(GameStatus.InProgress, context.Confirmed.Status);
    }

    [Fact]
    public void Lifecycle_Rematch_IgnoresPreviousRoundActions()
    {
        var context = new IntegrationContext();

        var committed = context.Commit(5);

        context.HostController.Finish();

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Rematch));

        context.Client.ReceiveCommittedAction(committed.Broadcast!);

        Assert.Equal(0L, context.Client.ConfirmedRevision);
        Assert.Equal(0, context.Confirmed.Total);
    }

    [Fact]
    public void Lifecycle_Rematch_PreservesVersionSequence()
    {
        var context = new IntegrationContext();

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Pause));

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Resume));

        context.HostController.Finish();

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Rematch));

        Assert.Equal(3L, context.Session.LifecycleVersion);
        Assert.Equal(3L, context.Client.LifecycleVersion);

        Assert.Equal(0L, context.Client.ConfirmedRevision);
    }

    [Fact]
    public void Lifecycle_ReturnToLobby_ClosesSession()
    {
        var context = new IntegrationContext();

        context.HostController.Finish();

        var result = context.ExecuteLifecycle(SessionLifecycleCommand.ReturnToLobby);

        context.BroadcastLifecycle(result);

        Assert.False(context.SessionManager.HasActiveGame);

        Assert.True(context.Client.IsSessionClosed);
        Assert.True(context.Observer.IsSessionClosed);

        Assert.Null(result.State!.Snapshot);

        Assert.False(context.Lobby.CanStart);
    }

    [Fact]
    public void Lifecycle_ReturnToLobby_BeforeFinish_IsRejected()
    {
        var context = new IntegrationContext();

        var result = context.ExecuteLifecycle(SessionLifecycleCommand.ReturnToLobby);

        Assert.False(result.IsSuccess);

        Assert.True(context.SessionManager.HasActiveGame);

        Assert.Equal(0L, context.Session.LifecycleVersion);
    }

    [Fact]
    public void Lifecycle_CancelGame_ClosesSession()
    {
        var context = new IntegrationContext();

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.CancelGame));

        Assert.False(context.SessionManager.HasActiveGame);

        Assert.True(context.Client.IsSessionClosed);
        Assert.True(context.Observer.IsSessionClosed);

        Assert.False(context.Lobby.CanStart);
    }

    [Fact]
    public void Lifecycle_ClosedClient_CannotSubmitAction()
    {
        var context = new IntegrationContext();

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.CancelGame));

        var result = context.Client.Submit(new TestAction(context.HostController.PlayerId, 5));

        Assert.False(result.IsSuccess);
        Assert.Null(result.Request);
    }

    [Fact]
    public void Lifecycle_ClosedClient_IgnoresDelayedActions()
    {
        var context = new IntegrationContext();

        var committed = context.Commit(5);

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.CancelGame));

        context.Client.ReceiveCommittedAction(committed.Broadcast!);

        Assert.True(context.Client.IsSessionClosed);

        Assert.Equal(0L, context.Client.ConfirmedRevision);
        Assert.Equal(0, context.Confirmed.Total);
    }

    [Fact]
    public void Lifecycle_DifferentSessionBroadcast_IsIgnored()
    {
        var context = new IntegrationContext();

        var result = context.ExecuteLifecycle(SessionLifecycleCommand.Pause);

        Assert.True(result.IsSuccess);

        var state = result.State! with
        {
            SessionId = Guid.NewGuid()
        };

        Assert.False(context.Client.ReceiveLifecycleState(state));

        Assert.Equal(0L, context.Client.LifecycleVersion);

        Assert.Equal(GameStatus.InProgress, context.Confirmed.Status);
    }

    [Fact]
    public void Lifecycle_MissedVersion_RecoversFromLatestState()
    {
        var context = new IntegrationContext();

        var pause = context.ExecuteLifecycle(SessionLifecycleCommand.Pause);

        Assert.True(pause.IsSuccess);

        // Simulate the client missing the pause broadcast.
        var resumeRequest = new SessionLifecycleRequest(
            context.Session.Id,
            context.Session.RoundId,
            context.Session.LifecycleVersion,
            SessionLifecycleCommand.Resume);

        var resume = context.Lifecycle.ReceiveRequest(context.ClientId, resumeRequest);

        Assert.True(resume.IsSuccess);

        Assert.True(context.Client.ReceiveLifecycleState(resume.State!));

        Assert.Equal(2L, context.Client.LifecycleVersion);

        Assert.Equal(GameStatus.InProgress, context.Confirmed.Status);
    }

    [Fact]
    public void Lifecycle_DelayedActionAfterResume_IsRejected()
    {
        var context = new IntegrationContext();

        var request = context.CreateRequest(5);

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Pause));

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Resume));

        var dispatch = context.Host.ReceiveActionRequest(context.ClientId, request);

        Assert.False(dispatch.Response.Result.IsAccepted);
        Assert.False(dispatch.HasBroadcast);

        Assert.Equal(0L, context.HostController.Revision);
        Assert.Equal(0, context.HostController.Total);
    }

    [Fact]
    public void Lifecycle_NewActionAfterResume_IsAccepted()
    {
        var context = new IntegrationContext();

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Pause));

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Resume));

        var submission = context.Client.Submit(new TestAction(context.HostController.PlayerId, 5));

        Assert.True(submission.IsSuccess);

        Assert.Equal(2L, submission.Request!.ExpectedLifecycleVersion);

        var dispatch = context.Host.ReceiveActionRequest(context.ClientId, submission.Request);

        Assert.True(dispatch.Response.Result.IsAccepted);

        context.Client.ReceiveResponse(dispatch.Response);

        Assert.Equal(5, context.Confirmed.Total);
    }

    [Fact]
    public void Lifecycle_AcceptedRequestRetry_ReturnsOriginalResult()
    {
        var context = new IntegrationContext();

        var request = context.CreateRequest(5);

        var first = context.Host.ReceiveActionRequest(context.ClientId, request);

        Assert.True(first.Response.Result.IsAccepted);

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Pause));

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Resume));

        var duplicate = context.Host.ReceiveActionRequest(context.ClientId, request);

        Assert.True(duplicate.Response.Result.IsAccepted);
        Assert.True(duplicate.Response.Result.WasDuplicate);
        Assert.False(duplicate.HasBroadcast);

        Assert.Equal(5, context.HostController.Total);
        Assert.Equal(1L, context.HostController.Revision);
    }

    [Fact]
    public void Lifecycle_OldSnapshotAfterResume_IsIgnored()
    {
        var context = new IntegrationContext();

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Pause));

        var pausedSnapshot = context.Host.ReceiveSnapshotRequest(context.ClientId, context.Client.CreateSnapshotRequest());

        context.BroadcastLifecycle(context.ExecuteLifecycle(SessionLifecycleCommand.Resume));

        Assert.False(context.Client.ReceiveSnapshotResponse(pausedSnapshot));

        Assert.Equal(GameStatus.InProgress, context.Confirmed.Status);

        Assert.Equal(2L, context.Client.LifecycleVersion);
    }

    [Fact]
    public void Lifecycle_SnapshotRecoversMissedPause()
    {
        var context = new IntegrationContext();

        var pause = context.ExecuteLifecycle(SessionLifecycleCommand.Pause);

        Assert.True(pause.IsSuccess);

        var response = context.Host.ReceiveSnapshotRequest(context.ClientId, context.Client.CreateSnapshotRequest());

        Assert.True(context.Client.ReceiveSnapshotResponse(response));

        Assert.Equal(GameStatus.Paused, context.Confirmed.Status);

        Assert.Equal(1L, context.Client.LifecycleVersion);
    }

    #endregion

    #region Reconnection and Connection Tests

    [Fact]
    public void Reconnect_SameLifecycleVersion_RestoresState()
    {
        var context = new IntegrationContext();

        context.Commit(5);
        context.Commit(10);

        var state = context.Lifecycle.CaptureCurrentState(context.ClientId);

        Assert.Equal(context.Client.LifecycleVersion, state.LifecycleVersion);

        Assert.True(context.Client.RestoreAfterReconnect(state));

        Assert.Equal(15, context.Confirmed.Total);
        Assert.Equal(15, context.Predicted.Total);
        Assert.Equal(2L, context.Client.ConfirmedRevision);
    }

    [Fact]
    public void Reconnect_PendingPrediction_IsDiscarded()
    {
        var context = new IntegrationContext();

        var submission = context.Client.Submit(new TestAction(context.HostController.PlayerId, 5));

        Assert.True(submission.IsSuccess);
        Assert.True(context.Client.HasPendingAction);

        var state = context.Lifecycle.CaptureCurrentState(context.ClientId);

        Assert.True(context.Client.RestoreAfterReconnect(state));

        Assert.False(context.Client.HasPendingAction);

        Assert.Equal(0, context.Confirmed.Total);
        Assert.Equal(0, context.Predicted.Total);
    }

    [Fact]
    public void Connections_JoinDuringGame_IsRejected()
    {
        var context = new IntegrationContext();

        var connections = new HostConnectionCoordinator(context.SessionManager);

        var result = connections.Join(ClientId.New(), "Guest");

        Assert.False(result.IsSuccess);
        Assert.Null(result.PlayerId);
    }

    [Fact]
    public void Connections_HostDisconnect_ClosesSession()
    {
        var context = new IntegrationContext();

        var connections = new HostConnectionCoordinator(context.SessionManager);

        var result = connections.Disconnect(context.ClientId);

        Assert.True(result.IsSuccess);
        Assert.True(result.WasHost);
        Assert.False(result.CanReconnect);

        Assert.True(connections.IsClosed);

        Assert.False(context.SessionManager.HasActiveGame);

        Assert.NotNull(result.SessionState);
        Assert.True(result.SessionState!.IsClosed);
    }

    [Fact]
    public void Connections_UnknownClientDisconnect_IsIgnored()
    {
        var context = new IntegrationContext();

        var connections = new HostConnectionCoordinator(context.SessionManager);

        var result = connections.Disconnect(ClientId.New());

        Assert.False(result.IsSuccess);
        Assert.False(connections.IsClosed);

        Assert.True(context.SessionManager.HasActiveGame);
    }

    [Fact]
    public void Connections_UnknownPlayerReconnect_IsRejected()
    {
        var context = new IntegrationContext();

        var connections = new HostConnectionCoordinator(context.SessionManager);

        var request = new PlayerReconnectRequest(context.Lobby.Id, context.Session.Id, LobbyPlayerId.New());

        var result = connections.Reconnect(ClientId.New(), request);

        Assert.False(result.IsSuccess);
    }

    #endregion

    #region Lobby Command Tests

    [Fact]
    public void LobbyCommands_ActiveGame_RejectsSlotChanges()
    {
        var context = new IntegrationContext();

        var coordinator = new HostLobbyCoordinator(context.SessionManager);

        var request = new LobbyCommandRequest(context.Lobby.Id, LobbyCommand.AssignSlot, SlotId: new PlayerSlotId(0));

        var result = coordinator.ReceiveCommand(context.ClientId, request);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public void LobbyCommands_ActiveGame_RejectsReadinessChanges()
    {
        var context = new IntegrationContext();

        var coordinator = new HostLobbyCoordinator(context.SessionManager);

        var request = new LobbyCommandRequest(context.Lobby.Id, LobbyCommand.SetReady, IsReady: false);

        var result = coordinator.ReceiveCommand(context.ClientId, request);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public void LobbyCommands_AfterCancellation_AllowsReadinessChanges()
    {
        var context = new IntegrationContext();

        context.SessionManager.CancelGame();

        var coordinator = new HostLobbyCoordinator(context.SessionManager);

        var request = new LobbyCommandRequest(context.Lobby.Id, LobbyCommand.SetReady, IsReady: true);

        var result = coordinator.ReceiveCommand(context.ClientId, request);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.State);

        Assert.True(result.State!.CanStart);
    }

    #endregion

    #region Multiplayer Host Tests

    [Fact]
    public void MultiplayerHost_StartGame_CreatesSession()
    {
        var context = new MultiplayerHostContext();

        var state = context.StartGame();

        Assert.True(context.Host.HasActiveGame);

        Assert.NotEqual(Guid.Empty, state.SessionId);
        Assert.NotEqual(Guid.Empty, state.RoundId);

        Assert.Equal(context.Host.LobbyId, state.LobbyId);

        Assert.Equal(0L, state.LifecycleVersion);
        Assert.Equal(0L, state.Snapshot.Revision);

        Assert.Equal(GameStatus.InProgress, state.Snapshot.Status);
    }

    [Fact]
    public void MultiplayerHost_StartGame_ContainsPlayerMappings()
    {
        var context = new MultiplayerHostContext();

        var state = context.StartGame();

        var mapping = Assert.Single(state.PlayerMappings);

        Assert.Equal(context.HostPlayerId, mapping.LobbyPlayerId);

        var client = context.CreateClient(state);

        var controller = (TestController)client.ConfirmedController;

        Assert.Equal(controller.PlayerId, mapping.PlayerId);
    }

    [Fact]
    public void MultiplayerHost_StartGame_UnreadyLobby_IsRejected()
    {
        var context = new MultiplayerHostContext();

        var result = context.Host.StartGame(context.HostClientId, context.CreateStartRequest());

        Assert.False(result.IsSuccess);
        Assert.False(context.Host.HasActiveGame);
    }

    [Fact]
    public void MultiplayerHost_StartGame_UnknownClient_IsRejected()
    {
        var context = new MultiplayerHostContext();

        context.PrepareLobby();

        var result = context.Host.StartGame(ClientId.New(), context.CreateStartRequest());

        Assert.False(result.IsSuccess);
        Assert.False(context.Host.HasActiveGame);
    }

    [Fact]
    public void MultiplayerHost_StartGame_StaleLobbyVersion_IsRejected()
    {
        var context = new MultiplayerHostContext();

        var oldRequest = context.CreateStartRequest();

        context.PrepareLobby();

        var result = context.Host.StartGame(context.HostClientId, oldRequest);

        Assert.False(result.IsSuccess);
        Assert.False(context.Host.HasActiveGame);
    }

    [Fact]
    public void MultiplayerHost_StartGame_WrongLobby_IsRejected()
    {
        var context = new MultiplayerHostContext();

        context.PrepareLobby();

        var request = context.CreateStartRequest() with
        {
            LobbyId = Guid.NewGuid()
        };

        var result = context.Host.StartGame(context.HostClientId, request);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public void MultiplayerHost_StartGame_Twice_IsRejected()
    {
        var context = new MultiplayerHostContext();

        context.StartGame();

        var result = context.Host.StartGame(context.HostClientId, context.CreateStartRequest());

        Assert.False(result.IsSuccess);
        Assert.True(context.Host.HasActiveGame);
    }

    [Fact]
    public void MultiplayerHost_StartGame_UpdatesLobbyVersion()
    {
        var context = new MultiplayerHostContext();

        context.PrepareLobby();

        var before = context.Host.CaptureLobbyState();

        var result = context.Host.StartGame(context.HostClientId, context.CreateStartRequest());

        Assert.True(result.IsSuccess);

        var after = context.Host.CaptureLobbyState();

        Assert.True(after.StateVersion > before.StateVersion);

        Assert.True(after.HasActiveGame);
    }

    [Fact]
    public void MultiplayerHost_StartGame_ClientCannotStartAgain()
    {
        var context = new MultiplayerHostContext();

        context.PrepareLobby();

        var lobbyClient = new ClientLobbyCoordinator(context.HostPlayerId, context.Host.CaptureLobbyState());

        Assert.True(lobbyClient.CanStart);

        var result = context.Host.StartGame(context.HostClientId, lobbyClient.CreateStartGameRequest());

        Assert.True(result.IsSuccess);

        Assert.True(lobbyClient.ReceiveState(result.LobbyState!));

        Assert.False(lobbyClient.CanStart);
    }

    [Fact]
    public void MultiplayerHost_Action_SynchronizesClient()
    {
        var context = new MultiplayerHostContext();

        var state = context.StartGame();

        var client = context.CreateClient(state);

        var controller = (TestController)client.PredictedController;

        var submission = client.Submit(new TestAction(controller.PlayerId, 5));

        Assert.True(submission.IsSuccess);

        var dispatch = context.Host.ReceiveActionRequest(context.HostClientId, submission.Request!);

        Assert.True(dispatch.Response.Result.IsAccepted);
        Assert.NotNull(dispatch.Broadcast);

        client.ReceiveResponse(dispatch.Response);

        client.ReceiveCommittedAction(dispatch.Broadcast!);

        Assert.Equal(1L, client.ConfirmedRevision);

        Assert.Equal(5, ((TestController)client.ConfirmedController) .Total);

        Assert.False(client.HasPendingAction);
    }

    [Fact]
    public void MultiplayerHost_DuplicateAction_IsNotBroadcastAgain()
    {
        var context = new MultiplayerHostContext();

        var state = context.StartGame();

        var client = context.CreateClient(state);

        var playerId = state.PlayerMappings[0].PlayerId;

        var submission = client.Submit(new TestAction(playerId, 5));

        Assert.True(submission.IsSuccess);

        var first = context.Host.ReceiveActionRequest(context.HostClientId, submission.Request!);

        var duplicate = context.Host.ReceiveActionRequest(context.HostClientId, submission.Request!);

        Assert.True(first.Response.Result.IsAccepted);
        Assert.True(duplicate.Response.Result.IsAccepted);

        Assert.True(duplicate.Response.Result.WasDuplicate);

        Assert.NotNull(first.Broadcast);
        Assert.Null(duplicate.Broadcast);
    }

    [Fact]
    public void MultiplayerHost_CaptureGameState_ReturnsLatestRevision()
    {
        var context = new MultiplayerHostContext();

        var state = context.StartGame();

        var client = context.CreateClient(state);

        var submission = client.Submit(new TestAction(state.PlayerMappings[0].PlayerId, 5));

        Assert.True(submission.IsSuccess);

        var dispatch = context.Host.ReceiveActionRequest(context.HostClientId, submission.Request!);

        Assert.True(dispatch.Response.Result.IsAccepted);

        var updated = context.Host.CaptureGameState(context.HostClientId);

        Assert.Equal(state.SessionId, updated.SessionId);
        Assert.Equal(state.RoundId, updated.RoundId);

        Assert.Equal(1L, updated.Snapshot.Revision);

        Assert.Single(updated.Snapshot.ActionHistory);
    }

    [Fact]
    public void MultiplayerHost_HistoryRequest_ReturnsMissingAction()
    {
        var context = new MultiplayerHostContext();

        var state = context.StartGame();

        var client = context.CreateClient(state);

        var submission = client.Submit(new TestAction(state.PlayerMappings[0].PlayerId, 5));

        Assert.True(submission.IsSuccess);

        var dispatch = context.Host.ReceiveActionRequest(context.HostClientId, submission.Request!);

        Assert.True(dispatch.Response.Result.IsAccepted);

        var response = context.Host.ReceiveHistoryRequest(context.HostClientId, new HistoryRequest(state.SessionId, state.RoundId, 0));

        Assert.False(response.RequiresSnapshot);

        Assert.Equal(1L, response.CurrentRevision);

        Assert.Single(response.Actions);
    }

    [Fact]
    public void MultiplayerHost_Pause_SynchronizesClient()
    {
        var context = new MultiplayerHostContext();

        var state = context.StartGame();

        var client = context.CreateClient(state);

        var result = context.Host.ReceiveLifecycleRequest(
            context.HostClientId,
            client.CreateLifecycleRequest(
                SessionLifecycleCommand.Pause));

        Assert.True(result.IsSuccess);

        Assert.True(client.ReceiveLifecycleState(result.State!));

        Assert.Equal(GameStatus.Paused, client.ConfirmedController.Status);

        Assert.Equal(1L, client.LifecycleVersion);
    }

    [Fact]
    public void MultiplayerHost_CancelGame_RemovesActiveSession()
    {
        var context = new MultiplayerHostContext();

        var state = context.StartGame();

        var client = context.CreateClient(state);

        var result = context.Host.ReceiveLifecycleRequest(
            context.HostClientId,
            client.CreateLifecycleRequest(
                SessionLifecycleCommand.CancelGame));

        Assert.True(result.IsSuccess);

        Assert.False(context.Host.HasActiveGame);

        Assert.True(client.ReceiveLifecycleState(result.State!));

        Assert.True(client.IsSessionClosed);

        var lobbyState = context.Host.CaptureLobbyState();

        Assert.False(lobbyState.HasActiveGame);
        Assert.False(lobbyState.CanStart);
    }

    [Fact]
    public void MultiplayerHost_NewGameAfterCancellation_UsesNewSession()
    {
        var context = new MultiplayerHostContext();

        var first = context.StartGame();

        var client = context.CreateClient(first);

        var cancellation =
            context.Host.ReceiveLifecycleRequest(context.HostClientId, client.CreateLifecycleRequest(SessionLifecycleCommand.CancelGame));

        Assert.True(cancellation.IsSuccess);

        var second = context.StartGame();

        Assert.NotEqual(first.SessionId, second.SessionId);

        Assert.NotEqual(first.RoundId, second.RoundId);

        Assert.Equal(0L, second.Snapshot.Revision);
        Assert.Equal(0L, second.LifecycleVersion);
    }

    [Fact]
    public void MultiplayerHost_OldSessionAction_IsRejected()
    {
        var context = new MultiplayerHostContext();

        var first = context.StartGame();

        var client = context.CreateClient(first);

        var submission = client.Submit(new TestAction(first.PlayerMappings[0].PlayerId, 5));

        Assert.True(submission.IsSuccess);

        var cancellation =
            context.Host.ReceiveLifecycleRequest(context.HostClientId, client.CreateLifecycleRequest(SessionLifecycleCommand.CancelGame));

        Assert.True(cancellation.IsSuccess);

        context.StartGame();

        var dispatch = context.Host.ReceiveActionRequest(context.HostClientId, submission.Request!);

        Assert.False(dispatch.Response.Result.IsAccepted);
        Assert.Null(dispatch.Broadcast);
    }

    [Fact]
    public void MultiplayerHost_Close_ClosesActiveSession()
    {
        var context = new MultiplayerHostContext();

        context.StartGame();

        var result = context.Host.Close();

        Assert.True(result.IsSuccess);
        Assert.True(result.WasHost);

        Assert.True(context.Host.IsClosed);
        Assert.False(context.Host.HasActiveGame);

        Assert.NotNull(result.SessionState);
        Assert.True(result.SessionState!.IsClosed);
    }

    [Fact]
    public void MultiplayerHost_ClosedHost_RejectsJoin()
    {
        var context = new MultiplayerHostContext();

        context.Host.Close();

        var result = context.Host.Join(ClientId.New(), "Guest");

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public void MultiplayerHost_ClosedHost_RejectsStartGame()
    {
        var context = new MultiplayerHostContext();

        context.PrepareLobby();

        var request = context.CreateStartRequest();

        context.Host.Close();

        var result = context.Host.StartGame(context.HostClientId, request);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public void MultiplayerHost_ClosedHost_RejectsLobbyCommands()
    {
        var context = new MultiplayerHostContext();

        context.Host.Close();

        var result = context.Host.ReceiveLobbyCommand(
            context.HostClientId,
            new LobbyCommandRequest(
                context.Host.LobbyId,
                LobbyCommand.SetReady,
                IsReady: true));

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task MultiplayerHost_ConcurrentActions_OnlyOneIsAccepted()
    {
        var context = new MultiplayerHostContext();

        var state = context.StartGame();

        var playerId = state.PlayerMappings[0].PlayerId;

        var first = new ActionRequest(
            state.SessionId,
            state.RoundId,
            ActionRequestId.New(),
            0,
            new TestActionData(playerId, 5),
            state.LifecycleVersion);

        var second = new ActionRequest(
            state.SessionId,
            state.RoundId,
            ActionRequestId.New(),
            0,
            new TestActionData(playerId, 10),
            state.LifecycleVersion);

        var results = await Task.WhenAll(
            Task.Run(() => context.Host.ReceiveActionRequest(context.HostClientId, first)),

            Task.Run(() =>
                context.Host.ReceiveActionRequest(
                    context.HostClientId,
                    second)));

        Assert.Single(results, result => result.Response.Result.IsAccepted);

        Assert.Single(results, result => !result.Response.Result.IsAccepted);

        var finalState = context.Host.CaptureGameState(context.HostClientId);

        Assert.Equal(1L, finalState.Snapshot.Revision);

        Assert.Single(finalState.Snapshot.ActionHistory);
    }

    #endregion

}
