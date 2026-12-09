using SettleDesk.Application;

namespace SettleDesk.Application.Tests;

public class ApplicationDependencyTests
{
    private static readonly string[] Forbidden =
    [
        "SettleDesk.Infrastructure",
        "SettleDesk.Api",
        "SettleDesk.Workers",
        "Microsoft.AspNetCore",
        "Microsoft.EntityFrameworkCore",
        "AWSSDK",
        "Amazon",
    ];

    [Fact]
    public void Application_does_not_reference_outer_layers_or_infrastructure_frameworks()
    {
        var references = ApplicationAssembly.Reference
            .GetReferencedAssemblies()
            .Select(a => a.Name!)
            .ToList();

        references.Should().NotContain(
            name => Forbidden.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)),
            "dependencies point inward: Application may know Domain and Contracts only");
    }
}
