using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using TableTop.Core.Actions;
using TableTop.Core.Areas;
using TableTop.Core.Identifiers;
using TableTop.Core.Objects;
using TableTop.Core.Phases;
using TableTop.Core.Players;
using TableTop.Core.Snapshots;
using TableTop.Core.State;
using TableTop.Core.Turns;

namespace TableTop.Core;

public abstract class GameController
{
    private readonly Queue<GameAction> _actionQueue = [];

    private readonly List<GameActionHistoryEntry> _actionHistory = [];

    private readonly ReadOnlyCollection<GameActionHistoryEntry>
        _actionHistoryView;

    private bool _isProcessingActions;
    private bool _isExecutingAction;
    private bool _isInitializing;

    private PhaseManager _phases = new();

    public GamePhase? CurrentPhase => _phases.CurrentPhase;

    public int PhaseDepth => _phases.Depth;

    public GameState State { get; private set; } = new();

    public GameStatus Status { get; private set; } = GameStatus.NotStarted;

    public TurnManager Turns { get; private set; } = new();

    /// <summary>
    /// Successfully committed root actions, in revision order.
    /// </summary>
    public IReadOnlyList<GameActionHistoryEntry> ActionHistory => _actionHistoryView;

    /// <summary>
    /// The latest committed action revision.
    /// </summary>
    public long Revision { get; private set; }

    protected GameController()
    {
        _actionHistoryView = _actionHistory.AsReadOnly();
    }

    #region Game Lifecycle

    public void Start()
    {
        if (Status != GameStatus.NotStarted)
            throw new InvalidOperationException("The game has already been started.");

        InitializeFreshGameState();
    }

    public void Rematch()
    {
        if (Status != GameStatus.Finished)
            throw new InvalidOperationException("A rematch can only be started after the game has finished.");

        InitializeFreshGameState();
    }

    public void Pause()
    {
        if (Status != GameStatus.InProgress)
            throw new InvalidOperationException("Only an in-progress game can be paused.");

        Status = GameStatus.Paused;
    }

    public void Resume()
    {
        if (Status != GameStatus.Paused)
            throw new InvalidOperationException("Only a paused game can be resumed.");

        Status = GameStatus.InProgress;
    }

    protected void FinishGame()
    {
        if (Status != GameStatus.InProgress)
            throw new InvalidOperationException("Only an in-progress game can be finished.");

        Status = GameStatus.Finished;
    }

    protected abstract void InitializeGame();

    private void InitializeFreshGameState()
    {
        var previousState = State;
        var previousTurns = Turns;
        var previousStatus = Status;
        var previousPhases = _phases;
        var previousHistory = _actionHistory.ToArray();
        var previousRevision = Revision;

        State = new GameState();
        Turns = new TurnManager();
        _phases = new PhaseManager();

        _actionHistory.Clear();
        Revision = 0;

        _isInitializing = true;

        try
        {
            InitializeGame();
            Status = GameStatus.InProgress;
        }
        catch
        {
            State = previousState;
            Turns = previousTurns;
            Status = previousStatus;
            _phases = previousPhases;

            _actionHistory.Clear();
            _actionHistory.AddRange(previousHistory);
            Revision = previousRevision;

            throw;
        }
        finally
        {
            _isInitializing = false;
        }
    }

    #endregion

    #region Action Validation and Execution

    /// <summary>
    /// Validates a requested action without executing or resolving it.
    /// </summary>
    public GameActionResult TryValidateAction(GameAction action)
    {
        if (action is null)
            throw new ArgumentNullException(nameof(action));

        if (!action.CanBeRequested)
        {
            return GameActionResult.Failure("This action cannot be submitted as a request.");
        }

        return ValidateActionForExecution(action);
    }

    private GameActionResult ValidateActionForExecution(GameAction action)
    {
        if (Status != GameStatus.InProgress)
        {
            return GameActionResult.Failure("The game is not currently accepting actions.");
        }

        if (_isProcessingActions || _isInitializing)
        {
            throw new InvalidOperationException("The controller is already processing an operation.");
        }

        if (!ValidateAction(action, out var errorMessage))
        {
            return GameActionResult.Failure(errorMessage ?? "The action is invalid.");
        }

        return GameActionResult.Success();
    }

    /// <summary>
    /// Authoritatively validates, resolves and executes
    /// a requested action.
    /// </summary>
    public GameActionResult TryExecuteAction(GameAction action)
    {
        var validation = TryValidateAction(action);

        if (!validation.IsSuccess)
            return validation;

        return ExecuteActionTransaction(action, resolve: action.RequiresResolution);
    }

