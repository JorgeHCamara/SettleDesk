using System.Reflection;

namespace SettleDesk.Domain;

/// <summary>Stable handle on this assembly for DI scanning and architecture tests.</summary>
public static class DomainAssembly
{
    public static Assembly Reference => typeof(DomainAssembly).Assembly;
}
