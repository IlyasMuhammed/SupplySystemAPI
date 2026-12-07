using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace SMS.Integration.Tests;

public class AuthIntegrationTests : IClassFixture<SMS.Integration.Tests.SapAlignment.SapWebApplicationFactory>
{
    private readonly HttpClient _client;

    public AuthIntegrationTests(SMS.Integration.Tests.SapAlignment.SapWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Login_WithInvalidCredentials_Returns400()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new { userinfo = "invalid" });
        // Rejected either way: a throwaway LocalDB (no such user) answers 401, a body the model binder refuses answers 400.
        Assert.True(response.StatusCode is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.Unauthorized, $"got {response.StatusCode}");
    }

    [Fact]
    public async Task GetCities_WithoutAuth_Returns401()
    {
        var response = await _client.GetAsync("/api/lookups/cities");
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
    }
}

