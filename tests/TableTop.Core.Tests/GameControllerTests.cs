using System;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
using TableTop.Core.Objects;
using TableTop.Core.Players;
using Xunit;

namespace TableTop.Core.Tests;

public sealed class GameControllerTests
{
    #region Test Infrastructure

    private sealed class TestAction : GameAction
    {
        public bool IsValid { get; }

        public bool MutateState { get; }

        public bool QueueInvalidAction { get; }

        public TestAction(PlayerId playerId, bool isValid = true, bool mutateState = false, bool queueInvalidAction = false)
            : base(playerId)
        {
            IsValid = isValid;
            MutateState = mutateState;
            QueueInvalidAction = queueInvalidAction;
        }

        public override GameActionData ToData()
        {
            return new TestActionData(ActorPlayerId, IsValid, MutateState, QueueInvalidAction);
        }
    }

    private sealed record TestActionData(
        PlayerId? Actor,
        bool IsValid,
        bool MutateState,
        bool QueueInvalidAction)
        : GameActionData("test.action", 1, Actor);

    private sealed class TestGameController : GameController
    {
        public PlayerId TestPlayerId { get; private set; }

        protected override void InitializeGame()
        {
            TestPlayerId = State.Ids.CreatePlayerId();

            RegisterPlayer(new Player(TestPlayerId));

            StartTurn(TestPlayerId);
        }

        protected override bool ValidateAction(GameAction action, out string? errorMessage)
        {
            errorMessage = null;

            if (action is not TestAction testAction)
            {
                errorMessage = "Unsupported action.";
                return false;
            }

            if (!testAction.IsValid)
            {
                errorMessage = "Test action is invalid.";
                return false;
            }

            return true;
        }

        protected override void ExecuteAction(GameAction action)
        {
            var testAction = (TestAction)action;

            if (testAction.MutateState)
            {
                var objectId = State.Ids.CreateGameObjectId();

                RegisterGameObject(new GameObject(objectId));

                EndTurn();
                StartTurn(TestPlayerId);
            }

            if (testAction.QueueInvalidAction)
            {
                QueueAction(new TestAction(TestPlayerId, isValid: false));
            }
        }

        protected override GameAction CreateActionFromData(GameActionData actionData)
        {
            if (actionData is not TestActionData testData)
                throw new NotSupportedException($"Unsupported test action data: {actionData.ActionType}");

            var playerId = testData.Actor
                ?? throw new InvalidOperationException("A test action requires an acting player.");

            return new TestAction(playerId, testData.IsValid, testData.MutateState, testData.QueueInvalidAction);
        }
    }

    #endregion

    #region Transaction Tests

    [Fact]
    public void TryExecuteAction_GeneratedActionFails_RollsBackTransaction()
    {
        var game = new TestGameController();

        game.Start();

        var originalTurnNumber = game.Turns.TurnNumber;
        var originalPlayerId = game.Turns.CurrentPlayerId;

        var action = new TestAction(game.TestPlayerId, mutateState: true, queueInvalidAction: true);

        Assert.Throws<InvalidOperationException>(() => game.TryExecuteAction(action));

        Assert.Equal(0, game.State.GameObjectCount);

        Assert.Equal(originalTurnNumber, game.Turns.TurnNumber);
        Assert.Equal(originalPlayerId, game.Turns.CurrentPlayerId);

        Assert.Equal(GameStatus.InProgress, game.Status);

        Assert.Equal(0, game.Revision);
        Assert.Empty(game.ActionHistory);

        // The ID factory must also be rolled back.
        Assert.Equal(new GameObjectId(1), game.State.Ids.CreateGameObjectId());
    }

    #endregion
}
