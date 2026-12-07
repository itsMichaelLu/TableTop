using System;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Commands;
using TableTop.Multiplayer.Sessions;

namespace TableTop.Multiplayer.Lobbies;

public sealed class HostLobbyCoordinator
{
    private readonly SessionManager _sessionManager;

    public Lobby Lobby => _sessionManager.Lobby;

    public HostLobbyCoordinator(SessionManager sessionManager)
    {
        _sessionManager = sessionManager ?? throw new ArgumentNullException(nameof(sessionManager));
    }

    public LobbyCommandResult ReceiveCommand(ClientId clientId, LobbyCommandRequest request)
    {
        if (request is null)
            throw new ArgumentNullException(nameof(request));

        if (request.LobbyId != Lobby.Id)
        {
            return LobbyCommandResult.Failure("The request belongs to a different lobby.");
        }

        var player = Lobby.GetPlayerByClient(clientId);

        if (player is null)
        {
            return LobbyCommandResult.Failure("The client is not connected to the lobby.");
        }

        if (_sessionManager.HasActiveGame)
        {
            return LobbyCommandResult.Failure("Lobby commands cannot be executed during an active game.");
        }

        switch (request.Command)
        {
            case LobbyCommand.RequestGameConfiguration:
            case LobbyCommand.ConfirmGameConfiguration:
                var package = Lobby.Configuration.GameConfiguration;
                var version = request.ConfigurationVersion;

                if (package is null || version != package.Descriptor.Version)
                    return LobbyCommandResult.Failure("The gameplay configuration has changed or is unavailable.")
                        with
                    { ConfigurationVersion = version };

                if (request.Command == LobbyCommand.RequestGameConfiguration)
                    return LobbyCommandResult.Success(CaptureState()) with
                    {
                        ConfigurationVersion = version,
                        ConfigurationPayload = package.Payload
                    };

                if (!Lobby.ConfirmGameConfiguration(player.Id, package.Descriptor.Version))
                    return LobbyCommandResult.Failure("The gameplay configuration could not be confirmed.")
                        with
                    { ConfigurationVersion = version };

                return LobbyCommandResult.Success(CaptureState()) with { ConfigurationVersion = version };

            case LobbyCommand.SetPlayerSelection:
                if (request.ConfigurationVersion is not { } selectionVersion
                    || !Lobby.SetPlayerSelection(player.Id, selectionVersion, request.SelectionKey))
                    return LobbyCommandResult.Failure("The requested player selection is unavailable or invalid.");
                break;

            case LobbyCommand.AssignSlot:

                if (Lobby.Configuration.GameConfiguration is { } slotConfiguration
                    && request.ConfigurationVersion != slotConfiguration.Descriptor.Version)
                    return LobbyCommandResult.Failure("The gameplay configuration has changed.");

                if (request.SlotId is not { } slotId)
                {
                    return LobbyCommandResult.Failure("A slot ID is required.");
                }

                if (!Lobby.AssignSlot(player.Id, slotId))
                {
                    return LobbyCommandResult.Failure("The requested slot could not be assigned.");
                }

                break;

            case LobbyCommand.SetReady:

                if (request.IsReady is not { } isReady)
                {
                    return LobbyCommandResult.Failure("A readiness value is required.");
                }

                if (isReady && Lobby.Configuration.GameConfiguration is { } current
                    && request.ConfigurationVersion != current.Descriptor.Version)
                    return LobbyCommandResult.Failure("The gameplay configuration has changed.");

                if (!Lobby.SetReady(player.Id, isReady))
                {
                    return LobbyCommandResult.Failure("The player's readiness could not be changed.");
                }

                break;

            case LobbyCommand.Leave:

                if (player.IsHost)
                {
                    return LobbyCommandResult.Failure("The host must close the lobby instead.");
                }

                if (!Lobby.RemovePlayer(player.Id))
                {
                    return LobbyCommandResult.Failure("The player could not be removed.");
                }

                break;

            case LobbyCommand.KickPlayer:

                if (!player.IsHost)
                {
                    return LobbyCommandResult.Failure("Only the host can kick players.");
                }

                if (request.TargetPlayerId is not { } targetPlayerId)
                {
                    return LobbyCommandResult.Failure("A target player ID is required.");
                }

                if (targetPlayerId == Lobby.HostPlayerId)
                {
                    return LobbyCommandResult.Failure("The host cannot kick themselves.");
                }

                if (!Lobby.RemovePlayer(targetPlayerId))
                {
                    return LobbyCommandResult.Failure("The requested player could not be removed.");
                }

                break;
            default:

                return LobbyCommandResult.Failure("Unsupported lobby command.");
        }

        return LobbyCommandResult.Success(CaptureState());
    }

    public LobbyState CaptureState()
    {
        return Lobby.CaptureState() with
        {
            HasActiveGame = _sessionManager.HasActiveGame
        };
    }
}
