using System;
using System.Collections.Generic;
using TableTop.Core.Identifiers;
using TableTop.Core.Snapshots;

namespace ChineseCheckers.Snapshots;

public sealed record ChineseCheckersSnapshotData : GameSnapshotData
{
    public ChineseCheckersConfiguration Configuration { get; }

    public GameAreaId BoardId { get; }

    public IReadOnlyList<PlayerId> PlayerOrder { get; }

    public IReadOnlyList<ChineseCheckersPieceSnapshot> Pieces { get; }

    public PlayerId? WinnerPlayerId { get; }

    public ChineseCheckersSnapshotData(
        ChineseCheckersConfiguration configuration,
        GameAreaId boardId,
        IReadOnlyList<PlayerId> playerOrder,
        IReadOnlyList<ChineseCheckersPieceSnapshot> pieces,
        PlayerId? winnerPlayerId)
    {
        Configuration = configuration
            ?? throw new ArgumentNullException(nameof(configuration));

        if (playerOrder is null)
            throw new ArgumentNullException(nameof(playerOrder));

        if (pieces is null)
            throw new ArgumentNullException(nameof(pieces));

        BoardId = boardId;

        PlayerOrder = new List<PlayerId>(playerOrder).AsReadOnly();
        Pieces = new List<ChineseCheckersPieceSnapshot>(pieces).AsReadOnly();

        WinnerPlayerId = winnerPlayerId;
    }
}
