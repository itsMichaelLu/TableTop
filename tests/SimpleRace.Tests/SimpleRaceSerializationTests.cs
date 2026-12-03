using System.Text.Json;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
using TableTop.Core.Randomness;
using TableTop.Persistence.Serialization;
using SimpleRace.Actions;
using SimpleRace.Persistence;
using SimpleRace.Snapshots;
using TableTop.Core.Snapshots;

namespace SimpleRace.Tests;

public sealed class SimpleRaceSerializationTests
{
    private static JsonSerializerOptions CreateOptions()
    {
        var registry = new GameDataTypeRegistry();

        SimpleRacePersistenceRegistration.Register(registry);

        return GameDataJsonOptions.Configure(registry);
    }

    [Fact]
    public void RollDiceActionData_RoundTrip()
    {
        var options = CreateOptions();

        GameActionData original =
            new RollDiceActionData(new PlayerId(1));

        var json = JsonSerializer.Serialize(
            original,
            options);

        var restored =
            JsonSerializer.Deserialize<GameActionData>(
                json,
                options);

        Assert.Equal(original, restored);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    public void DiceRolledActionData_RoundTrip(
        int diceResult)
    {
        var options = CreateOptions();

        GameActionData original =
            new DiceRolledActionData(
                new PlayerId(1),
                diceResult);

        var json = JsonSerializer.Serialize(
            original,
            options);

        var restored =
            JsonSerializer.Deserialize<GameActionData>(
                json,
                options);

        Assert.Equal(original, restored);
    }

    [Fact]
    public void Snapshot_EightPlayerGame_RoundTrip()
    {
        var options = CreateOptions();

        var original = new SimpleRaceGameController(
            new SimpleRaceConfiguration(8),
            new SystemRandomSource(12345));

        original.Start();

        for (var i = 0; i < 16; i++)
        {
            var playerId =
                original.Turns.CurrentPlayerId!.Value;

            var result = original.TryExecuteAction(
                new RollDiceAction(playerId));

            Assert.True(result.IsSuccess);
        }

        var snapshot = original.CaptureSnapshot();

        var json = JsonSerializer.Serialize(
            snapshot,
            options);

        var deserialized =
            JsonSerializer.Deserialize<GameSnapshot>(
                json,
                options);

        Assert.NotNull(deserialized);

        var restored = new SimpleRaceGameController();

        restored.RestoreSnapshot(deserialized!);

        Assert.Equal(8, restored.Configuration.PlayerCount);

        Assert.Equal(
            original.Revision,
            restored.Revision);

        Assert.Equal(
            original.Status,
            restored.Status);

        Assert.Equal(
            original.LastDiceResult,
            restored.LastDiceResult);

        Assert.Equal(
            original.Turns.CurrentPlayerId,
            restored.Turns.CurrentPlayerId);

        Assert.Equal(
            original.PlayerOrder.ToArray(),
            restored.PlayerOrder.ToArray());

        Assert.Equal(
            original.ActionHistory.ToArray(),
            restored.ActionHistory.ToArray());

        foreach (var playerId in original.PlayerOrder)
        {
            Assert.Equal(
                original.GetPiecePosition(playerId),
                restored.GetPiecePosition(playerId));
        }

        Assert.All(
            restored.ActionHistory,
            entry => Assert.IsType<DiceRolledActionData>(
                entry.ActionData));
    }
}