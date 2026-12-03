namespace TableTop.Multiplayer.Sessions;

public sealed record SessionLifecycleResult
{
    public bool IsSuccess { get; }

    public string? ErrorMessage { get; }

    public SessionLifecycleState? State { get; }

    public SessionLifecycleResult(bool isSuccess, string? errorMessage, SessionLifecycleState? state)
    {
        if (isSuccess)
        {
            if (state is null)
            {
                throw new System.ArgumentNullException(nameof(state));
            }

            if (errorMessage is not null)
            {
                throw new System.ArgumentException("A successful result cannot contain an error.", nameof(errorMessage));
            }
        }
        else
        {
            if (state is not null)
            {
                throw new System.ArgumentException("A failed result cannot contain session state.", nameof(state));
            }

            if (string.IsNullOrWhiteSpace(errorMessage))
            {
                throw new System.ArgumentException("A failed result must contain an error.", nameof(errorMessage));
            }
        }

        IsSuccess = isSuccess;
        ErrorMessage = errorMessage;
        State = state;
    }
    public static SessionLifecycleResult Success(SessionLifecycleState state)
    {
        return new SessionLifecycleResult(true, null, state);
    }

    public static SessionLifecycleResult Failure(string errorMessage)
    {
        return new SessionLifecycleResult(false, errorMessage, null);
    }
}
