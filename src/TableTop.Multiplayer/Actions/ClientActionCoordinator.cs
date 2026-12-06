using System;
using System.Collections.Generic;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Multiplayer.Adapters;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Synchronization;
using TableTop.Multiplayer.Sessions;
using TableTop.Core.Snapshots;

namespace TableTop.Multiplayer.Actions;

public sealed class ClientActionCoordinator
{
    private readonly Func<GameSnapshot, GameController> _restoreController;

    private readonly Func<GameController, IGameMultiplayerAdapter>
        _adapterFactory;

    private readonly SortedDictionary<long, CommittedAction>
        _bufferedActions = new();

    private ActionRequest? _pendingRequest;

    private long _knownHostRevision;

    private bool _requiresSnapshot;

    public Guid SessionId { get; }

    public Guid RoundId { get; private set; }

    public LobbyPlayerId LocalPlayerId { get; }

    public GameController ConfirmedController { get; private set; }

    public GameController PredictedController { get; private set; }
    public long LifecycleVersion { get; private set; }

    public bool IsSessionClosed { get; private set; }

    public long ConfirmedRevision => ConfirmedController.Revision;

    public long PredictedRevision => PredictedController.Revision;

    public ActionRequest? PendingRequest => _pendingRequest;

    public bool HasPendingAction => _pendingRequest is not null;

    public bool RequiresSnapshot => _requiresSnapshot;

    public bool RequiresHistory => !IsSessionClosed && !_requiresSnapshot && _knownHostRevision > ConfirmedRevision;

    public bool IsSynchronized => !IsSessionClosed && !RequiresSnapshot && !RequiresHistory;

    public string? LastRejectionReason { get; private set; }

    public ClientActionCoordinator(
        Guid sessionId,
        Guid roundId,
        LobbyPlayerId localPlayerId,
        GameSnapshot initialSnapshot,
        Func<GameController> controllerFactory,
        Func<GameController, IGameMultiplayerAdapter> adapterFactory,
        long lifecycleVersion = 0)
        : this(
            sessionId,
            roundId,
            localPlayerId,
            initialSnapshot,
            CreateLegacyRestorer(controllerFactory),
            adapterFactory,
            lifecycleVersion)
    {
    }

    private ClientActionCoordinator(
        Guid sessionId,
        Guid roundId,
        LobbyPlayerId localPlayerId,
        GameSnapshot initialSnapshot,
        Func<GameSnapshot, GameController> restoreController,
        Func<GameController, IGameMultiplayerAdapter> adapterFactory,
        long lifecycleVersion)
    {
        if (sessionId == Guid.Empty)
            throw new ArgumentException("A session ID is required.", nameof(sessionId));

        if (roundId == Guid.Empty)
            throw new ArgumentException("A round ID is required.", nameof(roundId));

        if (lifecycleVersion < 0)
            throw new ArgumentOutOfRangeException(nameof(lifecycleVersion));

        LifecycleVersion = lifecycleVersion;

        SessionId = sessionId;
        RoundId = roundId;
        LocalPlayerId = localPlayerId;

        _restoreController = restoreController ?? throw new ArgumentNullException(nameof(restoreController));
        _adapterFactory = adapterFactory ?? throw new ArgumentNullException(nameof(adapterFactory));

        if (initialSnapshot is null)
            throw new ArgumentNullException(nameof(initialSnapshot));

        ConfirmedController = RestoreController(initialSnapshot);
        PredictedController = RestoreController(initialSnapshot);

        _knownHostRevision = initialSnapshot.Revision;
    }

    public static ClientActionCoordinator CreateWithSnapshotRestorer(
    Guid sessionId,
    Guid roundId,
    LobbyPlayerId localPlayerId,
    GameSnapshot initialSnapshot,
    Func<GameSnapshot, GameController> restoreController,
    Func<GameController, IGameMultiplayerAdapter> adapterFactory,
    long lifecycleVersion = 0)
    {
        return new ClientActionCoordinator(
            sessionId,
            roundId,
            localPlayerId,
            initialSnapshot,
            restoreController,
            adapterFactory,
            lifecycleVersion);
    }

    internal static Func<GameSnapshot, GameController> CreateLegacyRestorer(Func<GameController> controllerFactory)
    {
        if (controllerFactory is null)
            throw new ArgumentNullException(nameof(controllerFactory));

        return snapshot =>
        {
            var controller = controllerFactory()
                ?? throw new InvalidOperationException("The controller factory returned null.");

            if (controller.Status != GameStatus.NotStarted)
                throw new InvalidOperationException("The controller factory must return a new controller.");

            controller.RestoreSnapshot(snapshot);

            return controller;
        };
    }

