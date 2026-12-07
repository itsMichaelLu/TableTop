namespace TableTop.Core.Phases;

internal sealed class PhaseManagerState
{
    internal GamePhase[] Phases { get; }

    internal object?[] PhaseStates { get; }

    internal PhaseManagerState(GamePhase[] phases, object?[] phaseStates)
    {
        Phases = phases;
        PhaseStates = phaseStates;
    }
}
