namespace Authdoc.Models.Entities;

public class Document
{
    public const int CountryMaxLength = 2;
    public const int TypeMaxLength = 50;
    public const int NameMaxLength = 100;
    public const int NumberMaxLength = 50;
    public const int DescriptionMaxLength = 500;
    public const int FileNameMaxLength = 255;
    public const int FileContentTypeMaxLength = 100;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public User Owner { get; set; } = null!;
    // A country code of DocumentTypes: BR, PT or ES.
    public string Country { get; set; } = string.Empty;
    // A type code of that country (see DocumentTypes), like CPF or OTHER.
    public string Type { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Number { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateOnly IssuedAt { get; set; }
    public DateOnly? ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    // The file of the document (one at most). The bytes live in the file storage,
    // at "{OwnerId}/{Id}"; only these details are in the database. All null: no file.
    public string? FileName { get; set; }
    public string? FileContentType { get; set; }
    public long? FileSizeBytes { get; set; }
    public DateTime? FileUploadedAt { get; set; }

}