    #region Action Submission and Reconciliation

    public ClientActionSubmissionResult Submit(GameAction action)
    {
        if (action is null)
            throw new ArgumentNullException(nameof(action));

        if (IsSessionClosed)
        {
            return ClientActionSubmissionResult.Failure("The game session has ended.");
        }

        if (!IsSynchronized)
        {
            return ClientActionSubmissionResult.Failure("The client is waiting for synchronization.");
        }

        if (HasPendingAction)
        {
            return ClientActionSubmissionResult.Failure("A previous action is awaiting confirmation.");
        }

        if (ConfirmedController.Status != GameStatus.InProgress)
        {
            return ClientActionSubmissionResult.Failure("The game is not currently accepting actions.");
        }

        var candidate = RestoreController(ConfirmedController.CaptureSnapshot());

        var adapter = CreateAdapter(candidate);

        var actionData = action.ToData();

        if (actionData is null)
        {
            throw new InvalidOperationException("The action returned null action data.");
        }

        var requestedAction = adapter.CreateAction(actionData);

        if (!Equals(requestedAction.ToData(), actionData))
        {
            throw new InvalidOperationException("The adapter reconstructed different action data.");
        }

        if (!requestedAction.CanBeRequested)
        {
            return ClientActionSubmissionResult.Failure("This action cannot be submitted as a player request.");
        }

        if (!adapter.CanPlayerSubmitAction(LocalPlayerId, requestedAction, out var permissionError))
        {
            return ClientActionSubmissionResult.Failure(permissionError ?? "The player cannot submit this action.");
        }

        var validation = candidate.TryValidateAction(requestedAction);

        if (!validation.IsSuccess)
        {
            return ClientActionSubmissionResult.Failure(validation.ErrorMessage ?? "The game rejected the action.");
        }

        if (requestedAction.SupportsPrediction && !requestedAction.RequiresResolution)
        {
            var prediction = candidate.TryExecuteResolvedAction(requestedAction);

            if (!prediction.IsSuccess)
            {
                return ClientActionSubmissionResult.Failure(prediction.ErrorMessage ?? "The game rejected the predicted action.");
            }
        }

        var request = new ActionRequest(SessionId, RoundId, ActionRequestId.New(), ConfirmedRevision, actionData, LifecycleVersion);

        PredictedController = candidate;

        _pendingRequest = request;

        LastRejectionReason = null;

        return ClientActionSubmissionResult.Success(request);
    }

    public void ReceiveResponse(ActionResponse response)
    {
        if (response is null)
            throw new ArgumentNullException(nameof(response));

        if (IsSessionClosed)
            return;

        if (!MatchesCurrentRound(response.SessionId, response.RoundId))
        {
            return;
        }

        if (_pendingRequest is not { } pending || pending.RequestId != response.RequestId)
        {
            return;
        }

        var result = response.Result;

        if (result.IsAccepted)
        {
            if (result.CommittedEntry is not { } entry
                || entry.Revision != result.Revision
                || entry.Revision != pending.ExpectedRevision + 1
                || !MatchesPendingOutcome(pending, entry.ActionData))
            {
                MarkSnapshotRequired();
                return;
            }

            ReceiveCommittedAction(new CommittedAction(SessionId, RoundId, LocalPlayerId, response.RequestId, entry));

            return;
        }

        _pendingRequest = null;

        LastRejectionReason = result.ErrorMessage ?? "The host rejected the action.";

        _knownHostRevision = Math.Max(_knownHostRevision, result.Revision);

        RebuildPrediction();
    }

