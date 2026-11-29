using System.Text;
using Authdoc.Models.Entities;

namespace Authdoc.Validators;

// The rules of the file of a document (contract, section B3).
public static class DocumentFile
{
    // 10 MB.
    public const long MaxSizeBytes = 10 * 1024 * 1024;

    // The longest signature below (PNG has 8 bytes). The endpoint reads this many bytes.
    public const int SignatureLength = 8;

    // The first bytes of each accepted file. A file is checked by what it is,
    // not by its name or by the Content-Type the browser sends: a program renamed
    // to "scan.pdf" does not start with "%PDF-".
    private static readonly (byte[] Signature, string ContentType)[] Signatures =
    [
        ("%PDF-"u8.ToArray(), "application/pdf"),
        ([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], "image/png"),
        ([0xFF, 0xD8, 0xFF], "image/jpeg")
    ];

    // Returns the content type of the file, or null when it is not a PDF, PNG or JPEG.
    public static string? DetectContentType(ReadOnlySpan<byte> header)
    {
        foreach (var (signature, contentType) in Signatures)
        {
            if (header.StartsWith(signature))
            {
                return contentType;
            }
        }

        return null;
    }

    // The name shown to the user and used on download. It is never a path in the storage,
    // but it goes into the Content-Disposition header, so it is cleaned:
    // - only the part after the last "/" or "\" (some browsers send "C:\fakepath\scan.pdf");
    // - no control characters (they could break the header);
    // - at most 255 characters, keeping the extension;
    // - "document.pdf" (or .png, .jpg) when nothing is left.
    public static string CleanFileName(string? name, string contentType)
    {
        var lastSeparator = (name ?? string.Empty).LastIndexOfAny(['/', '\\']);
        var baseName = (name ?? string.Empty)[(lastSeparator + 1)..];

        var clean = new StringBuilder(baseName.Length);
        foreach (var character in baseName)
        {
            if (!char.IsControl(character))
            {
                clean.Append(character);
            }
        }

        var fileName = clean.ToString().Trim();
        if (fileName.Length == 0)
        {
            return "document" + ExtensionOf(contentType);
        }

        if (fileName.Length <= Document.FileNameMaxLength)
        {
            return fileName;
        }

        var extension = Path.GetExtension(fileName);
        if (extension.Length > 10)
        {
            extension = string.Empty;
        }

        return fileName[..(Document.FileNameMaxLength - extension.Length)] + extension;
    }

    private static string ExtensionOf(string contentType)
    {
        return contentType switch
        {
            "image/png" => ".png",
            "image/jpeg" => ".jpg",
            _ => ".pdf"
        };
    }
}
