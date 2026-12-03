namespace TableTop.Multiplayer.Actions;

public sealed record ClientActionSubmissionResult
{
    public bool IsSuccess { get; }

    public ActionRequest? Request { get; }

    public string? ErrorMessage { get; }

    private ClientActionSubmissionResult(bool isSuccess, ActionRequest? request, string? errorMessage)
    {
        IsSuccess = isSuccess;
        Request = request;
        ErrorMessage = errorMessage;
    }

    public static ClientActionSubmissionResult Success(ActionRequest request)
    {
        return new ClientActionSubmissionResult(true, request, null);
    }

    public static ClientActionSubmissionResult Failure(string errorMessage)
    {
        return new ClientActionSubmissionResult(false, null, errorMessage);
    }
}
