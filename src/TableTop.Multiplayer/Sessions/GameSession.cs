using System;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Multiplayer.Adapters;
using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Sessions;

public sealed class GameSession
{
    private readonly object _sync = new();

    private bool _isClosed;

    public long LifecycleVersion { get; private set; }
    public Guid Id { get; } = Guid.NewGuid();
    public Guid RoundId { get; private set; } = Guid.NewGuid();
    public GameController Controller { get; }

    public IGameMultiplayerAdapter Adapter { get; }

    public GameStatus Status
    {
        get
        {
            lock (_sync)
                return Controller.Status;
        }
    }

    public bool IsFinished => Status == GameStatus.Finished;

    public bool IsPaused => Status == GameStatus.Paused;

    internal bool IsClosed
    {
        get
        {
            lock (_sync)
                return _isClosed;
        }
    }

    internal GameSession(GameController controller, IGameMultiplayerAdapter adapter)
    {
        Controller = controller ?? throw new ArgumentNullException(nameof(controller));

        Adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));

        if (controller.Status != GameStatus.InProgress)
        {
            throw new ArgumentException("A game session requires a controller that has already been started.", nameof(controller));
        }
    }

    internal T ExecuteSynchronized<T>(Func<T> operation)
    {
        if (operation is null)
            throw new ArgumentNullException(nameof(operation));

        lock (_sync)
            return operation();
    }

    public void Pause()
    {
        lock (_sync)
        {
            ThrowIfClosed();

            Controller.Pause();

            LifecycleVersion++;
        }
    }

    public void Resume()
    {
        lock (_sync)
        {
            ThrowIfClosed();

            Controller.Resume();

            LifecycleVersion++;
        }
    }

    public void Rematch()
    {
        lock (_sync)
        {
            ThrowIfClosed();

            if (Controller.Status != GameStatus.Finished)
            {
                throw new InvalidOperationException("A rematch can only be started after the game has finished.");
            }

            Controller.Rematch();

            RoundId = Guid.NewGuid();

            LifecycleVersion++;
        }
    }

    internal void Close()
    {
        lock (_sync)
        {
            if (_isClosed)
                return;

            _isClosed = true;

            LifecycleVersion++;
        }
    }

    public bool CanPlayerSubmitAction(LobbyPlayerId lobbyPlayerId, GameAction action, out string? errorMessage)
    {
        if (action is null)
            throw new ArgumentNullException(nameof(action));

        lock (_sync)
        {
            if (_isClosed)
            {
                errorMessage = "The game session is no longer active.";
                return false;
            }

            if (Controller.Status != GameStatus.InProgress)
            {
                errorMessage = "The game is not currently accepting actions.";
                return false;
            }

            return Adapter.CanPlayerSubmitAction(lobbyPlayerId, action, out errorMessage);
        }
    }

    private void ThrowIfClosed()
    {
        if (_isClosed)
        {
            throw new InvalidOperationException("The game session is no longer active.");
        }
    }
}
