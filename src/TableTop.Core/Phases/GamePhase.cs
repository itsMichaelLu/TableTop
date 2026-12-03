using System;
using TableTop.Core.Snapshots;


namespace TableTop.Core.Phases;

public abstract class GamePhase
{
    protected virtual object? CaptureTransactionState() => null;

    protected virtual void RestoreTransactionState(object? state) { }

    public GamePhase? Parent { get; internal set; }

    protected virtual void OnEnter() { }

    protected virtual void OnSuspend() { }

    protected virtual void OnResume() { }

    protected virtual void OnExit() { }

    internal void Enter() => OnEnter();

    internal void Suspend() => OnSuspend();

    internal void Resume() => OnResume();

    internal void Exit() => OnExit();

    internal object? CaptureState() => CaptureTransactionState();

    internal void RestoreState(object? state) => RestoreTransactionState(state);

    public virtual GamePhaseSnapshotData CaptureSnapshotData()
    {
        throw new NotSupportedException($"Phase '{GetType().Name}' does not support snapshots.");
    }
}
