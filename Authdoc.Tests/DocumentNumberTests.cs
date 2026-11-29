using Authdoc.Validators;

namespace Authdoc.Tests;

public class DocumentNumberTests
{
    [Theory]
    [InlineData("CPF", "123.456.789-09", "12345678909")]
    [InlineData("PASSPORT", " fz 123/456 ", "FZ123456")]
    public void Normalize_WithPunctuationAndLowercase_RemovesAndUppercases(string type, string number, string expected)
    {
        // Act
        var result = DocumentNumber.Normalize(type, number);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void Normalize_WithOther_OnlyTrims()
    {
        // Act
        var result = DocumentNumber.Normalize("OTHER", "  ab-12.3  ");

        // Assert
        Assert.Equal("ab-12.3", result);
    }

    [Fact]
    public void Normalize_WithNull_ReturnsEmpty()
    {
        // Act
        var result = DocumentNumber.Normalize("CPF", null);

        // Assert
        Assert.Equal(string.Empty, result);
    }
}