    /// <summary>
    /// Executes an already resolved, deterministic action.
    ///
    /// Intended for prediction, committed multiplayer actions
    /// and history replay.
    /// </summary>
    public GameActionResult TryExecuteResolvedAction(GameAction action)
    {
        if (action is null)
            throw new ArgumentNullException(nameof(action));

        if (action.RequiresResolution)
        {
            return GameActionResult.Failure("The action must be resolved before execution.");
        }

        var validation = ValidateActionForExecution(action);

        if (!validation.IsSuccess)
            return validation;

        return ExecuteActionTransaction(action, resolve: false);
    }

    /// <summary>
    /// Executes a root action and its generated actions
    /// as a single atomic transaction.
    /// </summary>
    private GameActionResult ExecuteActionTransaction(GameAction action, bool resolve)
    {
        var checkpoint = CaptureTransactionCheckpoint();

        _isProcessingActions = true;
        _actionQueue.Clear();

        try
        {
            var rootAction = action;

            if (resolve)
            {
                rootAction = ResolveAction(action) ?? throw new InvalidOperationException("Action resolution returned null.");

                if (rootAction.RequiresResolution)
                {
                    throw new InvalidOperationException("Action resolution returned an unresolved action.");
                }

                if (rootAction.ActorPlayerId != action.ActorPlayerId)
                {
                    throw new InvalidOperationException("Action resolution changed the acting player.");
                }

                if (!ValidateAction(rootAction, out var resolutionError))
                {
                    throw new InvalidOperationException(resolutionError ?? "The resolved action is invalid.");
                }
            }

            var actionData = rootAction.ToData();

            if (actionData is null)
            {
                throw new InvalidOperationException("An action returned null action data.");
            }

            if (resolve && !action.MatchesResolvedData(actionData))
            {
                throw new InvalidOperationException("The resolved action does not match the request.");
            }

            _actionQueue.Enqueue(rootAction);

            var isInitialAction = true;

            while (_actionQueue.Count > 0)
            {
                var currentAction = _actionQueue.Dequeue();

                if (currentAction.RequiresResolution)
                {
                    throw new InvalidOperationException("Generated actions must be deterministic.");
                }

                if (!isInitialAction
                    && !ValidateAction(
                        currentAction,
                        out var errorMessage))
                {
                    throw new InvalidOperationException(errorMessage ?? "A generated action is invalid.");
                }

                _isExecutingAction = true;

                try
                {
                    ExecuteAction(currentAction);
                }
                finally
                {
                    _isExecutingAction = false;
                }

                isInitialAction = false;
            }

            CommitAction(actionData);

            return GameActionResult.Success();
        }
        catch (Exception executionException)
        {
            _actionQueue.Clear();

            try
            {
                RestoreTransactionCheckpoint(checkpoint);
            }
            catch (Exception rollbackException)
            {
                throw new AggregateException(
                    "Action execution failed and transaction rollback also failed.",
                    executionException,
                    rollbackException);
            }

            throw;
        }
        finally
        {
            _actionQueue.Clear();
            _isExecutingAction = false;
            _isProcessingActions = false;
        }
    }

    protected abstract bool ValidateAction(GameAction action, out string? errorMessage);

    protected abstract void ExecuteAction(GameAction action);

    /// <summary>
    /// Resolves a requested action into a deterministic action.
    ///
    /// Override this for actions that require authoritative
    /// decisions, such as random outcomes.
    ///
    /// Resolution must not modify game state.
    /// </summary>
    protected virtual GameAction ResolveAction(GameAction action)
    {
        return action;
    }

    protected void QueueAction(GameAction action)
    {
        if (action is null)
            throw new ArgumentNullException(nameof(action));

        if (!_isExecutingAction)
        {
            throw new InvalidOperationException("Actions can only be queued while executing another action.");
        }

        if (action.RequiresResolution)
        {
            throw new InvalidOperationException("Generated actions must be deterministic.");
        }

        _actionQueue.Enqueue(action);
    }

    #endregion

    #region Action History and Replay

    private void CommitAction(GameActionData actionData)
    {
        var nextRevision = checked(Revision + 1);

        _actionHistory.Add(new GameActionHistoryEntry(nextRevision, actionData));

        Revision = nextRevision;
    }