    public void ReceiveCommittedAction(CommittedAction committedAction)
    {
        if (committedAction is null)
            throw new ArgumentNullException(nameof(committedAction));

        if (IsSessionClosed)
            return;

        if (!MatchesCurrentRound(committedAction.SessionId, committedAction.RoundId))
        {
            return;
        }

        if (_requiresSnapshot)
            return;

        if (committedAction.Revision < 1)
        {
            MarkSnapshotRequired();
            return;
        }

        if (_pendingRequest is { } pending
            && committedAction.OriginPlayerId == LocalPlayerId
            && committedAction.RequestId == pending.RequestId)
        {
            if (committedAction.Revision
                    != pending.ExpectedRevision + 1
                || !MatchesPendingOutcome(
                    pending,
                    committedAction.Entry.ActionData))
            {
                MarkSnapshotRequired();
                return;
            }
        }

        _knownHostRevision = Math.Max(_knownHostRevision, committedAction.Revision);

        // This revision has already been applied.
        if (committedAction.Revision <= ConfirmedRevision)
        {
            var existingEntry = ConfirmedController.ActionHistory[
                    (int)(committedAction.Revision - 1)];

            if (!Equals(existingEntry, committedAction.Entry))
            {
                MarkSnapshotRequired();
                return;
            }

            ClearMatchingPendingRequest(committedAction);

            RebuildPrediction();

            return;
        }

        // A duplicate buffered revision must contain the same data.
        if (_bufferedActions.TryGetValue(committedAction.Revision, out var existing))
        {
            if (!Equals(existing, committedAction))
                MarkSnapshotRequired();

            return;
        }

        _bufferedActions.Add(committedAction.Revision, committedAction);

        ApplyBufferedActions();
    }

    private bool MatchesPendingOutcome(ActionRequest pending, GameActionData resolvedData)
    {
        if (resolvedData.ActorPlayerId != pending.ActionData.ActorPlayerId)
        {
            return false;
        }

        try
        {
            var adapter = CreateAdapter(ConfirmedController);

            var requestedAction = adapter.CreateAction(pending.ActionData);

            var resolvedAction = adapter.CreateAction(resolvedData);

            if (!requestedAction.CanBeRequested || resolvedAction.RequiresResolution)
            {
                return false;
            }

            if (!Equals(requestedAction.ToData(), pending.ActionData) || !Equals(resolvedAction.ToData(), resolvedData))
            {
                return false;
            }

            return requestedAction.MatchesResolvedData(resolvedData);
        }
        catch (InvalidGameActionDataException)
        {
            return false;
        }
    }

    private void ApplyBufferedActions()
    {
        while (_bufferedActions.TryGetValue(ConfirmedRevision + 1, out var committedAction))
        {
            var candidate = RestoreController(ConfirmedController.CaptureSnapshot());

            var adapter = CreateAdapter(candidate);

            GameAction action;

            try
            {
                action = adapter.CreateAction(committedAction.Entry.ActionData);
            }
            catch (InvalidGameActionDataException)
            {
                MarkSnapshotRequired();
                return;
            }

            if (!Equals(action.ToData(), committedAction.Entry.ActionData))
            {
                MarkSnapshotRequired();
                return;
            }

            var result = candidate.TryExecuteResolvedAction(action);

            if (!result.IsSuccess || candidate.Revision != committedAction.Revision)
            {
                MarkSnapshotRequired();
                return;
            }

            var actualEntry = candidate.ActionHistory[
                candidate.ActionHistory.Count - 1];

            if (!Equals(actualEntry, committedAction.Entry))
            {
                MarkSnapshotRequired();
                return;
            }

            ConfirmedController = candidate;

            _bufferedActions.Remove(committedAction.Revision);

            ClearMatchingPendingRequest(committedAction);

            if (_requiresSnapshot)
                return;
        }

        RebuildPrediction();
    }

    private void ClearMatchingPendingRequest(CommittedAction committedAction)
    {
        if (_pendingRequest is not { } pending)
            return;

        if (committedAction.OriginPlayerId != LocalPlayerId || committedAction.RequestId != pending.RequestId)
        {
            return;
        }

        if (committedAction.Revision != pending.ExpectedRevision + 1 || !MatchesPendingOutcome(pending, committedAction.Entry.ActionData))
        {
            MarkSnapshotRequired();
            return;
        }

        _pendingRequest = null;
    }

    private void RebuildPrediction()
    {
        var candidate = RestoreController(ConfirmedController.CaptureSnapshot());

        // Do not rebase a pending request onto a newer revision.
        // The host validates its original ExpectedRevision.
        if (IsSynchronized && _pendingRequest is { } pending && pending.ExpectedRevision == ConfirmedRevision)
        {
            var adapter = CreateAdapter(candidate);

            var action = adapter.CreateAction(pending.ActionData);

            if (!action.CanBeRequested || !action.SupportsPrediction || action.RequiresResolution)
            {
                // Keep the predicted controller at the confirmed state.
                // The request remains pending.
                PredictedController = candidate;
                return;
            }

            var result = candidate.TryExecuteResolvedAction(action);

            if (!result.IsSuccess)
            {
                MarkSnapshotRequired();
                return;
            }
        }

        PredictedController = candidate;
    }

    #endregion

    #region State Restoration and Synchronization Helpers

