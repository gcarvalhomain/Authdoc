using System.Net;
using System.Net.Http.Json;
using Authdoc.Application.DTOs;
using Authdoc.Responses;

namespace Authdoc.Tests.Integration;

public class DocumentTypesEndpointTests : IClassFixture<AuthdocApiFactory>
{
    private readonly AuthdocApiFactory _factory;

    public DocumentTypesEndpointTests(AuthdocApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetDocumentTypes_WithToken_ReturnsThreeCountriesInOrder()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("types-countries@gmail.com");

        // Act
        var response = await client.GetAsync("/api/document-types");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<DocumentTypesResponse>();
        Assert.Equal(["BR", "PT", "ES"], body!.Countries.Select(country => country.Code));
        Assert.Equal(["Brazil", "Portugal", "Spain"], body.Countries.Select(country => country.Name));
        Assert.Equal([6, 5, 5], body.Countries.Select(country => country.Types.Count));
    }

    [Fact]
    public async Task GetDocumentTypes_WithToken_ReturnsRuleOfBrazilianCpf()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("types-cpf@gmail.com");

        // Act
        var body = await client.GetFromJsonAsync<DocumentTypesResponse>("/api/document-types");

        // Assert
        var cpf = body!.Countries[0].Types[0];
        Assert.Equal("CPF", cpf.Code);
        Assert.Equal("CPF", cpf.Label);
        Assert.Equal("^[0-9]{11}$", cpf.Pattern);
        Assert.Equal("11 digits", cpf.Format);
        Assert.Equal("12345678909", cpf.Example);
    }

    [Fact]
    public async Task GetDocumentTypes_WithToken_ReturnsOtherWithoutPattern()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("types-other@gmail.com");

        // Act
        var json = await client.GetStringAsync("/api/document-types");
        var body = System.Text.Json.JsonSerializer.Deserialize<DocumentTypesResponse>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));

        // Assert
        Assert.All(body!.Countries, country =>
        {
            var last = country.Types[^1];
            Assert.Equal("OTHER", last.Code);
            Assert.Null(last.Pattern);
            Assert.Null(last.Example);
        });
        // The frontend reads "pattern": null, so the property must be in the JSON.
        Assert.Contains("\"pattern\":null", json);
    }

    [Fact]
    public async Task GetDocumentTypes_WithoutToken_Returns401Unauthorized()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.GetAsync("/api/document-types");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("UNAUTHORIZED", error!.Code);
    }
}
