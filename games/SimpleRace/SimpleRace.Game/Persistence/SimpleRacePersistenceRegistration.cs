using System;
using TableTop.Persistence.Serialization;
using SimpleRace.Actions;
using SimpleRace.Snapshots;

namespace SimpleRace.Persistence;

public static class SimpleRacePersistenceRegistration
{
    public static void Register(GameDataTypeRegistry registry)
    {
        if (registry is null)
            throw new ArgumentNullException(nameof(registry));

        registry.RegisterSnapshotData<SimpleRaceSnapshotData>(
            "simplerace.snapshot");

        registry.RegisterActionData<RollDiceActionData>(
            RollDiceActionData.Type);

        registry.RegisterActionData<DiceRolledActionData>(
            DiceRolledActionData.Type);
    }
}