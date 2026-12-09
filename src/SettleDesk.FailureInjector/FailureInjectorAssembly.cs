using System.Reflection;

namespace SettleDesk.FailureInjector;

/// <summary>Stable handle on this assembly for DI scanning and architecture tests.</summary>
public static class FailureInjectorAssembly
{
    public static Assembly Reference => typeof(FailureInjectorAssembly).Assembly;
}
