namespace Authdoc.Application.DTOs;

public class CreateDocumentRequest
{
    // Not "required": a missing country must answer COUNTRY_REQUIRED,
    // not the generic INVALID_REQUEST of a JSON that cannot be read.
    public string? Country { get; set; }
    public required string Type { get; set; }
    public required string Name { get; set; }
    public required string Number { get; set; }
    public string? Description { get; set; }
    public DateOnly IssuedAt { get; set; }
    public DateOnly? ExpiresAt { get; set; }
}