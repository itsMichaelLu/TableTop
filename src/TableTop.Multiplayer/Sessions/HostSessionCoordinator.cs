using System;
using TableTop.Core;
using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Sessions;

public sealed class HostSessionCoordinator
{
    private readonly SessionManager _sessionManager;

    public HostSessionCoordinator(SessionManager sessionManager)
    {
        _sessionManager = sessionManager ?? throw new ArgumentNullException(nameof(sessionManager));
    }

    public SessionLifecycleResult ReceiveRequest(ClientId clientId, SessionLifecycleRequest request)
    {
        if (request is null)
            throw new ArgumentNullException(nameof(request));

        var lobby = _sessionManager.Lobby;

        var player = lobby.GetPlayerByClient(clientId);

        if (player is null)
        {
            return SessionLifecycleResult.Failure("The client is not connected to a lobby player.");
        }

        if (player.Id != lobby.HostPlayerId)
        {
            return SessionLifecycleResult.Failure("Only the host can control the game session.");
        }

        var session = _sessionManager.ActiveGameSession;

        if (session is null)
        {
            return SessionLifecycleResult.Failure("There is no active game session.");
        }

        if (request.SessionId != session.Id)
        {
            return SessionLifecycleResult.Failure("The request belongs to a different game session.");
        }

        if (request.RoundId != session.RoundId)
        {
            return SessionLifecycleResult.Failure("The request belongs to a different game round.");
        }

        if (request.ExpectedLifecycleVersion != session.LifecycleVersion)
        {
            return SessionLifecycleResult.Failure("The request is based on an outdated lifecycle version.");
        }

        switch (request.Command)
        {
            case SessionLifecycleCommand.Pause:

                if (session.Status != GameStatus.InProgress)
                {
                    return SessionLifecycleResult.Failure("Only an in-progress game can be paused.");
                }

                session.Pause();

                break;

            case SessionLifecycleCommand.Resume:

                if (session.Status != GameStatus.Paused)
                {
                    return SessionLifecycleResult.Failure("Only a paused game can be resumed.");
                }

                session.Resume();

                break;

            case SessionLifecycleCommand.Rematch:

                if (session.Status != GameStatus.Finished)
                {
                    return SessionLifecycleResult.Failure("A rematch requires a finished game.");
                }

                _sessionManager.StartRematch();

                break;

            case SessionLifecycleCommand.ReturnToLobby:

                if (session.Status != GameStatus.Finished)
                {
                    return SessionLifecycleResult.Failure("The game must be finished before returning to the lobby.");
                }

                _sessionManager.ReturnToLobby();

                break;

            case SessionLifecycleCommand.CancelGame:

                _sessionManager.CancelGame();

                break;

            default:

                return SessionLifecycleResult.Failure("Unsupported lifecycle command.");
        }

        return SessionLifecycleResult.Success(CaptureState(session));
    }

    public SessionLifecycleState CaptureCurrentState(ClientId clientId)
    {
        var player = _sessionManager.Lobby
            .GetPlayerByClient(clientId);

        if (player is null)
        {
            throw new InvalidOperationException("The client is not connected to a lobby player.");
        }

        var session = _sessionManager.ActiveGameSession ?? throw new InvalidOperationException("There is no active game session.");

        if (!session.Adapter.TryGetGamePlayerId(player.Id, out _))
        {
            throw new InvalidOperationException("The player is not assigned to this game.");
        }

        return CaptureState(session);
    }

    private static SessionLifecycleState CaptureState(GameSession session)
    {
        return session.ExecuteSynchronized(
            () => new SessionLifecycleState(
                session.Id,
                session.RoundId,
                session.LifecycleVersion,
                session.Controller.Status,
                session.IsClosed,
                session.IsClosed
                    ? null
                    : session.Controller.CaptureSnapshot()));
    }
}
