using SettleDesk.Domain;

namespace SettleDesk.Domain.Tests;

public class DomainDependencyTests
{
    [Fact]
    public void Domain_references_only_the_base_class_library()
    {
        var references = DomainAssembly.Reference
            .GetReferencedAssemblies()
            .Select(a => a.Name!)
            .ToList();

        references.Should().OnlyContain(
            name => name.StartsWith("System", StringComparison.Ordinal) || name == "netstandard",
            "the Domain layer must not depend on frameworks or on other SettleDesk layers");
    }
}