    public bool ApplySnapshot(Guid sessionId, Guid roundId, GameSnapshot snapshot)
    {
        if (snapshot is null)
            throw new ArgumentNullException(nameof(snapshot));

        if (IsSessionClosed)
            return false;

        if (!MatchesCurrentRound(sessionId, roundId))
            return false;

        if (snapshot.Revision < ConfirmedRevision || snapshot.Revision < _knownHostRevision)
        {
            return false;
        }

        var (confirmed, predicted) = RestoreControllers(snapshot);

        ConfirmedController = confirmed;

        PredictedController = predicted;

        ResetSynchronizationState(snapshot.Revision);

        return true;
    }

    public void BeginRound(Guid roundId, GameSnapshot initialSnapshot)
    {
        if (roundId == Guid.Empty)
            throw new ArgumentException("A round ID is required.", nameof(roundId));

        if (roundId == RoundId)
            throw new InvalidOperationException("This round is already active.");

        if (IsSessionClosed)
        {
            throw new InvalidOperationException("The game session has ended.");
        }

        if (initialSnapshot is null)
            throw new ArgumentNullException(nameof(initialSnapshot));

        if (initialSnapshot.Revision != 0)
        {
            throw new ArgumentException("A new round must begin at revision zero.", nameof(initialSnapshot));
        }

        var (confirmed, predicted) = RestoreControllers(initialSnapshot);

        RoundId = roundId;

        ConfirmedController = confirmed;

        PredictedController = predicted;

        ResetSynchronizationState(0);
    }

    private void ResetSynchronizationState(long knownHostRevision)
    {
        _pendingRequest = null;
        _bufferedActions.Clear();
        _knownHostRevision = knownHostRevision;
        _requiresSnapshot = false;
        LastRejectionReason = null;
    }

    private (GameController Confirmed, GameController Predicted) RestoreControllers(GameSnapshot snapshot)
    {
        return (RestoreController(snapshot), RestoreController(snapshot));
    }

    private GameController RestoreController(GameSnapshot snapshot)
    {
        var controller = _restoreController(snapshot)
            ?? throw new InvalidOperationException("The snapshot restorer returned null.");

        if (controller.Status != snapshot.Status)
            throw new InvalidOperationException("The restored controller status does not match the snapshot.");

        if (controller.Revision != snapshot.Revision)
            throw new InvalidOperationException("The restored controller revision does not match the snapshot.");

        return controller;
    }

    private IGameMultiplayerAdapter CreateAdapter(GameController controller)
    {
        return _adapterFactory(controller) ?? throw new InvalidOperationException("The adapter factory returned null.");
    }

    private bool MatchesCurrentRound(Guid sessionId, Guid roundId)
    {
        return sessionId == SessionId && roundId == RoundId;
    }

    private void MarkSnapshotRequired()
    {
        _requiresSnapshot = true;

        _bufferedActions.Clear();

        PredictedController = RestoreController(ConfirmedController.CaptureSnapshot());
    }

    #endregion

    #region History and Snapshot Synchronization

    public HistoryRequest CreateHistoryRequest()
    {
        if (!RequiresHistory)
        {
            throw new InvalidOperationException("The client does not require history synchronization.");
        }

        return new HistoryRequest(SessionId, RoundId, ConfirmedRevision);
    }

    public void ReceiveHistoryResponse(HistoryResponse response)
    {
        if (response is null)
            throw new ArgumentNullException(nameof(response));

        if (IsSessionClosed)
            return;

        if (!MatchesCurrentRound(response.SessionId,response.RoundId))
            return;

        if (response.LifecycleVersion < LifecycleVersion)
            return;

        if (response.LifecycleVersion > LifecycleVersion)
        {
            MarkSnapshotRequired();
            return;
        }

        if (_requiresSnapshot)
            return;

        if (response.CurrentRevision < ConfirmedRevision)
            return;

        _knownHostRevision = Math.Max(_knownHostRevision, response.CurrentRevision);

        if (response.RequiresSnapshot)
        {
            MarkSnapshotRequired();
            return;
        }

        foreach (var action in response.Actions)
        {
            if (!MatchesCurrentRound(action.SessionId, action.RoundId) || action.Revision > response.CurrentRevision)
            {
                MarkSnapshotRequired();
                return;
            }
        }

        foreach (var action in response.Actions)
        {
            ReceiveCommittedAction(action);

            if (_requiresSnapshot)
                return;
        }

        RebuildPrediction();
    }

