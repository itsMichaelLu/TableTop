using TableTop.Multiplayer.Lobbies;

namespace TableTop.Multiplayer.Sessions;

public sealed record GameStartResult(
    bool IsSuccess,
    string? ErrorMessage,
    LobbyState? LobbyState,
    GameSessionState? SessionState)
{
    public static GameStartResult Success(LobbyState lobbyState, GameSessionState sessionState)
    {
        return new GameStartResult(true, null, lobbyState, sessionState);
    }

    public static GameStartResult Failure(string errorMessage)
    {
        return new GameStartResult(false, errorMessage, null, null);
    }
}
