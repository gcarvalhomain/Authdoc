using System;
using System.Text.Json.Serialization;

namespace Authdoc.Application.DTOs;

public sealed record LoginResponse
{
    public required UserResponse User { get; init; }
    public required string Token { get; init; }
    public required DateTime ExpiresAt { get; init; }

    // Never in the JSON: the refresh token travels only in the HttpOnly cookie, where JavaScript
    // cannot read it. The endpoints still need it here to set that cookie.
    // Not "required": System.Text.Json refuses to ignore a required property.
    [JsonIgnore]
    public string RefreshToken { get; init; } = string.Empty;
    public required DateTime RefreshTokenExpiresAt { get; init; }
}