    /// <summary>
    /// Reconstructs a game by replaying its committed action history.
    ///
    /// Replay can only be performed on a controller that has not
    /// yet been started.
    ///
    /// If replay fails, the controller is restored to a fresh,
    /// initialized game state with no actions applied.
    /// </summary>
    public void ReplayHistory(IEnumerable<GameActionHistoryEntry> history)
    {
        if (history is null)
            throw new ArgumentNullException(nameof(history));

        if (Status != GameStatus.NotStarted)
            throw new InvalidOperationException("History can only be replayed on a game that has not been started.");

        // Copy the history before changing the controller.
        // This also prevents a caller from modifying the collection
        // while replay is in progress.
        var entries = new List<GameActionHistoryEntry>();

        foreach (var entry in history)
        {
            if (entry is null)
                throw new ArgumentException("History cannot contain null entries.", nameof(history));

            if (entry.ActionData is null)
                throw new ArgumentException("History entries must contain action data.", nameof(history));

            entries.Add(entry);
        }

        // Validate the revision sequence before initializing the game.
        for (var i = 0; i < entries.Count; i++)
        {
            var expectedRevision = (long)i + 1;

            if (entries[i].Revision != expectedRevision)
            {
                throw new ArgumentException(
                    $"Invalid history revision. Expected {expectedRevision}, " +
                    $"but found {entries[i].Revision}.",
                    nameof(history));
            }
        }

        // Initialize the game using its normal initialization logic.
        Start();

        // Keep a checkpoint so the entire replay can be rolled back,
        // rather than leaving a partially reconstructed game.
        var checkpoint = CaptureTransactionCheckpoint();
        var previousHistory = _actionHistory.ToArray();
        var previousRevision = Revision;

        try
        {
            foreach (var entry in entries)
            {
                var action = CreateActionFromData(entry.ActionData);

                if (action is null)
                    throw new InvalidOperationException("The game controller returned a null action.");

                // Ensure the reconstructed action represents exactly
                // the same data as the original history entry.
                var reconstructedData = action.ToData();

                if (reconstructedData is null
                    || !reconstructedData.Equals(entry.ActionData))
                {
                    throw new InvalidOperationException(
                        $"The reconstructed action does not match " +
                        $"history revision {entry.Revision}.");
                }

                var result = TryExecuteResolvedAction(action);

                if (!result.IsSuccess)
                {
                    throw new InvalidOperationException(
                        $"Failed to replay history revision {entry.Revision}: " +
                        (result.ErrorMessage ?? "The action was rejected."));
                }

                if (Revision != entry.Revision)
                {
                    throw new InvalidOperationException($"Replay produced revision {Revision}, " + $"but expected {entry.Revision}.");
                }
            }
        }
        catch (Exception replayException)
        {
            try
            {
                RestoreTransactionCheckpoint(checkpoint);

                _actionHistory.Clear();
                _actionHistory.AddRange(previousHistory);

                Revision = previousRevision;
            }
            catch (Exception rollbackException)
            {
                throw new AggregateException("History replay failed and rollback also failed.", replayException, rollbackException);
            }

            throw;
        }
    }

    /// <summary>
    /// Reconstructs a game-specific action from its immutable data.
    /// </summary>
    protected abstract GameAction CreateActionFromData(GameActionData actionData);

    #endregion

    #region Transaction Checkpoints

    private GameControllerCheckpoint CaptureTransactionCheckpoint()
    {
        return new GameControllerCheckpoint(
            State.CaptureCheckpoint(),
            Turns.CaptureState(),
            _phases.CaptureState(),
            Status,
            CaptureGameSpecificTransactionState());
    }

    private void RestoreTransactionCheckpoint(GameControllerCheckpoint checkpoint)
    {
        State.RestoreCheckpoint(checkpoint.State);
        Turns.RestoreState(checkpoint.Turns);
        _phases.RestoreState(checkpoint.Phases);
        Status = checkpoint.Status;

        RestoreGameSpecificTransactionState(checkpoint.GameSpecificState);
    }

    /// <summary>
    /// Captures additional mutable state owned by a derived controller.
    ///
    /// Override this if executing an action can modify fields that
    /// are not represented by GameState, TurnManager or PhaseManager.
    /// Return an independent snapshot.
    /// </summary>
    protected virtual object? CaptureGameSpecificTransactionState() => null;

    /// <summary>
    /// Restores state captured by CaptureGameSpecificTransactionState.
    /// </summary>
    protected virtual void RestoreGameSpecificTransactionState(object? state)
    {
    }

    private sealed class GameControllerCheckpoint
    {
        public GameStateCheckpoint State { get; }

        public TurnManagerState Turns { get; }

        public PhaseManagerState Phases { get; }

