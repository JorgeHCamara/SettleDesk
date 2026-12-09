using System.Reflection;

namespace SettleDesk.Api;

/// <summary>Stable handle on this assembly for DI scanning and architecture tests.</summary>
public static class ApiAssembly
{
    public static Assembly Reference => typeof(ApiAssembly).Assembly;
}
