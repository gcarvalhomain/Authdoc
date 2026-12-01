namespace Authdoc.Application.DTOs;

public class MicrosoftLinkRequest
{
    public required string Result { get; set; }
    // The password of the existing account with the same email.
    public required string Password { get; set; }
}
