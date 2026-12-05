namespace Authdoc.Application.DTOs;

// The proof that the person deleting the account is its owner:
// the password, or the account email when the account has no password (a Microsoft account).
public class DeleteAccountRequest
{
    public string? Password { get; set; }
    public string? Email { get; set; }
}
