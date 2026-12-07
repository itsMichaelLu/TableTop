using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using TableTop.Core.Actions;
using TableTop.Core.Turns;
using TableTop.Core.Identifiers;

namespace TableTop.Core.Snapshots;

public sealed class GameSnapshot
{
    public const int CurrentFormatVersion = 1;

    private readonly ReadOnlyCollection<GameActionHistoryEntry> _actionHistory;
    private readonly ReadOnlyCollection<GamePhaseSnapshotData> _phases;

    public int FormatVersion { get; }

    public string GameTypeId { get; }

    public int GameVersion { get; }

    public GameStatus Status { get; }

    public long Revision { get; }

    public TurnManagerSnapshot Turns { get; }

    public GameIdFactorySnapshot IdFactory { get; }

    public IReadOnlyList<GameActionHistoryEntry> ActionHistory => _actionHistory;

    public IReadOnlyList<GamePhaseSnapshotData> Phases => _phases;

    public GameSnapshotData GameData { get; }


    [JsonConstructor]
    public GameSnapshot(
        string gameTypeId,
        int gameVersion,
        GameStatus status,
        long revision,
        TurnManagerSnapshot turns,
        GameIdFactorySnapshot idFactory,
        IReadOnlyList<GameActionHistoryEntry> actionHistory,
        IReadOnlyList<GamePhaseSnapshotData> phases,
        GameSnapshotData gameData,
        int formatVersion = CurrentFormatVersion)
        : this(
            gameTypeId,
            gameVersion,
            status,
            revision,
            turns,
            idFactory,
            (IEnumerable<GameActionHistoryEntry>)actionHistory,
            (IEnumerable<GamePhaseSnapshotData>)phases,
            gameData,
            formatVersion)
    {
    }


    public GameSnapshot(
        string gameTypeId,
        int gameVersion,
        GameStatus status,
        long revision,
        TurnManagerSnapshot turns,
        GameIdFactorySnapshot idFactory,
        IEnumerable<GameActionHistoryEntry> actionHistory,
        IEnumerable<GamePhaseSnapshotData> phases,
        GameSnapshotData gameData,
        int formatVersion = CurrentFormatVersion)
    {
        if (string.IsNullOrWhiteSpace(gameTypeId))
            throw new ArgumentException("A game type identifier is required.", nameof(gameTypeId));

        if (gameVersion < 1)
            throw new ArgumentOutOfRangeException(nameof(gameVersion));

        if (formatVersion < 1)
            throw new ArgumentOutOfRangeException(nameof(formatVersion));

        if (revision < 0)
            throw new ArgumentOutOfRangeException(nameof(revision));

        if (actionHistory is null)
            throw new ArgumentNullException(nameof(actionHistory));

        if (phases is null)
            throw new ArgumentNullException(nameof(phases));

        GameData = gameData ?? throw new ArgumentNullException(nameof(gameData));

        FormatVersion = formatVersion;
        GameTypeId = gameTypeId;
        GameVersion = gameVersion;
        Status = status;
        Revision = revision;
        Turns = turns;
        IdFactory = idFactory;

        var historyCopy = new List<GameActionHistoryEntry>(actionHistory);
        var phaseCopy = new List<GamePhaseSnapshotData>(phases);

        if (historyCopy.Exists(x => x is null || x.ActionData is null))
            throw new ArgumentException("Action history contains an invalid entry.", nameof(actionHistory));

        if (phaseCopy.Exists(x => x is null))
            throw new ArgumentException("Phase data contains a null entry.", nameof(phases));

        _actionHistory = historyCopy.AsReadOnly();
        _phases = phaseCopy.AsReadOnly();
    }
}
