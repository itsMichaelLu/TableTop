namespace TableTop.Networking.Messages;

public sealed record JoinRequest(
    string DisplayName,
    string? Password = null);
