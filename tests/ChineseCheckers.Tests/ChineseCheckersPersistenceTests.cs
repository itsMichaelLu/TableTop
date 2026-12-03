using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using ChineseCheckers.Actions;
using ChineseCheckers.Persistence;
using ChineseCheckers.Snapshots;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Geometry;
using TableTop.Core.Identifiers;
using TableTop.Core.Snapshots;
using TableTop.Persistence;
using TableTop.Persistence.Serialization;
using Xunit;

namespace ChineseCheckers.Tests;

public sealed class ChineseCheckersPersistenceTests
{
    #region Helpers

    private static ChineseCheckersGameController CreateGame(
        int playerCount = 2,
        int armDepth = 4)
    {
        var game = new ChineseCheckersGameController(
            new ChineseCheckersConfiguration(playerCount, armDepth));

        game.Start();

        return game;
    }

    private static ChineseCheckersGameController CreateFinishedGame()
    {
        var original = CreateGame(
            playerCount: 2,
            armDepth: 1);

        var snapshot = original.CaptureSnapshot();

        var data = Assert.IsType<ChineseCheckersSnapshotData>(
            snapshot.GameData);

        var playerId = original.PlayerOrder[0];
        var opponentId = original.PlayerOrder[1];

        var pieces = data.Pieces
            .Select(piece =>
            {
                if (piece.OwnerPlayerId == playerId)
                {
                    return piece with
                    {
                        PositionId = original.Geometry.GetPositionId(
                            new HexCoordinate(-1, 1))
                    };
                }

                if (piece.OwnerPlayerId == opponentId)
                {
                    return piece with
                    {
                        PositionId = original.Geometry.GetPositionId(
                            HexCoordinate.Origin)
                    };
                }

                return piece;
            })
            .ToArray();

        var arrangedData = new ChineseCheckersSnapshotData(
            data.Configuration,
            data.BoardId,
            data.PlayerOrder,
            pieces,
            null);

        var arrangedSnapshot = new GameSnapshot(
            snapshot.GameTypeId,
            snapshot.GameVersion,
            snapshot.Status,
            snapshot.Revision,
            snapshot.Turns,
            snapshot.IdFactory,
            snapshot.ActionHistory,
            snapshot.Phases,
            arrangedData,
            snapshot.FormatVersion);

        var game = new ChineseCheckersGameController();

        game.RestoreSnapshot(arrangedSnapshot);

        var playerPiece = game.GetPieces(playerId)[0];

        var destination = game.GetDestinationPositions(playerId)[0];

        var result = game.TryExecuteAction(
            new MovePieceAction(
                playerId,
                playerPiece.Id,
                [destination]));

        Assert.True(result.IsSuccess, result.ErrorMessage);
        Assert.Equal(GameStatus.Finished, game.Status);

        return game;
    }

    private static GameDataTypeRegistry CreateRegistry()
    {
        var registry = new GameDataTypeRegistry();

        ChineseCheckersPersistenceRegistration.Register(registry);

        return registry;
    }

    private static GameSnapshotSerializer CreateSerializer()
    {
        return new GameSnapshotSerializer(
            CreateRegistry(),
            writeIndented: true);
    }

    private static async Task<GameSnapshot> RoundTripSnapshotAsync(
        GameSnapshot snapshot)
    {
        var serializer = CreateSerializer();

        using var stream = new MemoryStream();

        await serializer.SaveAsync(stream, snapshot);

        stream.Position = 0;

        return await serializer.LoadAsync(stream);
    }

    private static async Task<ChineseCheckersGameController> RoundTripGameAsync(
        ChineseCheckersGameController original)
    {
        var snapshot = await RoundTripSnapshotAsync(
            original.CaptureSnapshot());

        var restored = new ChineseCheckersGameController();

        restored.RestoreSnapshot(snapshot);

        return restored;
    }

