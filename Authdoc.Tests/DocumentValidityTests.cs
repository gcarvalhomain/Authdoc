using Authdoc.Models;

namespace Authdoc.Tests;

public class DocumentValidityTests
{
    // A fixed "today", so the tests do not depend on the day they run.
    private static readonly DateOnly Today = new(2026, 11, 29);

    [Fact]
    public void Calculate_WithoutExpiry_ReturnsValid()
    {
        // Act
        var status = DocumentValidity.Calculate(null, Today);

        // Assert
        Assert.Equal(DocumentStatus.Valid, status);
    }

    [Fact]
    public void Calculate_ExpiringIn31Days_ReturnsValid()
    {
        // Act
        var status = DocumentValidity.Calculate(Today.AddDays(31), Today);

        // Assert
        Assert.Equal(DocumentStatus.Valid, status);
    }

    [Fact]
    public void Calculate_ExpiringIn30Days_ReturnsExpiringSoon()
    {
        // Act
        var status = DocumentValidity.Calculate(Today.AddDays(30), Today);

        // Assert
        Assert.Equal(DocumentStatus.ExpiringSoon, status);
    }

    [Fact]
    public void Calculate_ExpiringToday_ReturnsExpiringSoon()
    {
        // Act
        var status = DocumentValidity.Calculate(Today, Today);

        // Assert
        Assert.Equal(DocumentStatus.ExpiringSoon, status);
    }

    [Fact]
    public void Calculate_ExpiredYesterday_ReturnsExpired()
    {
        // Act
        var status = DocumentValidity.Calculate(Today.AddDays(-1), Today);

        // Assert
        Assert.Equal(DocumentStatus.Expired, status);
    }
}
