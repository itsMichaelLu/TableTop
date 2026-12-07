namespace TableTop.Core.Actions;

public readonly record struct GameActionResult(bool IsSuccess, string? ErrorMessage = null)
{
    public static GameActionResult Success() => new(true);

    public static GameActionResult Failure(string errorMessage) => new(false, errorMessage);
}
