using System.Reflection;

namespace SettleDesk.Workers.Reconcile;

/// <summary>Stable handle on this assembly for DI scanning and architecture tests.</summary>
public static class WorkersReconcileAssembly
{
    public static Assembly Reference => typeof(WorkersReconcileAssembly).Assembly;
}
