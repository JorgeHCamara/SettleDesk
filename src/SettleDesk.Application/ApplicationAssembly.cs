using System.Reflection;

namespace SettleDesk.Application;

/// <summary>Stable handle on this assembly for DI scanning and architecture tests.</summary>
public static class ApplicationAssembly
{
    public static Assembly Reference => typeof(ApplicationAssembly).Assembly;
}
