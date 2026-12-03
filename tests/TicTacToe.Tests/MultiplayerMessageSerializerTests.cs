using System;
using System.Text;
using System.Text.Json;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
using TableTop.Core.Snapshots;
using TableTop.Multiplayer.Actions;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Sessions;
using TableTop.Multiplayer.Synchronization;
using TableTop.Networking.Messages;
using TableTop.Networking.Protocol;
using TableTop.Networking.Serialization;
using TableTop.Persistence.Serialization;
using TicTacToe.Actions;
using TicTacToe.Persistence;
using Xunit;

namespace TicTacToe.Tests;

public sealed class MultiplayerMessageSerializerTests
{
    private static MultiplayerMessageSerializer
        CreateSerializer(
            int maximumMessageSizeBytes =
                MultiplayerProtocol.DefaultMaximumMessageSizeBytes)
    {
        var gameRegistry = new GameDataTypeRegistry();

        TicTacToePersistenceRegistration.Register(
            gameRegistry);

        return new MultiplayerMessageSerializer(
            MultiplayerMessageRegistration.CreateRegistry(),
            gameRegistry,
            maximumMessageSizeBytes);
    }

    private static ActionRequest CreateActionRequest()
    {
        var action = new PlaceMarkAction(
            new PlayerId(0),
            new PositionId(4));

        return new ActionRequest(
            Guid.NewGuid(),
            Guid.NewGuid(),
            ActionRequestId.New(),
            0,
            action.ToData(),
            0);
    }

    private static GameSnapshot CreateSnapshot()
    {
        var controller = new TicTacToeGameController();

        controller.Start();

        var result = controller.TryExecuteAction(
            new PlaceMarkAction(
                controller.PlayerOneId,
                new PositionId(4)));

        Assert.True(result.IsSuccess);

        return controller.CaptureSnapshot();
    }

    [Fact]
    public void Serialize_JoinRequest_RoundTrip()
    {
        var serializer = CreateSerializer();

        var original = new JoinRequest("Guest");

        var bytes = serializer.Serialize(original);

        var restored =
            serializer.Deserialize<JoinRequest>(bytes);

        Assert.Equal(original, restored);
    }

    [Fact]
    public void Serialize_ActionRequest_RoundTrip()
    {
        var serializer = CreateSerializer();

        var original = CreateActionRequest();

        var bytes = serializer.Serialize(original);

        var restored =
            serializer.Deserialize<ActionRequest>(bytes);

        Assert.Equal(
            original.SessionId,
            restored.SessionId);

        Assert.Equal(
            original.RoundId,
            restored.RoundId);

        Assert.Equal(
            original.RequestId,
            restored.RequestId);

        Assert.Equal(
            original.ExpectedRevision,
            restored.ExpectedRevision);

        Assert.Equal(
            original.ExpectedLifecycleVersion,
            restored.ExpectedLifecycleVersion);

        Assert.Equal(
            original.ActionData,
            restored.ActionData);

        Assert.IsType<PlaceMarkActionData>(
            restored.ActionData);
    }

    [Fact]
    public void Serialize_ActionRequest_UsesStableTypeIds()
    {
        var serializer = CreateSerializer();

        var bytes = serializer.Serialize(
            CreateActionRequest());

        var json = Encoding.UTF8.GetString(bytes);

        Assert.Contains(
            "game.action.request",
            json);

        Assert.Contains(
            "tictactoe.place-mark",
            json);

        Assert.DoesNotContain(
            typeof(PlaceMarkActionData).FullName!,
            json);
    }

    [Fact]
    public void Serialize_AcceptedActionResponse_RoundTrip()
    {
        var serializer = CreateSerializer();

        var request = CreateActionRequest();

        var entry = new GameActionHistoryEntry(
            1,
            request.ActionData);

        var original = new ActionResponse(
            request.SessionId,
            request.RoundId,
            request.RequestId,
            ActionSubmissionResult.Accepted(entry));

        var restored =
            serializer.Deserialize<ActionResponse>(
                serializer.Serialize(original));

        Assert.Equal(original, restored);

        Assert.True(restored.Result.IsAccepted);

        Assert.NotNull(
            restored.Result.CommittedEntry);
    }

