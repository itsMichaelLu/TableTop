using System;
using ChineseCheckers.Actions;
using ChineseCheckers.Snapshots;
using TableTop.Persistence.Serialization;

namespace ChineseCheckers.Persistence;

public static class ChineseCheckersPersistenceRegistration
{
    public static void Register(GameDataTypeRegistry registry)
    {
        if (registry is null)
            throw new ArgumentNullException(nameof(registry));

        registry.RegisterSnapshotData<ChineseCheckersSnapshotData>(
            "chinesecheckers.snapshot");

        registry.RegisterActionData<MovePieceActionData>(
            MovePieceActionData.Type);

        registry.RegisterActionData<PassTurnActionData>(
            PassTurnActionData.Type);
    }
}
