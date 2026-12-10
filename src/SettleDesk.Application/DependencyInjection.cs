using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SettleDesk.Application.Auth;
using SettleDesk.Application.Processing;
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
}