    [Fact]
    public void Serialize_RejectedActionResponse_RoundTrip()
    {
        var serializer = CreateSerializer();

        var request = CreateActionRequest();

        var original = new ActionResponse(
            request.SessionId,
            request.RoundId,
            request.RequestId,
            ActionSubmissionResult.Rejected(
                0,
                "Invalid action."));

        var restored =
            serializer.Deserialize<ActionResponse>(
                serializer.Serialize(original));

        Assert.Equal(original, restored);

        Assert.False(restored.Result.IsAccepted);

        Assert.Null(restored.Result.CommittedEntry);
    }

    [Fact]
    public void Serialize_DuplicateResponse_RoundTrip()
    {
        var serializer = CreateSerializer();

        var request = CreateActionRequest();

        var entry = new GameActionHistoryEntry(
            1,
            request.ActionData);

        var original = new ActionResponse(
            request.SessionId,
            request.RoundId,
            request.RequestId,
            ActionSubmissionResult
                .Accepted(entry)
                .AsDuplicate());

        var restored =
            serializer.Deserialize<ActionResponse>(
                serializer.Serialize(original));

        Assert.True(restored.Result.WasDuplicate);
        Assert.True(restored.Result.IsAccepted);

        Assert.Equal(original, restored);
    }

    [Fact]
    public void Serialize_CommittedAction_RoundTrip()
    {
        var serializer = CreateSerializer();

        var request = CreateActionRequest();

        var original = new CommittedAction(
            request.SessionId,
            request.RoundId,
            LobbyPlayerId.New(),
            request.RequestId,
            new GameActionHistoryEntry(
                1,
                request.ActionData));

        var restored =
            serializer.Deserialize<CommittedAction>(
                serializer.Serialize(original));

        Assert.Equal(original, restored);
    }

    [Fact]
    public void Serialize_HistoryResponse_RoundTrip()
    {
        var serializer = CreateSerializer();

        var request = CreateActionRequest();

        var committed = new CommittedAction(
            request.SessionId,
            request.RoundId,
            LobbyPlayerId.New(),
            request.RequestId,
            new GameActionHistoryEntry(
                1,
                request.ActionData));

        var original = new HistoryResponse(
            request.SessionId,
            request.RoundId,
            1,
            [committed],
            lifecycleVersion: 2);

        var restored =
            serializer.Deserialize<HistoryResponse>(
                serializer.Serialize(original));

        Assert.Equal(
            original.SessionId,
            restored.SessionId);

        Assert.Equal(
            original.RoundId,
            restored.RoundId);

        Assert.Equal(
            original.CurrentRevision,
            restored.CurrentRevision);

        Assert.Equal(
            original.LifecycleVersion,
            restored.LifecycleVersion);

        Assert.Equal(
            committed,
            Assert.Single(restored.Actions));
    }

    [Fact]
    public void Serialize_SnapshotResponse_RestoresGame()
    {
        var serializer = CreateSerializer();

        var original = new SnapshotResponse(
            Guid.NewGuid(),
            Guid.NewGuid(),
            CreateSnapshot(),
            2);

        var restored =
            serializer.Deserialize<SnapshotResponse>(
                serializer.Serialize(original));

        Assert.Equal(
            original.SessionId,
            restored.SessionId);

        Assert.Equal(
            original.RoundId,
            restored.RoundId);

        Assert.Equal(
            original.LifecycleVersion,
            restored.LifecycleVersion);

        var controller = new TicTacToeGameController();

        controller.RestoreSnapshot(
            restored.Snapshot);

        Assert.Equal(1L, controller.Revision);

        Assert.Equal(
            MarkSymbol.X,
            controller.GetMarkAt(
                new PositionId(4)));
    }

    [Fact]
    public void Serialize_LifecycleResult_RoundTrip()
    {
        var serializer = CreateSerializer();

        var state = new SessionLifecycleState(
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            GameStatus.InProgress,
            false,
            CreateSnapshot());

        var original =
            SessionLifecycleResult.Success(state);

        var restored =
            serializer.Deserialize<SessionLifecycleResult>(
                serializer.Serialize(original));

        Assert.True(restored.IsSuccess);

        Assert.NotNull(restored.State);

        Assert.Equal(
            state.SessionId,
            restored.State!.SessionId);

        Assert.Equal(
            state.LifecycleVersion,
            restored.State.LifecycleVersion);

        Assert.Equal(
            1L,
            restored.State.Snapshot!.Revision);
    }

