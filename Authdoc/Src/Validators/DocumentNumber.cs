using System.Text;
using Authdoc.Models;

namespace Authdoc.Validators;

public static class DocumentNumber
{
    // The characters people type to format a number, like "123.456.789-09".
    private const string Separators = " .-/";

    // Turns a typed number into the form that is saved and checked against the pattern.
    // - OTHER: only trimmed, because its number is free text.
    // - Any other type: separators removed and letters in upper case,
    //   so "123.456.789-09" becomes "12345678909" and "fz 123456" becomes "FZ123456".
    public static string Normalize(string type, string? number)
    {
        if (number is null)
        {
            return string.Empty;
        }

        if (type == DocumentTypes.Other)
        {
            return number.Trim();
        }

        return RemoveSeparators(number);
    }

    // Separators removed and letters in upper case: the saved form of every number but OTHER.
    // The document search uses it too, so a number typed as printed on the card still matches.
    public static string RemoveSeparators(string number)
    {
        var clean = new StringBuilder(number.Length);
        foreach (var character in number)
        {
            if (!Separators.Contains(character))
            {
                clean.Append(char.ToUpperInvariant(character));
            }
        }

        return clean.ToString();
    }
}
