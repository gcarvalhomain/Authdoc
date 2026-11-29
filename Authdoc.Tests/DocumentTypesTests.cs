using Authdoc.Models;

namespace Authdoc.Tests;

public class DocumentTypesTests
{
    [Fact]
    public void Countries_InContractOrder_AreBrazilPortugalSpain()
    {
        // Act
        var codes = DocumentTypes.Countries.Select(country => country.Code);

        // Assert
        Assert.Equal(["BR", "PT", "ES"], codes);
    }

    [Fact]
    public void Types_OfEachCountry_EndWithOther()
    {
        // Act
        var lastTypes = DocumentTypes.Countries.Select(country => country.Types[^1]).ToList();

        // Assert
        Assert.All(lastTypes, type =>
        {
            Assert.Equal(DocumentTypes.Other, type.Code);
            Assert.Null(type.Pattern);
            Assert.Null(type.Example);
        });
    }

    // Every type of the contract with a pattern, and its example number.
    public static TheoryData<string, string, string> ExampleOfEachType => new()
    {
        { "BR", "CPF", "12345678909" },
        { "BR", "RG", "12345678X" },
        { "BR", "CNH", "01234567890" },
        { "BR", "PASSPORT", "FZ123456" },
        { "BR", "VOTER_ID", "123456789012" },
        { "PT", "CITIZEN_CARD", "123456789ZZ1" },
        { "PT", "NIF", "123456789" },
        { "PT", "PASSPORT", "P123456" },
        { "PT", "SOCIAL_SECURITY", "12345678901" },
        { "ES", "DNI", "12345678Z" },
        { "ES", "NIE", "X1234567L" },
        { "ES", "PASSPORT", "PAA123456" },
        { "ES", "SOCIAL_SECURITY", "281234567890" }
    };

    [Theory]
    [MemberData(nameof(ExampleOfEachType))]
    public void Matches_WithTheExampleOfEachType_ReturnsTrue(string country, string type, string example)
    {
        // Arrange
        var rule = DocumentTypes.FindType(country, type);

        // Act
        var matches = rule!.Matches(example);

        // Assert
        Assert.True(matches);
        Assert.Equal(example, rule.Example);
    }

    [Theory]
    [InlineData("ES", "DNI", "ABCDEFGHI")]
    [InlineData("BR", "CPF", "1234567890")]
    [InlineData("PT", "PASSPORT", "PP123456")]
    public void Matches_WithWrongShape_ReturnsFalse(string country, string type, string number)
    {
        // Arrange
        var rule = DocumentTypes.FindType(country, type);

        // Act
        var matches = rule!.Matches(number);

        // Assert
        Assert.False(matches);
    }

    [Fact]
    public void FindType_WithTypeOfAnotherCountry_ReturnsNull()
    {
        // Act
        var rule = DocumentTypes.FindType("BR", "DNI");

        // Assert
        Assert.Null(rule);
    }

    [Fact]
    public void FindType_WithPassport_ReturnsTheRuleOfThatCountry()
    {
        // Act
        var brazilian = DocumentTypes.FindType("BR", "PASSPORT");
        var spanish = DocumentTypes.FindType("ES", "PASSPORT");

        // Assert
        Assert.Equal("^[A-Z]{2}[0-9]{6}$", brazilian!.Pattern);
        Assert.Equal("^[A-Z]{3}[0-9]{6}$", spanish!.Pattern);
    }

    [Fact]
    public void FindCountry_WithUnknownCode_ReturnsNull()
    {
        // Act
        var country = DocumentTypes.FindCountry("FR");

        // Assert
        Assert.Null(country);
    }
}
