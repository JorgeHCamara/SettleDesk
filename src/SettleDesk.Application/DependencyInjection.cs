using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SettleDesk.Application.Auth;
using SettleDesk.Application.Lab;
using SettleDesk.Application.Observability;
using SettleDesk.Application.Operations;
using SettleDesk.Application.Processing;
using SettleDesk.Application.Reconciliation;
using SettleDesk.Application.Settlement;
using SettleDesk.Application.Submissions;

namespace SettleDesk.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(ApplicationAssembly.Reference, includeInternalTypes: true);
        services.AddScoped<LoginHandler>();
        services.AddScoped<CreateSubmissionHandler>();
        services.AddScoped<DocumentStatusReader>();
        services.AddScoped<RealizeDeliveryHandler>();
        services.AddScoped<ResolveDiscrepancyHandler>();
        services.AddScoped<ReleaseInvoiceHandler>();
        services.AddScoped<OperatorActions>();

        // Practice failures are off unless the host registers a flag reader of its own (Lab:Enabled).
        services.TryAddSingleton<ILabFlags, NoLabFlags>();

        // Records to a meter and exports nowhere. A host that exports registers its own IMetrics first.
        services.TryAddSingleton<IMetrics>(_ => new MeterMetrics());
        return services;
    }

    /// <summary>
    /// The extract stage, for the worker that runs it. Call after <see cref="AddApplication"/>;
    /// the host also registers storage, ledger, publisher and an extractor.
    /// </summary>
    public static IServiceCollection AddExtractStage(this IServiceCollection services, PipelineOptions options)
    {
        services.AddSingleton(options);
        services.AddScoped<ExtractDocumentHandler>();
        return services;
    }

    /// <summary>
    /// The nightly reconciliation, for the worker that runs it. The host also registers the
    /// report store and the source of what a run compares.
    /// </summary>
    public static IServiceCollection AddReconciliation(this IServiceCollection services, Domain.Reconciliation.ReconciliationPolicy policy)
    {
        services.AddSingleton(policy);
        services.AddScoped<ReconciliationRunner>();
        return services;
    }

    /// <summary>
    /// The match stage, for the worker that runs it. The host also registers the ledger, the
    /// idempotency store, the settlement repository and the matching policy.
    /// </summary>
    public static IServiceCollection AddMatchStage(this IServiceCollection services, PipelineOptions options)
    {
        services.AddSingleton(options);
        services.AddScoped<MatchDocumentHandler>();
        return services;
    }
}
