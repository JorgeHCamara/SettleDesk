using System.Reflection;

namespace SettleDesk.Workers.Extract;

/// <summary>Stable handle on this assembly for DI scanning and architecture tests.</summary>
public static class WorkersExtractAssembly
{
    public static Assembly Reference => typeof(WorkersExtractAssembly).Assembly;
}
