namespace Authdoc.Responses;

// The 409 of a Microsoft sign-in whose email belongs to an account: the usual error body
// plus the email, so the web app can say which account asks for its password.
public sealed record AccountLinkRequiredResponse
{
    public required string Code { get; init; }
    public required string Message { get; init; }
    public required string Email { get; init; }

    public static AccountLinkRequiredResponse From(string email)
    {
        return new AccountLinkRequiredResponse
        {
            Code = ApiErrors.AccountLinkRequired.Code,
            Message = ApiErrors.AccountLinkRequired.Message,
            Email = email
        };
    }
}