        public GameStatus Status { get; }

        public object? GameSpecificState { get; }

        public GameControllerCheckpoint(
            GameStateCheckpoint state,
            TurnManagerState turns,
            PhaseManagerState phases,
            GameStatus status,
            object? gameSpecificState)
        {
            State = state;
            Turns = turns;
            Phases = phases;
            Status = status;
            GameSpecificState = gameSpecificState;
        }
    }

    #endregion

    #region Snapshots

    /// <summary>
    /// Stable identifier for this game's snapshot format.
    /// Override this in the concrete game controller.
    /// </summary>
    protected virtual string SnapshotGameTypeId => GetType().FullName ?? GetType().Name;

    /// <summary>
    /// Version of this game's snapshot data.
    /// Increment when its snapshot format changes incompatibly.
    /// </summary>
    protected virtual int SnapshotGameVersion => 1;

    public GameSnapshot CaptureSnapshot()
    {
        if (Status == GameStatus.NotStarted)
            throw new InvalidOperationException("A game must be started before it can be snapshotted.");

        return new GameSnapshot(
            SnapshotGameTypeId,
            SnapshotGameVersion,
            Status,
            Revision,
            Turns.CaptureSnapshot(),
            State.Ids.CaptureSnapshot(),
            _actionHistory,
            _phases.CaptureSnapshotData(),
            CaptureGameSnapshotData());
    }

    public void RestoreSnapshot(GameSnapshot snapshot)
    {
        if (snapshot is null)
            throw new ArgumentNullException(nameof(snapshot));

        if (_isProcessingActions || _isInitializing)
        {
            throw new InvalidOperationException("A snapshot cannot be restored while the controller is busy.");
        }

        if (Status != GameStatus.NotStarted)
            throw new InvalidOperationException("A snapshot can only be restored into a new game controller.");

        if (snapshot.FormatVersion != GameSnapshot.CurrentFormatVersion)
            throw new NotSupportedException($"Unsupported snapshot format version: {snapshot.FormatVersion}.");

        if (snapshot.GameTypeId != SnapshotGameTypeId)
            throw new ArgumentException("The snapshot belongs to a different game type.", nameof(snapshot));

        if (snapshot.GameVersion != SnapshotGameVersion)
            throw new NotSupportedException("The snapshot uses an unsupported game version.");

        if (snapshot.ActionHistory.Count != snapshot.Revision)
            throw new ArgumentException("Snapshot revision does not match its action history.", nameof(snapshot));

        for (var i = 0; i < snapshot.ActionHistory.Count; i++)
        {
            if (snapshot.ActionHistory[i].Revision != i + 1)
                throw new ArgumentException("Snapshot action history contains invalid revisions.", nameof(snapshot));
        }

        if (!Enum.IsDefined(typeof(GameStatus), snapshot.Status)
            || snapshot.Status == GameStatus.NotStarted)
        {
            throw new ArgumentException("The snapshot contains an invalid game status.", nameof(snapshot));
        }

        // Rebuild the common controller state.

        var previousState = State;
        var previousTurns = Turns;
        var previousPhases = _phases;
        var previousStatus = Status;
        var previousRevision = Revision;
        var previousHistory = _actionHistory.ToArray();
        var previousGameSpecificState = CaptureGameSpecificTransactionState();

        try
        {
            State = new GameState();
            Turns = new TurnManager();
            _phases = new PhaseManager();

            _actionHistory.Clear();
            Revision = 0;
            Status = GameStatus.NotStarted;

            RestoreGameSnapshotData(snapshot.GameData);

            ValidateRestoredIdCounters(snapshot.IdFactory);

            var restoredPhases = new List<GamePhase>();

            foreach (var phaseData in snapshot.Phases)
            {
                restoredPhases.Add(CreatePhaseFromSnapshotData(phaseData));
            }

            _phases.RestoreSnapshot(restoredPhases);

            Turns.RestoreSnapshot(snapshot.Turns);

            State.Ids.RestoreSnapshot(snapshot.IdFactory);

            if (snapshot.Turns.CurrentPlayerId is { } currentPlayerId
                && !State.TryGetPlayer(currentPlayerId, out _))
            {
                throw new ArgumentException("The snapshot's current player is not registered.", nameof(snapshot));
            }

            _actionHistory.AddRange(snapshot.ActionHistory);

            Revision = snapshot.Revision;
            Status = snapshot.Status;
        }
        catch (Exception restoreException)
        {
            State = previousState;
            Turns = previousTurns;
            _phases = previousPhases;
            Status = previousStatus;
            Revision = previousRevision;

            _actionHistory.Clear();
            _actionHistory.AddRange(previousHistory);

            try
            {
                RestoreGameSpecificTransactionState(previousGameSpecificState);
            }
            catch (Exception rollbackException)
            {
                throw new AggregateException("Snapshot restoration failed and rollback also failed.", restoreException, rollbackException);
            }

            throw;
        }

    }

