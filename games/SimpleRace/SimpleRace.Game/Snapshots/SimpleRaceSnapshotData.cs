using System;
using System.Collections.Generic;
using TableTop.Core.Identifiers;
using TableTop.Core.Snapshots;

namespace SimpleRace.Snapshots;

public sealed record SimpleRaceSnapshotData
    : GameSnapshotData
{
    public SimpleRaceConfiguration Configuration { get; }

    public GameAreaId BoardId { get; }

    public IReadOnlyList<PlayerId> PlayerOrder { get; }

    public IReadOnlyList<RacePieceSnapshot> Pieces { get; }

    public PlayerId? WinnerPlayerId { get; }

    public int? LastDiceResult { get; }

    public SimpleRaceSnapshotData(
        SimpleRaceConfiguration configuration,
        GameAreaId boardId,
        IReadOnlyList<PlayerId> playerOrder,
        IReadOnlyList<RacePieceSnapshot> pieces,
        PlayerId? winnerPlayerId,
        int? lastDiceResult)
    {
        Configuration = configuration
            ?? throw new ArgumentNullException(
                nameof(configuration));

        if (playerOrder is null)
            throw new ArgumentNullException(
                nameof(playerOrder));

        if (pieces is null)
            throw new ArgumentNullException(
                nameof(pieces));

        BoardId = boardId;

        PlayerOrder = Array.AsReadOnly(
            new List<PlayerId>(playerOrder).ToArray());

        Pieces = Array.AsReadOnly(
            new List<RacePieceSnapshot>(pieces).ToArray());

        WinnerPlayerId = winnerPlayerId;
        LastDiceResult = lastDiceResult;
    }
}