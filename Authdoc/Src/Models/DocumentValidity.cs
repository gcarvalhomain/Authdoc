namespace Authdoc.Models;

public enum DocumentStatus
{
    Valid,
    ExpiringSoon,
    Expired
}

// The validity rule of the contract (docs/contracts/documents-countries-status-files.md, section B2).
// It is calculated on every answer and never saved, so it is always up to date.
public static class DocumentValidity
{
    public const int ExpiringSoonDays = 30;

    // "today" is a parameter, not DateTime.UtcNow inside, so the rule can be tested with fixed dates.
    public static DocumentStatus Calculate(DateOnly? expiresAt, DateOnly today)
    {
        if (expiresAt is null)
        {
            return DocumentStatus.Valid;
        }

        if (expiresAt < today)
        {
            return DocumentStatus.Expired;
        }

        // A document that expires today still works today, so it is expiring soon, not expired.
        if (expiresAt <= today.AddDays(ExpiringSoonDays))
        {
            return DocumentStatus.ExpiringSoon;
        }

        return DocumentStatus.Valid;
    }
}
