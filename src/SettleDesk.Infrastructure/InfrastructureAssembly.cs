using System.Reflection;

namespace SettleDesk.Infrastructure;

/// <summary>Stable handle on this assembly for DI scanning and architecture tests.</summary>
public static class InfrastructureAssembly
{
    public static Assembly Reference => typeof(InfrastructureAssembly).Assembly;
}
