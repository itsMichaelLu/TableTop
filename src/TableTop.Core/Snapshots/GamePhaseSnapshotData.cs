using System;

namespace TableTop.Core.Snapshots;

public abstract record GamePhaseSnapshotData
{
    public string PhaseType { get; }

    public int Version { get; }

    protected GamePhaseSnapshotData(string phaseType, int version)
    {
        if (string.IsNullOrWhiteSpace(phaseType))
            throw new ArgumentException("A phase type is required.", nameof(phaseType));

        if (version < 1)
            throw new ArgumentOutOfRangeException(nameof(version));

        PhaseType = phaseType;
        Version = version;
    }
}
