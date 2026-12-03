using TableTop.Core.Actions;

namespace TableTop.Multiplayer.Actions;

public sealed record ActionSubmissionResult
{
    public bool IsAccepted { get; }

    public long Revision { get; }

    public GameActionHistoryEntry? CommittedEntry { get; }

    public string? ErrorMessage { get; }

    public bool WasDuplicate { get; }

    public ActionSubmissionResult(
        bool isAccepted,
        long revision,
        GameActionHistoryEntry? committedEntry,
        string? errorMessage,
        bool wasDuplicate)
    {
        if (revision < 0)
            throw new System.ArgumentOutOfRangeException(nameof(revision));

        if (isAccepted)
        {
            if (committedEntry is null)
            {
                throw new System.ArgumentException("An accepted action must contain a committed entry.", nameof(committedEntry));
            }

            if (committedEntry.Revision != revision)
            {
                throw new System.ArgumentException("The committed entry revision does not match.", nameof(committedEntry));
            }

            if (errorMessage is not null)
            {
                throw new System.ArgumentException("An accepted action cannot contain an error.", nameof(errorMessage));
            }
        }
        else
        {
            if (committedEntry is not null)
            {
                throw new System.ArgumentException("A rejected action cannot contain a committed entry.", nameof(committedEntry));
            }

            if (string.IsNullOrWhiteSpace(errorMessage))
            {
                throw new System.ArgumentException("A rejected action must contain an error.", nameof(errorMessage));
            }
        }

        IsAccepted = isAccepted;
        Revision = revision;
        CommittedEntry = committedEntry;
        ErrorMessage = errorMessage;
        WasDuplicate = wasDuplicate;
    }

    public static ActionSubmissionResult Accepted(GameActionHistoryEntry committedEntry)
    {
        if (committedEntry is null)
            throw new System.ArgumentNullException(nameof(committedEntry));

        return new ActionSubmissionResult(
            isAccepted: true,
            revision: committedEntry.Revision,
            committedEntry: committedEntry,
            errorMessage: null,
            wasDuplicate: false);
    }

    public static ActionSubmissionResult Rejected(long revision, string errorMessage)
    {
        return new ActionSubmissionResult(
            isAccepted: false,
            revision: revision,
            committedEntry: null,
            errorMessage: errorMessage,
            wasDuplicate: false);
    }

    public ActionSubmissionResult AsDuplicate()
    {
        return new ActionSubmissionResult(IsAccepted, Revision, CommittedEntry, ErrorMessage, wasDuplicate: true);
    }
}
