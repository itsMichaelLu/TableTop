using System;
using TableTop.Persistence.Serialization;
using TicTacToe.Actions;
using TicTacToe.Snapshots;

namespace TicTacToe.Persistence;

public static class TicTacToePersistenceRegistration
{
    public static void Register(GameDataTypeRegistry registry)
    {
        if (registry is null)
        throw new ArgumentNullException(nameof(registry));

        registry.RegisterSnapshotData<TicTacToeSnapshotData>(
            "tictactoe.snapshot");

        registry.RegisterActionData<PlaceMarkActionData>(
            "tictactoe.place-mark");
    }
}
