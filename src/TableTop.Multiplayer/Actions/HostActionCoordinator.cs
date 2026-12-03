using System;
using System.Collections.Generic;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Sessions;
using TableTop.Multiplayer.Synchronization;

namespace TableTop.Multiplayer.Actions;

public sealed class HostActionCoordinator
{
    private readonly GameSession _session;

    private readonly Lobby _lobby;

    private readonly AuthoritativeActionProcessor _processor;

    private readonly SortedDictionary<long, CommittedAction>
        _committedActions = new();

    private Guid _trackedRoundId;

    public Guid SessionId => _session.Id;

    public Guid RoundId => _session.RoundId;

    public HostActionCoordinator(GameSession session, Lobby lobby, int maxCachedRequests = 4096)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));

        _lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));

        _processor = new AuthoritativeActionProcessor(session, lobby, maxCachedRequests);

        _trackedRoundId = session.RoundId;
    }

    #region Action Distribution

    public HostActionDispatch ReceiveActionRequest(ClientId clientId, ActionRequest request)
    {
        if (request is null)
            throw new ArgumentNullException(nameof(request));

        return _session.ExecuteSynchronized(() => ProcessActionRequest(clientId, request));
    }

    private HostActionDispatch ProcessActionRequest(ClientId clientId, ActionRequest request)
    {
        EnsureCurrentRound();

        var player = _lobby.GetPlayerByClient(clientId);

        var result = _processor.Submit(clientId, request);

        // Echo the request's identifiers so the response can
        // be correlated with the original request.
        var response = new ActionResponse(request.SessionId, request.RoundId, request.RequestId, result);

        if (!result.IsAccepted || result.WasDuplicate)
        {
            return new HostActionDispatch(clientId, response, null);
        }

        if (player is null)
        {
            throw new InvalidOperationException("An action was accepted for an unknown player.");
        }

        var entry = result.CommittedEntry ?? throw new InvalidOperationException("An accepted action must contain a history entry.");

        var committedAction = new CommittedAction(_session.Id, _session.RoundId, player.Id, request.RequestId, entry);

        _committedActions.Add(committedAction.Revision, committedAction);

        return new HostActionDispatch(clientId, response, committedAction);
    }

    #endregion

    #region History and Snapshot Synchronization

    public HistoryResponse ReceiveHistoryRequest(ClientId clientId, HistoryRequest request)
    {
        if (request is null)
            throw new ArgumentNullException(nameof(request));

        return _session.ExecuteSynchronized(() => ProcessHistoryRequest(clientId, request));
    }

    private HistoryResponse ProcessHistoryRequest(ClientId clientId, HistoryRequest request)
    {
        EnsureCurrentRound();

        EnsureClientCanSynchronize(clientId);

        EnsureMatchingRound(request.SessionId, request.RoundId);

        if (request.AfterRevision < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "The requested revision cannot be negative.");
        }

        var currentRevision = _session.Controller.Revision;

        if (request.AfterRevision > currentRevision)
        {
            return CreateSnapshotRequiredResponse();
        }

        var actions = new List<CommittedAction>();

        var revision = request.AfterRevision;

        while (revision < currentRevision)
        {
            revision++;

            if (!_committedActions.TryGetValue(revision, out var committedAction))
            {
                return CreateSnapshotRequiredResponse();
            }

            actions.Add(committedAction);
        }

        return new HistoryResponse(_session.Id, _session.RoundId, currentRevision, actions, lifecycleVersion: _session.LifecycleVersion);
    }

    public SnapshotResponse ReceiveSnapshotRequest(ClientId clientId, SnapshotRequest request)
    {
        if (request is null)
            throw new ArgumentNullException(nameof(request));

        return _session.ExecuteSynchronized(
            () =>
            {
                EnsureCurrentRound();

                EnsureClientCanSynchronize(clientId);

                EnsureMatchingRound(request.SessionId, request.RoundId);

                return new SnapshotResponse(
                    _session.Id,
                    _session.RoundId,
                    _session.Controller.CaptureSnapshot(),
                    _session.LifecycleVersion);
            });
    }

    private HistoryResponse CreateSnapshotRequiredResponse()
    {
        return new HistoryResponse(
            _session.Id,
            _session.RoundId,
            _session.Controller.Revision,
            Array.Empty<CommittedAction>(),
            requiresSnapshot: true,
            lifecycleVersion: _session.LifecycleVersion);
    }

    #endregion

    #region Round and Client Validation

    private void EnsureCurrentRound()
    {
        if (_trackedRoundId == _session.RoundId)
            return;

        _committedActions.Clear();

        _trackedRoundId = _session.RoundId;
    }

    private void EnsureMatchingRound(Guid sessionId, Guid roundId)
    {
        if (sessionId != _session.Id)
        {
            throw new InvalidOperationException("The request belongs to a different game session.");
        }

        if (roundId != _session.RoundId)
        {
            throw new InvalidOperationException("The request belongs to a different game round.");
        }
    }

    private void EnsureClientCanSynchronize(ClientId clientId)
    {
        if (_session.IsClosed)
        {
            throw new InvalidOperationException("The game session is no longer active.");
        }

        var player = _lobby.GetPlayerByClient(clientId);

        if (player is null)
        {
            throw new InvalidOperationException("The client is not connected to a lobby player.");
        }

        if (!_session.Adapter.TryGetGamePlayerId(player.Id, out _))
        {
            throw new InvalidOperationException("The player is not assigned to this game.");
        }
    }

    #endregion

}