    private static async Task<string> SerializeGameAsync(
        ChineseCheckersGameController game)
    {
        var serializer = CreateSerializer();

        using var stream = new MemoryStream();

        await serializer.SaveAsync(
            stream,
            game.CaptureSnapshot());

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void ExecuteLegalStep(
        ChineseCheckersGameController game)
    {
        var playerId = game.Turns.CurrentPlayerId!.Value;

        var piece = game.GetPieces(playerId)
            .First(candidate =>
                game.GetLegalMoveDestinations(candidate).Count > 0);

        var destination = game.GetLegalMoveDestinations(piece)[0];

        var result = game.TryExecuteAction(
            new MovePieceAction(
                playerId,
                piece.Id,
                [destination]));

        Assert.True(result.IsSuccess, result.ErrorMessage);
    }

    private static MovePieceAction ExecuteMultiJump(
        ChineseCheckersGameController game)
    {
        var playerId = game.Turns.CurrentPlayerId!.Value;

        var piece = game.GetPieces(playerId)
            .First(candidate =>
                game.GetLegalJumpDestinations(candidate).Count > 0);

        var original = game.GetPiecePosition(piece);
        var destination = game.GetLegalJumpDestinations(piece)[0];

        var action = new MovePieceAction(
            playerId,
            piece.Id,
            [destination, original, destination]);

        var result = game.TryExecuteAction(action);

        Assert.True(result.IsSuccess, result.ErrorMessage);

        return action;
    }

    private static void AssertEquivalentGames(
        ChineseCheckersGameController expected,
        ChineseCheckersGameController actual)
    {
        Assert.Equal(expected.Configuration, actual.Configuration);
        Assert.Equal(expected.Status, actual.Status);
        Assert.Equal(expected.Revision, actual.Revision);
        Assert.Equal(expected.WinnerPlayerId, actual.WinnerPlayerId);

        Assert.Equal(expected.Board.Id, actual.Board.Id);

        Assert.Equal(
            expected.Board.PositionCount,
            actual.Board.PositionCount);

        Assert.Equal(
            expected.PlayerOrder.ToArray(),
            actual.PlayerOrder.ToArray());

        Assert.Equal(
            expected.Turns.CaptureSnapshot(),
            actual.Turns.CaptureSnapshot());

        Assert.Equal(
            expected.State.Ids.CaptureSnapshot(),
            actual.State.Ids.CaptureSnapshot());

        Assert.Equal(
            expected.ActionHistory.ToArray(),
            actual.ActionHistory.ToArray());

        foreach (var playerId in expected.PlayerOrder)
        {
            Assert.Equal(
                expected.GetStartingRegion(playerId),
                actual.GetStartingRegion(playerId));

            Assert.Equal(
                expected.GetDestinationRegion(playerId),
                actual.GetDestinationRegion(playerId));

            Assert.Equal(
                expected.GetCompletedPieceCount(playerId),
                actual.GetCompletedPieceCount(playerId));

            var expectedPieces = expected.GetPieces(playerId);
            var actualPieces = actual.GetPieces(playerId);

            Assert.Equal(expectedPieces.Count, actualPieces.Count);

            foreach (var expectedPiece in expectedPieces)
            {
                var actualPiece = actual.GetPiece(expectedPiece.Id);

                Assert.Equal(
                    expectedPiece.OwnerPlayerId,
                    actualPiece.OwnerPlayerId);

                Assert.Equal(
                    expected.GetPiecePosition(expectedPiece),
                    actual.GetPiecePosition(actualPiece));

                Assert.NotSame(expectedPiece, actualPiece);
            }
        }

        for (var i = 0; i < expected.Board.PositionCount; i++)
        {
            var positionId = new PositionId(i);

            Assert.Equal(
                expected.Geometry.GetCoordinate(positionId),
                actual.Geometry.GetCoordinate(positionId));

            Assert.Equal(
                expected.Board.GetPosition(positionId).Objects.ToArray(),
                actual.Board.GetPosition(positionId).Objects.ToArray());
        }
    }

    #endregion

    #region Registration

    [Fact]
    public void Register_RegistersSnapshotData()
    {
        var registry = CreateRegistry();

        Assert.True(
            registry.TryGetSnapshotDataType(
                "chinesecheckers.snapshot",
                out var type));

        Assert.Equal(
            typeof(ChineseCheckersSnapshotData),
            type);
    }

    [Fact]
    public void Register_RegistersMovePieceActionData()
    {
        var registry = CreateRegistry();

        Assert.True(
            registry.TryGetActionDataType(
                MovePieceActionData.Type,
                out var type));

        Assert.Equal(
            typeof(MovePieceActionData),
            type);
    }

    [Fact]
    public void Register_RegistersPassTurnActionData()
    {
        var registry = CreateRegistry();

        Assert.True(
            registry.TryGetActionDataType(
                PassTurnActionData.Type,
                out var type));

        Assert.Equal(
            typeof(PassTurnActionData),
            type);
    }

    [Fact]
    public void Register_NullRegistry_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => ChineseCheckersPersistenceRegistration.Register(null!));
    }

    [Fact]
    public void Register_DuplicateRegistration_Throws()
    {
        var registry = CreateRegistry();

        Assert.Throws<InvalidOperationException>(
            () => ChineseCheckersPersistenceRegistration.Register(registry));
    }

    #endregion

    #region Action Serialization

    [Fact]
    public void MovePieceActionData_JsonRoundTrip_PreservesData()
    {
        var options = GameDataJsonOptions.Configure(
            CreateRegistry());

        GameActionData original = new MovePieceActionData(
            new PlayerId(1),
            new GameObjectId(2),
            [
                new PositionId(3),
                new PositionId(5),
                new PositionId(3),
                new PositionId(7)
            ]);

        var json = JsonSerializer.Serialize(
            original,
            options);

        var deserialized = JsonSerializer.Deserialize<GameActionData>(
            json,
            options);

        var restored = Assert.IsType<MovePieceActionData>(
            deserialized);

        Assert.Equal(original, restored);
        Assert.Equal(original.GetHashCode(), restored.GetHashCode());

        Assert.Equal(MovePieceActionData.Type, restored.ActionType);
        Assert.Equal(1, restored.Version);
        Assert.Equal(new PlayerId(1), restored.ActorPlayerId);
        Assert.Equal(new GameObjectId(2), restored.PieceId);

        Assert.Equal(
            new[]
            {
                new PositionId(3),
                new PositionId(5),
                new PositionId(3),
                new PositionId(7)
            },
            restored.Path.ToArray());
    }

    [Fact]
    public void PassTurnActionData_JsonRoundTrip_PreservesData()
    {
        var options = GameDataJsonOptions.Configure(
            CreateRegistry());

        GameActionData original = new PassTurnActionData(
            new PlayerId(1));

        var json = JsonSerializer.Serialize(
            original,
            options);

        var deserialized = JsonSerializer.Deserialize<GameActionData>(
            json,
            options);

        var restored = Assert.IsType<PassTurnActionData>(
            deserialized);

        Assert.Equal(original, restored);
        Assert.Equal(PassTurnActionData.Type, restored.ActionType);
        Assert.Equal(new PlayerId(1), restored.ActorPlayerId);
    }

    [Fact]
    public void MovePieceAction_MatchesDeserializedActionData()
    {
        var options = GameDataJsonOptions.Configure(
            CreateRegistry());

        var action = new MovePieceAction(
            new PlayerId(1),
            new GameObjectId(2),
            [
                new PositionId(3),
                new PositionId(5),
                new PositionId(7)
            ]);

        var json = JsonSerializer.Serialize<GameActionData>(
            action.ToData(),
            options);

        var restored = JsonSerializer.Deserialize<GameActionData>(
            json,
            options);

        Assert.NotNull(restored);

        Assert.True(
            action.MatchesResolvedData(restored));
    }

    [Fact]
    public void MovePieceActionData_UsesRegisteredTypeIdentifier()
    {
        var options = GameDataJsonOptions.Configure(
            CreateRegistry());

        GameActionData data = new MovePieceActionData(
            new PlayerId(1),
            new GameObjectId(2),
            [new PositionId(3)]);

        var json = JsonSerializer.Serialize(
            data,
            options);

        using var document = JsonDocument.Parse(json);

        var root = document.RootElement;

        Assert.Equal(
            MovePieceActionData.Type,
            root.GetProperty("type").GetString());

        Assert.Equal(
            JsonValueKind.Object,
            root.GetProperty("data").ValueKind);
    }

    #endregion

    #region Save and Load

    [Theory]
    [InlineData(2, 1)]
    [InlineData(2, 4)]
    [InlineData(3, 4)]
    [InlineData(4, 3)]
    [InlineData(5, 4)]
    [InlineData(6, 4)]
    [InlineData(6, 8)]
    public async Task SaveAndLoad_InitialGame_RestoresEquivalentGame(
        int playerCount,
        int armDepth)
    {
        var original = CreateGame(playerCount, armDepth);

        var restored = await RoundTripGameAsync(original);

        AssertEquivalentGames(original, restored);
    }

    [Fact]
    public async Task SaveAndLoad_AfterMultipleTurns_RestoresEquivalentGame()
    {
        var original = CreateGame();

        for (var i = 0; i < 6; i++)
        {
            ExecuteLegalStep(original);
        }

        var restored = await RoundTripGameAsync(original);

        AssertEquivalentGames(original, restored);

        Assert.Equal(6L, restored.Revision);
        Assert.Equal(6, restored.ActionHistory.Count);
    }

    [Fact]
    public async Task SaveAndLoad_AfterMultiJump_PreservesCompletePath()
    {
        var original = CreateGame();

        ExecuteMultiJump(original);

        var restored = await RoundTripGameAsync(original);

        AssertEquivalentGames(original, restored);

        Assert.Single(restored.ActionHistory);
        Assert.Equal(1L, restored.Revision);
    }

    [Fact]
    public async Task SaveAndLoad_GameCanContinue()
    {
        var original = CreateGame();

        ExecuteMultiJump(original);
        ExecuteLegalStep(original);

        var restored = await RoundTripGameAsync(original);

        for (var i = 0; i < 4; i++)
        {
            ExecuteLegalStep(original);
            ExecuteLegalStep(restored);
        }

        AssertEquivalentGames(original, restored);
    }

    [Fact]
    public async Task SaveAndLoad_PausedGame_RemainsPaused()
    {
        var original = CreateGame();

        ExecuteLegalStep(original);

        original.Pause();

        var restored = await RoundTripGameAsync(original);

        AssertEquivalentGames(original, restored);
        Assert.Equal(GameStatus.Paused, restored.Status);

        restored.Resume();

        ExecuteLegalStep(restored);

        Assert.Equal(GameStatus.InProgress, restored.Status);
        Assert.Equal(2L, restored.Revision);
    }

    [Fact]
    public async Task SaveAndLoad_UnsubmittedPreview_IsNotPersisted()
    {
        var original = CreateGame();

        var playerId = original.Turns.CurrentPlayerId!.Value;

        var piece = original.GetPieces(playerId)
            .First(candidate =>
                original.GetLegalJumpDestinations(candidate).Count > 0);

        var preview = original.CreateMovePreview(piece);

        var destination = original.GetLegalJumpDestinations(piece)[0];

        Assert.True(preview.TryMove(destination));

        var restored = await RoundTripGameAsync(original);

        AssertEquivalentGames(original, restored);

        var restoredPiece = restored.GetPiece(piece.Id);

        Assert.Equal(
            preview.OriginalPositionId,
            restored.GetPiecePosition(restoredPiece));

        Assert.NotEqual(
            preview.CurrentPositionId,
            restored.GetPiecePosition(restoredPiece));

        Assert.Empty(restored.ActionHistory);
        Assert.Equal(0L, restored.Revision);
    }

    [Fact]
    public async Task SaveAndLoad_SerializedHistory_CanBeReplayed()
    {
        var original = CreateGame();

        ExecuteMultiJump(original);
        ExecuteLegalStep(original);
        ExecuteLegalStep(original);

        var snapshot = await RoundTripSnapshotAsync(
            original.CaptureSnapshot());

        var replayed = new ChineseCheckersGameController(
            original.Configuration);

        replayed.ReplayHistory(snapshot.ActionHistory);

        AssertEquivalentGames(original, replayed);
    }

    [Fact]
    public async Task SaveAndLoad_ProducesEquivalentSerializedState()
    {
        var original = CreateGame();

        ExecuteMultiJump(original);
        ExecuteLegalStep(original);

        var originalJson = await SerializeGameAsync(original);

        var restored = await RoundTripGameAsync(original);

        var restoredJson = await SerializeGameAsync(restored);

        Assert.Equal(originalJson, restoredJson);
    }

    #endregion

    #region Invalid Save Data

    [Fact]
    public async Task Load_UnregisteredSnapshotType_ThrowsJsonException()
    {
        var game = CreateGame();

        var json = await SerializeGameAsync(game);

        var invalidJson = json.Replace(
            "\"chinesecheckers.snapshot\"",
            "\"unknown.snapshot\"");

        Assert.NotEqual(json, invalidJson);

        using var stream = new MemoryStream(
            Encoding.UTF8.GetBytes(invalidJson));

        var serializer = CreateSerializer();

        await Assert.ThrowsAsync<JsonException>(
            () => serializer.LoadAsync(stream));
    }

    [Fact]
    public async Task Load_UnregisteredActionType_ThrowsJsonException()
    {
        var game = CreateGame();

        ExecuteLegalStep(game);

        var json = await SerializeGameAsync(game);

        var invalidJson = json.Replace(
            "\"chinesecheckers.move-piece\"",
            "\"unknown.action\"");

        Assert.NotEqual(json, invalidJson);

        using var stream = new MemoryStream(
            Encoding.UTF8.GetBytes(invalidJson));

        var serializer = CreateSerializer();

        await Assert.ThrowsAsync<JsonException>(
            () => serializer.LoadAsync(stream));
    }

    [Fact]
    public async Task Save_UnregisteredSnapshotType_ThrowsJsonException()
    {
        var game = CreateGame();

        var serializer = new GameSnapshotSerializer(
            new GameDataTypeRegistry());

        using var stream = new MemoryStream();

        await Assert.ThrowsAsync<JsonException>(
            () => serializer.SaveAsync(
                stream,
                game.CaptureSnapshot()));
    }

    [Fact]
    public async Task Load_MalformedJson_ThrowsJsonException()
    {
        var serializer = CreateSerializer();

        using var stream = new MemoryStream(
            Encoding.UTF8.GetBytes("{ invalid json"));

        await Assert.ThrowsAsync<JsonException>(
            () => serializer.LoadAsync(stream));
    }

    [Fact]
    public async Task Load_ExceedingMaximumSize_ThrowsJsonException()
    {
        var game = CreateGame();

        var json = await SerializeGameAsync(game);

        var bytes = Encoding.UTF8.GetBytes(json);

        var serializer = new GameSnapshotSerializer(
            CreateRegistry(),
            maximumLoadSizeBytes: bytes.Length - 1);

        using var stream = new MemoryStream(bytes);

        await Assert.ThrowsAsync<JsonException>(
            () => serializer.LoadAsync(stream));
    }

    [Fact]
    public async Task Load_UnsupportedFormatVersion_ThrowsJsonException()
    {
        var game = CreateGame();

        var json = await SerializeGameAsync(game);

        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!;

        node["FormatVersion"] =
            GameSnapshot.CurrentFormatVersion + 1;

        using var stream = new MemoryStream(
            Encoding.UTF8.GetBytes(node.ToJsonString()));

        var serializer = CreateSerializer();

        await Assert.ThrowsAsync<JsonException>(
            () => serializer.LoadAsync(stream));
    }

    #endregion

    #region Finished Game Persistence

    [Fact]
    public async Task SaveAndLoad_FinishedGame_PreservesWinner()
    {
        var original = CreateFinishedGame();

        var restored = await RoundTripGameAsync(original);

        AssertEquivalentGames(original, restored);

        Assert.Equal(GameStatus.Finished, restored.Status);
        Assert.NotNull(restored.WinnerPlayerId);
        Assert.Null(restored.Turns.CurrentPlayerId);

        Assert.True(
            restored.HasCompletedDestination(
                restored.WinnerPlayerId!.Value));
    }

    [Fact]
    public async Task SaveAndLoad_FinishedGame_RejectsFurtherActions()
    {
        var original = CreateFinishedGame();

        var restored = await RoundTripGameAsync(original);

        var playerId = restored.PlayerOrder[0];
        var piece = restored.GetPieces(playerId)[0];

        var revision = restored.Revision;

        var result = restored.TryExecuteAction(
            new MovePieceAction(
                playerId,
                piece.Id,
                [new PositionId(0)]));

        Assert.False(result.IsSuccess);
        Assert.Equal(revision, restored.Revision);
        Assert.Equal(GameStatus.Finished, restored.Status);
    }

    [Fact]
    public async Task SaveAndLoad_FinishedGame_CanRematch()
    {
        var original = CreateFinishedGame();

        var restored = await RoundTripGameAsync(original);

        restored.Rematch();

        Assert.Equal(GameStatus.InProgress, restored.Status);
        Assert.Null(restored.WinnerPlayerId);
        Assert.Equal(0L, restored.Revision);
        Assert.Empty(restored.ActionHistory);

        Assert.Equal(
            restored.PlayerOrder[0],
            restored.Turns.CurrentPlayerId);

        var expected = CreateGame(
            restored.Configuration.PlayerCount,
            restored.Configuration.ArmDepth);

        AssertEquivalentGames(expected, restored);
    }

    [Fact]
    public async Task SaveAndLoad_AfterRematch_RestoresFreshGame()
    {
        var original = CreateFinishedGame();

        original.Rematch();

        var restored = await RoundTripGameAsync(original);

        AssertEquivalentGames(original, restored);

        Assert.Equal(GameStatus.InProgress, restored.Status);
        Assert.Equal(0L, restored.Revision);
        Assert.Null(restored.WinnerPlayerId);
        Assert.Empty(restored.ActionHistory);
    }

    #endregion

}
