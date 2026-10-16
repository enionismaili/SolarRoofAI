using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SolarRoofAI.IntegrationTests;

// HTTP host/routing/authentication/model-binding integration, not database coverage.
public sealed class HttpPipelineTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    [Fact]
    public async Task RootReportsRunningApi()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SolarRoofAI.Api", body.GetProperty("name").GetString());
        Assert.Equal("running", body.GetProperty("status").GetString());
    }

    [Fact]
    public async Task LivenessWorksWithoutDatabaseOrAuthentication()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("incorrect-key")]
    public async Task AnalysesRequireValidApiKey(string? key)
    {
        using var client = _factory.CreateClient();
        if (key is not null) client.DefaultRequestHeaders.Add("X-API-Key", key);
        using var response = await client.GetAsync("/api/analyses");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(91, 21)]
    [InlineData(42, 181)]
    public async Task AuthenticatedInvalidCoordinatesAreRejectedBeforeDatabaseAccess(double latitude, double longitude)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-API-Key", ApiFactory.ApiKey);
        using var response = await client.PostAsJsonAsync("/api/analyses/", new { latitude, longitude });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(latitude > 90 ? "Latitude" : "Longitude", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task MalformedJsonIsRejectedByHttpBinding()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-API-Key", ApiFactory.ApiKey);
        using var content = new StringContent("{", System.Text.Encoding.UTF8, "application/json");
        using var response = await client.PostAsync("/api/analyses/", content);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    public void Dispose() => _factory.Dispose();
}
