using System.Text.RegularExpressions;

namespace Authdoc.Models;

// One document type of a country, and the rule its number must follow.
// Pattern is null for OTHER: its number is free text.
public sealed record DocumentTypeRule(string Code, string Label, string? Pattern, string Format, string? Example)
{
    // The patterns are short and anchored, but a timeout keeps any input from running long.
    private readonly Regex? _regex = Pattern is null
        ? null
        : new Regex(Pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    // The number must be normalized first (see DocumentNumber.Normalize).
    public bool Matches(string number)
    {
        return _regex is null || _regex.IsMatch(number);
    }
}

public sealed record DocumentCountry(string Code, string Name, IReadOnlyList<DocumentTypeRule> Types);

// The countries and document types of the contract
// (docs/contracts/documents-countries-status-files.md, section B1).
// The patterns use only syntax that .NET and JavaScript read the same way,
// because GET /api/document-types sends them to the frontend.
public static class DocumentTypes
{
    public const string Other = "OTHER";

    private static readonly DocumentTypeRule OtherRule = new(Other, "Other", null, "Up to 50 characters", null);

    public static IReadOnlyList<DocumentCountry> Countries { get; } =
    [
        new("BR", "Brazil",
        [
            new("CPF", "CPF", "^[0-9]{11}$", "11 digits", "12345678909"),
            new("RG", "RG (identity card)", "^[0-9A-Z]{5,14}$", "5 to 14 letters or digits", "12345678X"),
            new("CNH", "CNH (driver's license)", "^[0-9]{11}$", "11 digits", "01234567890"),
            new("PASSPORT", "Passport", "^[A-Z]{2}[0-9]{6}$", "2 letters and 6 digits", "FZ123456"),
            new("VOTER_ID", "Voter ID (título de eleitor)", "^[0-9]{12}$", "12 digits", "123456789012"),
            OtherRule
        ]),
        new("PT", "Portugal",
        [
            new("CITIZEN_CARD", "Citizen card (Cartão de Cidadão)", "^[0-9]{9}[A-Z]{2}[0-9]$", "9 digits, 2 letters and 1 digit", "123456789ZZ1"),
            new("NIF", "NIF (tax number)", "^[0-9]{9}$", "9 digits", "123456789"),
            new("PASSPORT", "Passport", "^[A-Z][0-9]{6}$", "1 letter and 6 digits", "P123456"),
            new("SOCIAL_SECURITY", "NISS (social security)", "^[0-9]{11}$", "11 digits", "12345678901"),
            OtherRule
        ]),
        new("ES", "Spain",
        [
            new("DNI", "DNI (identity card)", "^[0-9]{8}[A-Z]$", "8 digits and 1 letter", "12345678Z"),
            new("NIE", "NIE (foreigner ID)", "^[XYZ][0-9]{7}[A-Z]$", "X, Y or Z, 7 digits and 1 letter", "X1234567L"),
            new("PASSPORT", "Passport", "^[A-Z]{3}[0-9]{6}$", "3 letters and 6 digits", "PAA123456"),
            new("SOCIAL_SECURITY", "NSS (social security)", "^[0-9]{12}$", "12 digits", "281234567890"),
            OtherRule
        ])
    ];

    // Codes are compared exactly: the endpoint turns them into upper case first.
    public static DocumentCountry? FindCountry(string code)
    {
        return Countries.FirstOrDefault(country => country.Code == code);
    }

    public static DocumentTypeRule? FindType(string countryCode, string typeCode)
    {
        return FindCountry(countryCode)?.Types.FirstOrDefault(type => type.Code == typeCode);
    }
}
