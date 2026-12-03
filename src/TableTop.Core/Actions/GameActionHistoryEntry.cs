namespace TableTop.Core.Actions;

/// <summary>
/// A successfully committed root action in a game's history.
///
/// Generated actions are part of the root action's transaction
/// and are reproduced when that root action is replayed.
/// </summary>
public sealed record GameActionHistoryEntry(long Revision, GameActionData ActionData);
