namespace Authdoc.Application.DTOs;

public class SetPasswordRequest
{
    public required string NewPassword { get; set; }
    public required string ConfirmationPassword { get; set; }
}