    [Fact]
    public void Serialize_LifecycleFailure_RoundTrip()
    {
        var serializer = CreateSerializer();

        var original =
            SessionLifecycleResult.Failure(
                "Only the host can pause.");

        var restored =
            serializer.Deserialize<SessionLifecycleResult>(
                serializer.Serialize(original));

        Assert.False(restored.IsSuccess);

        Assert.Equal(
            original.ErrorMessage,
            restored.ErrorMessage);

        Assert.Null(restored.State);
    }

    [Fact]
    public void Serialize_UnregisteredType_Throws()
    {
        var serializer = CreateSerializer();

        Assert.Throws<InvalidOperationException>(
            () => serializer.Serialize(new object()));
    }

    [Fact]
    public void Deserialize_WrongExpectedType_Throws()
    {
        var serializer = CreateSerializer();

        var bytes = serializer.Serialize(
            new JoinRequest("Guest"));

        Assert.Throws<JsonException>(
            () => serializer.Deserialize<ActionRequest>(
                bytes));
    }

    [Fact]
    public void Deserialize_UnsupportedVersion_Throws()
    {
        var serializer = CreateSerializer();

        var json = """
        {
            "ProtocolVersion": 999,
            "MessageType": "connection.join.request",
            "Payload": {
                "DisplayName": "Guest"
            }
        }
        """;

        Assert.Throws<JsonException>(
            () => serializer.Deserialize(
                Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void Deserialize_UnknownMessageType_Throws()
    {
        var serializer = CreateSerializer();

        var json = """
        {
            "ProtocolVersion": 1,
            "MessageType": "unknown.message",
            "Payload": {}
        }
        """;

        Assert.Throws<JsonException>(
            () => serializer.Deserialize(
                Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void Deserialize_DuplicateMessageType_Throws()
    {
        var serializer = CreateSerializer();

        var json = """
        {
            "ProtocolVersion": 1,
            "MessageType": "connection.join.request",
            "MessageType": "game.action.request",
            "Payload": {}
        }
        """;

        Assert.Throws<JsonException>(
            () => serializer.Deserialize(
                Encoding.UTF8.GetBytes(json)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""
        {
            "ProtocolVersion": 1,
            "MessageType": "connection.join.request"
        }
        """)]
    [InlineData("""
        {
            "ProtocolVersion": 1,
            "MessageType": "connection.join.request",
            "Payload": null
        }
        """)]
    public void Deserialize_InvalidEnvelope_Throws(
        string json)
    {
        var serializer = CreateSerializer();

        Assert.ThrowsAny<JsonException>(
            () => serializer.Deserialize(
                Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void Deserialize_UnknownEnvelopeProperty_Throws()
    {
        var serializer = CreateSerializer();

        var json = """
        {
            "ProtocolVersion": 1,
            "MessageType": "connection.join.request",
            "Payload": {
                "DisplayName": "Guest"
            },
            "Unexpected": true
        }
        """;

        Assert.Throws<JsonException>(
            () => serializer.Deserialize(
                Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void Serialize_OversizedMessage_Throws()
    {
        var serializer = CreateSerializer(
            maximumMessageSizeBytes: 128);

        var message = new JoinRequest(
            new string('A', 1000));

        Assert.Throws<JsonException>(
            () => serializer.Serialize(message));
    }

    [Fact]
    public void Deserialize_OversizedMessage_Throws()
    {
        var serializer = CreateSerializer(
            maximumMessageSizeBytes: 128);

        var bytes = new byte[129];

        Assert.Throws<JsonException>(
            () => serializer.Deserialize(bytes));
    }

    [Fact]
    public void Registry_DuplicateMessageId_Throws()
    {
        var registry = new MessageTypeRegistry();

        registry.Register<JoinRequest>("test");

        Assert.Throws<InvalidOperationException>(
            () => registry.Register<HostClosedMessage>(
                "test"));
    }

    [Fact]
    public void Registry_DuplicateClrType_Throws()
    {
        var registry = new MessageTypeRegistry();

        registry.Register<JoinRequest>("first");

        Assert.Throws<InvalidOperationException>(
            () => registry.Register<JoinRequest>(
                "second"));
    }

    [Fact]
    public void Registry_FrozenRegistry_RejectsRegistration()
    {
        var registry =
            MultiplayerMessageRegistration.CreateRegistry();

        registry.Freeze();

        Assert.Throws<InvalidOperationException>(
            () => registry.Register<object>("test"));
    }
}