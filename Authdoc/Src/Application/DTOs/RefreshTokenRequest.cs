namespace Authdoc.Application.DTOs;

// Optional: the web app sends the refresh token in the authdoc_refresh cookie instead.
// A client without cookies (curl, Scalar) still sends it here.
public class RefreshTokenRequest
{
    public string? RefreshToken { get; set; }
}
