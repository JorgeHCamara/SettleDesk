using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using SettleDesk.Api.Auth;
using SettleDesk.Contracts.Auth;
using SettleDesk.Contracts.Trade;
using SettleDesk.Infrastructure.Persistence.Seed;

namespace SettleDesk.Integration.Tests;

/// <summary>The real API pipeline (auth, routing, EF Core) against the SQL Server container.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class ApiTests : IDisposable
{
    private readonly WebApplicationFactory<JwtOptions> _factory;
    private readonly HttpClient _client;

    public ApiTests(SqlServerFixture sql)
    {
        _factory = new WebApplicationFactory<JwtOptions>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Database:Provider", "SqlServer");
            builder.UseSetting("Database:ConnectionString", sql.ConnectionString);
        });
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Metrics_are_scraped_without_a_token_and_show_request_durations_by_route()
    {
        (await _client.GetAsync("/api/contracts", TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var response = await _client.GetAsync("/metrics", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Should().Contain("http_server_request_duration_seconds_bucket");
        body.Should().MatchRegex("http_server_request_duration_seconds_count\\{[^}]*http_response_status_code=\"401\"[^}]*http_route=\"/api/contracts\"");
    }

    private async Task<LoginResponse> LoginAsync(string email)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(email, SqlServerFixture.SeedPassword), TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<LoginResponse>(TestContext.Current.CancellationToken))!;
    }

    private HttpRequestMessage Authorized(string url, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    [InlineData("/api/health/live")]
    [InlineData("/api/health/ready")]
    public async Task Health_endpoints_are_open_and_healthy(string url)
    {
        var response = await _client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_seeded_analyst_can_log_in_and_see_CTR_1042()
    {
        var login = await LoginAsync(SeedData.AnalystEmail);
        login.User.Role.Should().Be("Analyst");
        login.User.DisplayName.Should().Be("Marcus Bell");

        var response = await _client.SendAsync(Authorized("/api/contracts", login.AccessToken), TestContext.Current.CancellationToken);
        var contracts = await response.Content.ReadFromJsonAsync<List<ContractDto>>(TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var ctr1042 = contracts!.Single(c => c.Reference == "CTR-1042");
        ctr1042.TotalValue.Should().Be(288_000.00m);
        ctr1042.Currency.Should().Be("CAD");
        ctr1042.Buyer.Should().Be("Harbour and Grain Terminals Ltd.");
        ctr1042.Seller.Should().Be("Wascana Plains Grain Co-operative");
    }

    [Theory]
    [InlineData("liam@bluewater.test")]
    [InlineData("priya@northshore.test")]
    [InlineData("sofia@harbourandgrain.test")]
    [InlineData("marcus@settledesk.test")]
    [InlineData("ana@settledesk.test")]
    public async Task Every_seeded_role_can_read_deliveries(string email)
    {
        var login = await LoginAsync(email);

        var response = await _client.SendAsync(Authorized("/api/deliveries", login.AccessToken), TestContext.Current.CancellationToken);
        var deliveries = await response.Content.ReadFromJsonAsync<List<DeliveryDto>>(TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        deliveries.Should().Contain(d => d.ContractReference == "CTR-1042" && d.Status == "Pending" && d.Unit == "tonne");
    }

    [Theory]
    [InlineData("/api/contracts")]
    [InlineData("/api/deliveries")]
    [InlineData("/api/auth/verify")]
    public async Task Protected_routes_reject_requests_without_a_token(string url)
    {
        var response = await _client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_tampered_token_is_rejected()
    {
        var login = await LoginAsync(SeedData.AnalystEmail);

        var response = await _client.SendAsync(
            Authorized("/api/contracts", login.AccessToken[..^4] + "AAAA"), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_wrong_password_returns_401_problem_details()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(SeedData.AnalystEmail, "wrong-password"), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task A_malformed_login_returns_400_validation_problem_details()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest("not-an-email", ""), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("Email").And.Contain("Password");
    }

    [Fact]
    public async Task Verify_returns_identity_headers_for_a_valid_token()
    {
        var login = await LoginAsync(SeedData.AnalystEmail);

        var response = await _client.SendAsync(Authorized("/api/auth/verify", login.AccessToken), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("X-User-Role").Should().Equal("Analyst");
    }

    [Fact]
    public async Task The_OpenAPI_document_lists_the_routes()
    {
        var document = await _client.GetStringAsync("/api/openapi/v1.json", TestContext.Current.CancellationToken);

        document.Should().Contain("/api/auth/login").And.Contain("/api/contracts").And.Contain("/api/deliveries");
    }
}
