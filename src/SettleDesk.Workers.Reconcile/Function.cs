using Amazon.Lambda.Core;
using Amazon.Lambda.Serialization.SystemTextJson;
using Microsoft.Extensions.DependencyInjection;
using SettleDesk.Application.Observability;
using SettleDesk.Application.Reconciliation;
using SettleDesk.Contracts.Reconciliation;

[assembly: LambdaSerializer(typeof(DefaultLambdaJsonSerializer))]

namespace SettleDesk.Workers.Reconcile;

/// <summary>
/// The task of the reconciliation state machine. One function, three actions: "reconcile"
/// compares and saves the findings, "report" makes the report final, "fail" records why a
/// run stopped. Handler string:
/// SettleDesk.Workers.Reconcile::SettleDesk.Workers.Reconcile.Function::HandleAsync
/// </summary>
public sealed class Function(IServiceProvider services)
{
    private readonly IMetrics _metrics = services.GetRequiredService<IMetrics>();

    /// <summary>Used by the Lambda runtime.</summary>
    public Function()
        : this(Startup.BuildServices())
    {
    }

    public async Task<ReconcileResponse> HandleAsync(ReconcileRequest request, ILambdaContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (string.IsNullOrWhiteSpace(request.RunId))
        {
            throw new ArgumentException("runId is required. The state machine sends the execution name.", nameof(request));
        }

        // Stop a little before the function's own limit, so the state machine sees an error
        // it can retry or record instead of a killed invocation.
        using var deadline = new CancellationTokenSource(
            context.RemainingTime > TimeSpan.FromSeconds(4) ? context.RemainingTime - TimeSpan.FromSeconds(2) : context.RemainingTime);
        await using var scope = services.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<ReconciliationRunner>();

        try
        {
            return request.Action?.Trim().ToUpperInvariant() switch
            {
                "RECONCILE" => await runner.ReconcileAsync(request.RunId, deadline.Token),
                "REPORT" => await runner.ReportAsync(request.RunId, deadline.Token),
                "FAIL" => await runner.FailAsync(request.RunId, request.Error, request.Cause, deadline.Token),
                _ => throw new ArgumentException(
                    $"Unknown action '{request.Action}'. Use reconcile, report or fail.", nameof(request)),
            };
        }
        finally
        {
            _metrics.Flush();
        }
    }
}
