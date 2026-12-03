using System;
using System.Collections.Generic;
using TableTop.Core.Actions;
using TableTop.Multiplayer.Adapters;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Sessions;

namespace TableTop.Multiplayer.Actions;

public sealed class AuthoritativeActionProcessor
{
    private readonly record struct RequestKey(
        Guid RoundId,
        LobbyPlayerId PlayerId,
        ActionRequestId RequestId);

    private sealed record CachedRequest(
        ActionRequest Request,
        ActionSubmissionResult Result);

    private readonly GameSession _session;
    private readonly Lobby _lobby;
    private readonly int _maxCachedRequests;

    private readonly Dictionary<RequestKey, CachedRequest>
        _cachedRequests = new();

    private readonly Queue<RequestKey> _requestOrder = new();

    public AuthoritativeActionProcessor(GameSession session, Lobby lobby, int maxCachedRequests = 4096)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));

        _lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));

        if (maxCachedRequests < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxCachedRequests));
        }

        _maxCachedRequests = maxCachedRequests;
    }

    #region Request Validation and Execution

    public ActionSubmissionResult Submit(ClientId clientId, ActionRequest request)
    {
        if (request is null)
            throw new ArgumentNullException(nameof(request));

        return _session.ExecuteSynchronized(() => SubmitSynchronized(clientId, request));
    }

    private ActionSubmissionResult SubmitSynchronized(ClientId clientId, ActionRequest request)
    {
        var controller = _session.Controller;
        var currentRevision = controller.Revision;

        if (_session.IsClosed)
        {
            return ActionSubmissionResult.Rejected(currentRevision, "The game session is no longer active.");
        }

        var player = _lobby.GetPlayerByClient(clientId);

        if (player is null)
        {
            return ActionSubmissionResult.Rejected(currentRevision, "The client is not connected to a lobby player.");
        }

        if (request.SessionId != _session.Id)
        {
            return ActionSubmissionResult.Rejected(currentRevision, "The request belongs to a different game session.");
        }

        if (request.RoundId != _session.RoundId)
        {
            return ActionSubmissionResult.Rejected(currentRevision, "The request belongs to a different game round.");
        }

        var key = new RequestKey(request.RoundId, player.Id, request.RequestId);

        if (_cachedRequests.TryGetValue(key, out var cached))
        {
            if (!SameRequest(cached.Request, request))
            {
                return ActionSubmissionResult.Rejected(currentRevision, "The request ID has already been used for a different action.");
            }

            return cached.Result.AsDuplicate();
        }

        var result = ProcessRequest(player.Id, request);

        CacheResult(key, request, result);

        return result;
    }

    private ActionSubmissionResult ProcessRequest(LobbyPlayerId lobbyPlayerId, ActionRequest request)
    {
        var controller = _session.Controller;
        var currentRevision = controller.Revision;

        if (request.ExpectedLifecycleVersion != _session.LifecycleVersion)
        {
            return ActionSubmissionResult.Rejected(
                currentRevision,
                $"The action was based on lifecycle version " +
                $"{request.ExpectedLifecycleVersion}, but the host " +
                $"is currently at version {_session.LifecycleVersion}.");
        }

        if (controller.Status != TableTop.Core.GameStatus.InProgress)
        {
            return ActionSubmissionResult.Rejected(currentRevision, "The game is not currently accepting actions.");
        }

        if (request.ExpectedRevision != currentRevision)
        {
            return ActionSubmissionResult.Rejected(
                currentRevision,
                $"The action was based on revision {request.ExpectedRevision}, " +
                $"but the host is currently at revision {currentRevision}.");
        }

        GameAction action;

        try
        {
            action = _session.Adapter.CreateAction(request.ActionData);
        }
        catch (InvalidGameActionDataException exception)
        {
            return ActionSubmissionResult.Rejected(currentRevision, $"The action data is invalid: {exception.Message}");
        }

        if (action is null)
            throw new InvalidOperationException("The game adapter returned a null action.");

        if (!action.CanBeRequested)
            return ActionSubmissionResult.Rejected(currentRevision, "This action cannot be submitted as a player request.");

        if (!_session.CanPlayerSubmitAction(lobbyPlayerId, action, out var permissionError))
        {
            return ActionSubmissionResult.Rejected(
                currentRevision,
                permissionError
                    ?? "This player is not permitted to submit the action.");
        }

        var executionResult = controller.TryExecuteAction(action);

        if (!executionResult.IsSuccess)
        {
            return ActionSubmissionResult.Rejected(controller.Revision, executionResult.ErrorMessage ?? "The game rejected the action.");
        }

        var history = controller.ActionHistory;

        if (history.Count == 0)
        {
            throw new InvalidOperationException("The controller accepted an action without recording history.");
        }

        var committedEntry = history[history.Count - 1];

        if (committedEntry.Revision != controller.Revision)
        {
            throw new InvalidOperationException("The latest history entry does not match the controller revision.");
        }

        return ActionSubmissionResult.Accepted(committedEntry);
    }

    #endregion

    #region Request Deduplication

    private void CacheResult(RequestKey key, ActionRequest request, ActionSubmissionResult result)
    {
        _cachedRequests.Add(key, new CachedRequest(request, result));

        _requestOrder.Enqueue(key);

        while (_cachedRequests.Count > _maxCachedRequests)
        {
            var oldestKey = _requestOrder.Dequeue();
            _cachedRequests.Remove(oldestKey);
        }
    }

    private static bool SameRequest(ActionRequest first, ActionRequest second)
    {
        return first.SessionId == second.SessionId
            && first.RoundId == second.RoundId
            && first.RequestId == second.RequestId && first.ExpectedRevision == second.ExpectedRevision && first.ExpectedLifecycleVersion
                == second.ExpectedLifecycleVersion && Equals(first.ActionData, second.ActionData);
    }

    #endregion

}
