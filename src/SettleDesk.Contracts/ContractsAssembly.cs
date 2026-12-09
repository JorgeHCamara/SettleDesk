using System.Reflection;

namespace SettleDesk.Contracts;

/// <summary>Stable handle on this assembly for DI scanning and architecture tests.</summary>
public static class ContractsAssembly
{
    public static Assembly Reference => typeof(ContractsAssembly).Assembly;
}
