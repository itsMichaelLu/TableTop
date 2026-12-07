using System;
using System.Collections.Generic;
using TableTop.Core.Identifiers;
using TableTop.Core.Snapshots;

namespace TicTacToe.Snapshots;

public sealed record TicTacToeSnapshotData : GameSnapshotData
{
    private readonly IReadOnlyList<TicTacToeMarkSnapshot> _marks;

    public GameAreaId BoardId { get; }

    public PlayerId PlayerOneId { get; }

    public PlayerId PlayerTwoId { get; }

    public PlayerId? WinnerPlayerId { get; }

    public bool IsDraw { get; }

    public IReadOnlyList<TicTacToeMarkSnapshot> Marks => _marks;

    public TicTacToeSnapshotData(
        GameAreaId boardId,
        PlayerId playerOneId,
        PlayerId playerTwoId,
        PlayerId? winnerPlayerId,
        bool isDraw,
        IReadOnlyList<TicTacToeMarkSnapshot> marks)
    {
        if (marks is null)
            throw new ArgumentNullException(nameof(marks));

        BoardId = boardId;
        PlayerOneId = playerOneId;
        PlayerTwoId = playerTwoId;
        WinnerPlayerId = winnerPlayerId;
        IsDraw = isDraw;

        var markCopy = new List<TicTacToeMarkSnapshot>(marks);

        _marks = Array.AsReadOnly(markCopy.ToArray());
    }
}
