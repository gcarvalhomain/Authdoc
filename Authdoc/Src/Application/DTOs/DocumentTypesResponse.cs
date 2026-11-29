using Authdoc.Models;

namespace Authdoc.Application.DTOs;

// The answer of GET /api/document-types: the countries and their document types,
// so the frontend builds the form from the API and does not keep its own copy.
public sealed record DocumentTypesResponse
{
    public required IReadOnlyList<DocumentCountryResponse> Countries { get; init; }

    public static DocumentTypesResponse From(IReadOnlyList<DocumentCountry> countries)
    {
        return new DocumentTypesResponse
        {
            Countries = countries.Select(DocumentCountryResponse.From).ToList()
        };
    }
}

public sealed record DocumentCountryResponse
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required IReadOnlyList<DocumentTypeResponse> Types { get; init; }

    public static DocumentCountryResponse From(DocumentCountry country)
    {
        return new DocumentCountryResponse
        {
            Code = country.Code,
            Name = country.Name,
            Types = country.Types.Select(DocumentTypeResponse.From).ToList()
        };
    }
}

public sealed record DocumentTypeResponse
{
    public required string Code { get; init; }
    public required string Label { get; init; }
    // null for OTHER: its number is free text.
    public required string? Pattern { get; init; }
    public required string Format { get; init; }
    public required string? Example { get; init; }

    public static DocumentTypeResponse From(DocumentTypeRule rule)
    {
        return new DocumentTypeResponse
        {
            Code = rule.Code,
            Label = rule.Label,
            Pattern = rule.Pattern,
            Format = rule.Format,
            Example = rule.Example
        };
    }
}
