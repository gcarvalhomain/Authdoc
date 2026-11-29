using Authdoc.Validators;

namespace Authdoc.Tests;

public class DocumentFileTests
{
    [Fact]
    public void DetectContentType_WithPdfSignature_ReturnsPdf()
    {
        // Act
        var type = DocumentFile.DetectContentType("%PDF-1.7\n"u8);

        // Assert
        Assert.Equal("application/pdf", type);
    }

    [Fact]
    public void DetectContentType_WithPngSignature_ReturnsPng()
    {
        // Act
        var type = DocumentFile.DetectContentType([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00]);

        // Assert
        Assert.Equal("image/png", type);
    }

    [Fact]
    public void DetectContentType_WithJpegSignature_ReturnsJpeg()
    {
        // Act
        var type = DocumentFile.DetectContentType([0xFF, 0xD8, 0xFF, 0xE0, 0x00]);

        // Assert
        Assert.Equal("image/jpeg", type);
    }

    [Fact]
    public void DetectContentType_WithOtherBytes_ReturnsNull()
    {
        // Act: "MZ" is the start of a Windows program (.exe).
        var type = DocumentFile.DetectContentType("MZ\u0090\0\u0003\0\0\0"u8);

        // Assert
        Assert.Null(type);
    }

    [Fact]
    public void DetectContentType_WithHeaderShorterThanSignature_ReturnsNull()
    {
        // Act
        var type = DocumentFile.DetectContentType("%PD"u8);

        // Assert
        Assert.Null(type);
    }

    [Theory]
    [InlineData(@"C:\fakepath\scan.pdf", "scan.pdf")]
    [InlineData("../../x.pdf", "x.pdf")]
    [InlineData("  passport.pdf  ", "passport.pdf")]
    [InlineData("pass\u0000port\u001F.pdf", "passport.pdf")]
    public void CleanFileName_WithPathOrControlCharacters_KeepsOnlyTheName(string name, string expected)
    {
        // Act
        var clean = DocumentFile.CleanFileName(name, "application/pdf");

        // Assert
        Assert.Equal(expected, clean);
    }

    [Theory]
    [InlineData(null, "application/pdf", "document.pdf")]
    [InlineData("   ", "image/png", "document.png")]
    [InlineData("folder/", "image/jpeg", "document.jpg")]
    public void CleanFileName_WithoutName_UsesDocumentAndTheExtensionOfTheType(string? name, string contentType, string expected)
    {
        // Act
        var clean = DocumentFile.CleanFileName(name, contentType);

        // Assert
        Assert.Equal(expected, clean);
    }

    [Fact]
    public void CleanFileName_WithLongName_CutsTo255AndKeepsTheExtension()
    {
        // Act
        var clean = DocumentFile.CleanFileName(new string('a', 300) + ".pdf", "application/pdf");

        // Assert
        Assert.Equal(255, clean.Length);
        Assert.EndsWith(".pdf", clean);
    }
}
