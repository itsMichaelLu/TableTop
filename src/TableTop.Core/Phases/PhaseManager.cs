using System;
using System.Collections.Generic;
using TableTop.Core.Snapshots;

namespace TableTop.Core.Phases;

internal sealed class PhaseManager
{
    private readonly List<GamePhase> _phaseStack = [];

    public GamePhase? CurrentPhase =>
        _phaseStack.Count == 0
            ? null
            : _phaseStack[_phaseStack.Count - 1];

    public int Depth => _phaseStack.Count;

    #region Phase Lifecycle

    public void Start(GamePhase phase)
    {
        ValidatePhase(phase);

        if (_phaseStack.Count != 0)
            throw new InvalidOperationException("A phase is already active.");

        AddPhase(phase, null);
    }

    public void Push(GamePhase phase)
    {
        ValidatePhase(phase);

        var currentPhase = CurrentPhase;

        if (currentPhase is null)
            throw new InvalidOperationException("There is no active phase to suspend.");

        currentPhase.Suspend();

        AddPhase(phase, currentPhase, currentPhase);
    }

    public void Complete()
    {
        var currentPhase = CurrentPhase;

        if (currentPhase is null)
            throw new InvalidOperationException("There is no active phase to complete.");

        currentPhase.Exit();
        _phaseStack.RemoveAt(_phaseStack.Count - 1);

        currentPhase.Parent = null;

        CurrentPhase?.Resume();
    }

    public void EndAll()
    {
        while (CurrentPhase is not null)
        {
            var currentPhase = CurrentPhase;

            currentPhase.Exit();
            _phaseStack.RemoveAt(_phaseStack.Count - 1);

            currentPhase.Parent = null;
        }
    }

    private void ValidatePhase(GamePhase phase)
    {
        if (phase is null)
            throw new ArgumentNullException(nameof(phase));

        foreach (var activePhase in _phaseStack)
        {
            if (ReferenceEquals(activePhase, phase))
                throw new InvalidOperationException("The phase is already active.");
        }

        if (phase.Parent is not null)
            throw new InvalidOperationException("The phase already belongs to another phase.");
    }

    private void AddPhase(GamePhase phase, GamePhase? parent, GamePhase? suspendedParent = null)
    {
        phase.Parent = parent;
        _phaseStack.Add(phase);

        try
        {
            phase.Enter();
        }
        catch
        {
            _phaseStack.RemoveAt(_phaseStack.Count - 1);
            phase.Parent = null;

            suspendedParent?.Resume();

            throw;
        }
    }

    #endregion

    #region Transaction State

    internal PhaseManagerState CaptureState()
    {
        var phases = _phaseStack.ToArray();
        var phaseStates = new object?[phases.Length];

        for (var i = 0; i < phases.Length; i++)
            phaseStates[i] = phases[i].CaptureState();

        return new PhaseManagerState(phases, phaseStates);
    }

    internal void RestoreState(PhaseManagerState state)
    {
        if (state is null)
            throw new ArgumentNullException(nameof(state));

        foreach (var phase in _phaseStack)
            phase.Parent = null;

        _phaseStack.Clear();

        for (var i = 0; i < state.Phases.Length; i++)
        {
            var phase = state.Phases[i];

            phase.RestoreState(state.PhaseStates[i]);

            phase.Parent = i == 0
                ? null
                : state.Phases[i - 1];

            _phaseStack.Add(phase);
        }
    }

    #endregion

    #region Snapshots

    internal IReadOnlyList<GamePhaseSnapshotData> CaptureSnapshotData()
    {
        var snapshots = new List<GamePhaseSnapshotData>(_phaseStack.Count);

        foreach (var phase in _phaseStack)
            snapshots.Add(phase.CaptureSnapshotData());

        return snapshots.AsReadOnly();
    }

    internal void RestoreSnapshot(IReadOnlyList<GamePhase> phases)
    {
        if (phases is null)
            throw new ArgumentNullException(nameof(phases));

        var restoredPhases = new List<GamePhase>(phases.Count);

        foreach (var phase in phases)
        {
            if (phase is null)
                throw new ArgumentException("A restored phase cannot be null.", nameof(phases));

            if (restoredPhases.Contains(phase))
                throw new ArgumentException("A phase cannot appear more than once.", nameof(phases));

            if (phase.Parent is not null)
                throw new InvalidOperationException("A restored phase already belongs to another phase.");

            restoredPhases.Add(phase);
        }

        foreach (var phase in _phaseStack)
            phase.Parent = null;

        _phaseStack.Clear();

        for (var i = 0; i < restoredPhases.Count; i++)
        {
            var phase = restoredPhases[i];

            phase.Parent = i == 0
                ? null
                : restoredPhases[i - 1];

            _phaseStack.Add(phase);
        }
    }

    #endregion

}
