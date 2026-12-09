using System.Reflection;

namespace SettleDesk.Workers.Match;

/// <summary>Stable handle on this assembly for DI scanning and architecture tests.</summary>
public static class WorkersMatchAssembly
{
    public static Assembly Reference => typeof(WorkersMatchAssembly).Assembly;
}