    public SnapshotRequest CreateSnapshotRequest()
    {
        return new SnapshotRequest(SessionId, RoundId);
    }

    public bool ReceiveSnapshotResponse(SnapshotResponse response)
    {
        if (response is null)
            throw new ArgumentNullException(nameof(response));

        if (IsSessionClosed)
            return false;

        if (response.SessionId != SessionId)
            return false;

        if (response.LifecycleVersion < LifecycleVersion)
            return false;

        if (response.LifecycleVersion > LifecycleVersion)
        {
            return ReceiveLifecycleState(
                new SessionLifecycleState(
                    response.SessionId,
                    response.RoundId,
                    response.LifecycleVersion,
                    response.Snapshot.Status,
                    false,
                    response.Snapshot));
        }

        return ApplySnapshot(response.SessionId, response.RoundId, response.Snapshot);
    }

    #endregion

    #region Session Lifecycle and Reconnection

    public SessionLifecycleRequest CreateLifecycleRequest(SessionLifecycleCommand command)
    {
        if (IsSessionClosed)
        {
            throw new InvalidOperationException("The game session has ended.");
        }

        return new SessionLifecycleRequest(SessionId, RoundId, LifecycleVersion, command);
    }

    public bool ReceiveLifecycleState(SessionLifecycleState state)
    {
        if (state is null)
            throw new ArgumentNullException(nameof(state));

        if (IsSessionClosed)
            return false;

        if (state.SessionId != SessionId)
            return false;

        // Ignore duplicate or outdated lifecycle messages.
        if (state.LifecycleVersion <= LifecycleVersion)
            return false;

        if (state.RoundId == Guid.Empty)
            return false;

        if (state.IsClosed)
        {
            if (state.Snapshot is not null)
                return false;

            var predicted = RestoreController(ConfirmedController.CaptureSnapshot());

            LifecycleVersion = state.LifecycleVersion;

            RoundId = state.RoundId;

            IsSessionClosed = true;

            _pendingRequest = null;

            _bufferedActions.Clear();

            _requiresSnapshot = false;

            _knownHostRevision = ConfirmedRevision;

            PredictedController = predicted;

            LastRejectionReason = null;

            return true;
        }

        if (state.Snapshot is not { } snapshot)
            return false;

        if (snapshot.Status != state.Status)
            return false;

        var isNewRound = state.RoundId != RoundId;

        if (!isNewRound && snapshot.Revision < ConfirmedRevision)
        {
            // A newer lifecycle message may contain an older
            // gameplay snapshot. Request current state instead
            // of rolling back confirmed actions.
            MarkSnapshotRequired();

            return false;
        }

        var (confirmed, predictedController) = RestoreControllers(snapshot);

        var knownRevision = isNewRound
            ? snapshot.Revision
            : Math.Max(_knownHostRevision, snapshot.Revision);

        if (isNewRound)
        {
            _bufferedActions.Clear();
        }
        else
        {
            var obsoleteRevisions = new List<long>();

            foreach (var revision in _bufferedActions.Keys)
            {
                if (revision <= snapshot.Revision)
                    obsoleteRevisions.Add(revision);
            }

            foreach (var revision in obsoleteRevisions)
                _bufferedActions.Remove(revision);
        }

        ConfirmedController = confirmed;

        PredictedController = predictedController;

        RoundId = state.RoundId;

        LifecycleVersion = state.LifecycleVersion;

        _knownHostRevision = knownRevision;

        _pendingRequest = null;

        _requiresSnapshot = false;

        LastRejectionReason = null;

        ApplyBufferedActions();

        return true;
    }

    public bool RestoreAfterReconnect(SessionLifecycleState state)
    {
        if (state is null)
            throw new ArgumentNullException(nameof(state));

        if (IsSessionClosed)
            return false;

        if (state.SessionId != SessionId)
            return false;

        if (state.IsClosed)
            return false;

        if (state.RoundId == Guid.Empty)
            return false;

        if (state.LifecycleVersion < LifecycleVersion)
            return false;

        if (state.Snapshot is not { } snapshot)
            return false;

        if (snapshot.Status != state.Status)
            return false;

        if (state.LifecycleVersion == LifecycleVersion && state.RoundId != RoundId)
        {
            return false;
        }

        var (confirmed, predicted) = RestoreControllers(snapshot);

        ConfirmedController = confirmed;

        PredictedController = predicted;

        RoundId = state.RoundId;

        LifecycleVersion = state.LifecycleVersion;

        ResetSynchronizationState(snapshot.Revision);

        return true;
    }

    #endregion

}
