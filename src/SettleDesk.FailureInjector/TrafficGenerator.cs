using System.Net.Http.Headers;
using System.Net.Http.Json;
using SettleDesk.Application.Lab;
using SettleDesk.Contracts.Auth;

namespace SettleDesk.FailureInjector;

/// <summary>What the traffic generator is doing, for the state endpoint.</summary>
public sealed class TrafficState
{
    private long _requests;

    public bool Running { get; set; }

    public string? LastError { get; set; }

    public long Requests => Interlocked.Read(ref _requests);

    public void Count() => Interlocked.Increment(ref _requests);
}

/// <summary>
/// A slow query or a broken release is only seen when somebody calls the API. While one of
/// those two practice failures is on, this signs in as the operator and reads the invoice
/// list a few times per second, so the latency and error-rate alerts have requests to measure.
/// It does nothing while they are off.
/// </summary>
public sealed partial class TrafficGenerator(
    ILabFlags flags,
    IHttpClientFactory clients,
    IConfiguration configuration,
    TrafficState state,
    ILogger<TrafficGenerator> logger) : BackgroundService
{
    public const string ClientName = "api";

    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan IdlePause = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        string? token = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            var current = await flags.CurrentAsync(stoppingToken);
            var wanted = current.SlowSqlMilliseconds > 0 || current.ApiFault;
            if (wanted != state.Running)
            {
                state.Running = wanted;
                LogTraffic(logger, wanted ? "started" : "stopped");
            }

            if (!wanted)
            {
                await Task.Delay(IdlePause, stoppingToken);
                continue;
            }

#pragma warning disable CA1031 // A failed request is the point of the exercise; the loop goes on.
            try
            {
                var client = clients.CreateClient(ClientName);
                token ??= await SignInAsync(client, stoppingToken);

                using var request = new HttpRequestMessage(HttpMethod.Get, "/api/invoices");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var response = await client.SendAsync(request, stoppingToken);
                state.Count();
                state.LastError = null;
                if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                {
                    token = null;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                state.LastError = exception.Message;
            }
#pragma warning restore CA1031

            await Task.Delay(Pause, stoppingToken);
        }
    }

    private async Task<string> SignInAsync(HttpClient client, CancellationToken cancellationToken)
    {
        var email = configuration["Lab:TrafficEmail"] ?? "ana@settledesk.test";
        var password = configuration["Lab:TrafficPassword"]
            ?? throw new InvalidOperationException("Lab:TrafficPassword is not set, so the traffic generator cannot sign in.");
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), cancellationToken);
        response.EnsureSuccessStatusCode();
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(cancellationToken);
        return login?.AccessToken ?? throw new InvalidOperationException("The sign-in answer had no token.");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Synthetic API traffic {State}")]
    private static partial void LogTraffic(ILogger logger, string state);
}
