namespace TableTop.Core.Snapshots;

/// <summary>
/// Base type for game-specific snapshot data.
///
/// Derived types should contain only immutable, serialisable data.
/// </summary>
public abstract record GameSnapshotData;
