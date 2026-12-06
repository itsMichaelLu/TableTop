namespace TableTop.Multiplayer.Lobbies.Commands;

public sealed record LobbyCommandResult(
    bool IsSuccess,
    string? ErrorMessage,
    LobbyState? State)
{
    public System.Guid? ConfigurationVersion { get; init; }

    public string? ConfigurationPayload { get; init; }

    public static LobbyCommandResult Success(LobbyState state)
    {
        return new LobbyCommandResult(true, null, state);
    }

    public static LobbyCommandResult Failure(string errorMessage)
    {
        return new LobbyCommandResult(false, errorMessage, null);
    }
}
