namespace TableTop.Multiplayer.Chat;

public sealed record LobbyChatResult(
    bool IsSuccess,
    string? ErrorMessage,
    LobbyChatMessage? Message)
{
    public static LobbyChatResult Success(LobbyChatMessage message)
    {
        return new LobbyChatResult(true, null, message);
    }

    public static LobbyChatResult Failure(string errorMessage)
    {
        return new LobbyChatResult(false, errorMessage, null);
    }
}