    private void ValidateRestoredIdCounters(GameIdFactorySnapshot snapshot)
    {
        if (snapshot.NextGameObjectId < 0
            || snapshot.NextGameAreaId < 0
            || snapshot.NextPlayerId < 0)
        {
            throw new ArgumentException("Snapshot ID counters cannot be negative.", nameof(snapshot));
        }

        var maximumObjectId = 0;

        foreach (var gameObject in State.GameObjects)
        {
            maximumObjectId = Math.Max(maximumObjectId, gameObject.Id.ToInt());
        }

        var maximumAreaId = 0;

        foreach (var gameArea in State.GameAreas)
        {
            maximumAreaId = Math.Max(maximumAreaId, gameArea.Id.ToInt());
        }

        var maximumPlayerId = 0;

        foreach (var player in State.Players)
        {
            maximumPlayerId = Math.Max(maximumPlayerId, player.Id.ToInt());
        }

        if (snapshot.NextGameObjectId < maximumObjectId
            || snapshot.NextGameAreaId < maximumAreaId
            || snapshot.NextPlayerId < maximumPlayerId)
        {
            throw new ArgumentException("Snapshot ID counters are lower than IDs already registered.", nameof(snapshot));
        }
    }

    /// <summary>
    /// Captures the game-specific snapshot data.
    /// </summary>
    protected virtual GameSnapshotData CaptureGameSnapshotData()
    {
        throw new NotSupportedException("This game does not implement snapshot capture.");
    }

    /// <summary>
    /// Restores game-specific data into the fresh controller state.
    /// </summary>
    protected virtual void RestoreGameSnapshotData(GameSnapshotData gameData)
    {
        throw new NotSupportedException("This game does not implement snapshot restoration.");
    }

    /// <summary>
    /// Reconstructs a phase from its snapshot representation.
    /// </summary>
    protected virtual GamePhase CreatePhaseFromSnapshotData(GamePhaseSnapshotData phaseData)
    {
        throw new NotSupportedException($"This game does not support restoring phase " + $"'{phaseData.PhaseType}'.");
    }

    #endregion

    #region Turn and Phase Management

    protected void StartTurn(PlayerId playerId)
    {
        if (Status != GameStatus.InProgress && !_isInitializing)
            throw new InvalidOperationException("A turn can only be started during game initialisation or while the game is in progress.");

        if (!State.TryGetPlayer(playerId, out _))
            throw new InvalidOperationException("The specified player is not registered in the game.");

        Turns.StartTurn(playerId);
    }

    protected void EndTurn()
    {
        if (Status != GameStatus.InProgress)
            throw new InvalidOperationException("A turn can only be ended while the game is in progress.");

        Turns.EndTurn();
    }

    protected void StartPhase(GamePhase phase)
    {
        EnsurePhaseTransitionAllowed();
        _phases.Start(phase);
    }

    protected void PushPhase(GamePhase phase)
    {
        EnsurePhaseTransitionAllowed();
        _phases.Push(phase);
    }

    protected void CompletePhase()
    {
        EnsurePhaseTransitionAllowed();
        _phases.Complete();
    }

    protected void EndPhases()
    {
        EnsurePhaseTransitionAllowed();
        _phases.EndAll();
    }

    private void EnsurePhaseTransitionAllowed()
    {
        if (Status != GameStatus.InProgress && !_isInitializing)
            throw new InvalidOperationException("Phases can only be changed during game initialisation or while the game is in progress.");
    }

    #endregion

    #region Game State Management

    protected bool RegisterGameObject(GameObject gameObject) => State.AddGameObject(gameObject);

    protected bool RegisterGameArea(GameArea gameArea) => State.AddGameArea(gameArea);

    protected bool RegisterPlayer(Player player) => State.AddPlayer(player);

    protected bool MoveGameObject(GameObjectId objectId, GameAreaId targetAreaId, PositionId? targetPositionId = null)
        => State.MoveObject(objectId, targetAreaId, targetPositionId);

    protected bool RemoveGameObject(GameObjectId objectId) => State.RemoveGameObject(objectId);

    #endregion
}
