using System.Reflection;
using SettleDesk.Api;
using SettleDesk.Contracts;
using SettleDesk.FailureInjector;
using SettleDesk.Infrastructure;
using SettleDesk.OpsExporter;
using SettleDesk.Workers.Extract;
using SettleDesk.Workers.Match;
using SettleDesk.Workers.Reconcile;

namespace SettleDesk.Integration.Tests;

/// <summary>
/// Phase 0 guard rails. Testcontainers-backed tests arrive in Phase 1.
/// </summary>
public class SolutionStructureTests
{
    private static readonly Assembly[] EntryPoints =
    [
        ApiAssembly.Reference,
        WorkersExtractAssembly.Reference,
        WorkersMatchAssembly.Reference,
        WorkersReconcileAssembly.Reference,
        OpsExporterAssembly.Reference,
        FailureInjectorAssembly.Reference,
    ];

    private static IEnumerable<string> SettleDeskReferences(Assembly assembly) =>
        assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(name => name.StartsWith("SettleDesk.", StringComparison.Ordinal));

    [Fact]
    public void Contracts_does_not_reference_any_other_SettleDesk_assembly()
    {
        SettleDeskReferences(ContractsAssembly.Reference).Should().BeEmpty();
    }

    [Fact]
    public void Infrastructure_does_not_reference_entry_points()
    {
        var entryPointNames = EntryPoints.Select(a => a.GetName().Name!).ToList();

        SettleDeskReferences(InfrastructureAssembly.Reference)
            .Should().NotContain(name => entryPointNames.Contains(name));
    }

    [Fact]
    public void Entry_points_are_independent_deployable_units()
    {
        var entryPointNames = EntryPoints.Select(a => a.GetName().Name!).ToList();

        foreach (var entryPoint in EntryPoints)
        {
            SettleDeskReferences(entryPoint)
                .Should().NotContain(
                    name => entryPointNames.Contains(name),
                    $"{entryPoint.GetName().Name} must not depend on another entry point");
        }
    }
}
