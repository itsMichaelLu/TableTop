using System;
using System.Collections.Generic;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Core;
using TableTop.Multiplayer.Adapters;
using TableTop.Multiplayer.Lobbies;

namespace TableTop.Multiplayer.Sessions;

public sealed class SessionManager
{
    private readonly object _sync = new();

    private Func<Lobby, GameController> _gameControllerFactory;

    private readonly Func<GameController, Lobby, IGameMultiplayerAdapter> _adapterFactory;

    private GameSession? _activeGameSession;

    public Lobby Lobby { get; }

    public GameSession? ActiveGameSession
    {
        get
        {
            lock (_sync)
                return _activeGameSession;
        }
    }

    public bool HasActiveGame
    {
        get
        {
            lock (_sync)
                return _activeGameSession is not null;
        }
    }

    public SessionManager(
        Lobby lobby,
        Func<GameController> gameControllerFactory,
        Func<GameController, Lobby, IGameMultiplayerAdapter> adapterFactory)
        : this(lobby, AdaptControllerFactory(gameControllerFactory), adapterFactory)
    {
    }

    internal SessionManager(
        Lobby lobby,
        Func<Lobby, GameController> gameControllerFactory,
        Func<GameController, Lobby, IGameMultiplayerAdapter> adapterFactory)
    {
        Lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));

        _gameControllerFactory = gameControllerFactory ?? throw new ArgumentNullException(nameof(gameControllerFactory));

        _adapterFactory = adapterFactory ?? throw new ArgumentNullException(nameof(adapterFactory));
    }

    internal static Func<Lobby, GameController> AdaptControllerFactory(Func<GameController> factory)
    {
        if (factory is null)
            throw new ArgumentNullException(nameof(factory));
        return _ => factory();
    }

    internal void UpdateGameSettings(
        IEnumerable<PlayerSlotDefinition> slots,
        LobbyGameConfiguration configuration,
        LobbyPlayerSelection? selection,
        Func<Lobby, GameController> controllerFactory)
    {
        if (controllerFactory is null)
            throw new ArgumentNullException(nameof(controllerFactory));
        if (configuration is null)
            throw new ArgumentNullException(nameof(configuration));

        lock (_sync)
        {
            if (_activeGameSession is not null)
                throw new InvalidOperationException("Game settings cannot change during an active game.");

            var updated = Lobby.Configuration.WithGameSettings(slots, configuration, selection);
            Lobby.UpdateGameSettings(updated);
            _gameControllerFactory = controllerFactory;
        }
    }

    public GameSession StartGame()
    {
        lock (_sync)
        {
            if (_activeGameSession is not null)
            {
                throw new InvalidOperationException("A game session is already active.");
            }

            if (!Lobby.CanStart)
            {
                throw new InvalidOperationException("The lobby is not ready to start a game.");
            }

            var controller = _gameControllerFactory(Lobby) ?? throw new InvalidOperationException("The game controller factory returned null.");

            if (controller.Status != GameStatus.NotStarted)
            {
                throw new InvalidOperationException("The game controller factory must return a new controller.");
            }

            // Start first so the adapter can map the actual Core PlayerIds.
            controller.Start();

            var adapter = _adapterFactory(controller, Lobby)
                ?? throw new InvalidOperationException("The multiplayer adapter factory returned null.");

            var session = new GameSession(controller, adapter);

            _activeGameSession = session;

            Lobby.IncrementStateVersion();

            return session;
        }
    }

    public void CancelGame()
    {
        lock (_sync)
        {
            if (_activeGameSession is null)
            {
                throw new InvalidOperationException("There is no active game session to cancel.");
            }

            _activeGameSession.Close();
            _activeGameSession = null;

            Lobby.IncrementStateVersion();
            Lobby.RemoveDisconnectedPlayers();

            Lobby.ResetReadyStates();
        }
    }

    public void ReturnToLobby()
    {
        lock (_sync)
        {
            if (_activeGameSession is null)
            {
                throw new InvalidOperationException("There is no active game session.");
            }

            if (!_activeGameSession.IsFinished)
            {
                throw new InvalidOperationException("A game must be finished before returning to the lobby.");
            }

            _activeGameSession.Close();
            _activeGameSession = null;

            Lobby.IncrementStateVersion();
            Lobby.RemoveDisconnectedPlayers();

            Lobby.ResetReadyStates();
        }
    }

    public GameSession StartRematch()
    {
        lock (_sync)
        {
            if (_activeGameSession is null)
            {
                throw new InvalidOperationException("There is no active game session.");
            }

            _activeGameSession.Rematch();

            return _activeGameSession;
        }
    }
}
