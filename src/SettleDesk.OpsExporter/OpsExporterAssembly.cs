using System.Reflection;

namespace SettleDesk.OpsExporter;

/// <summary>Stable handle on this assembly for DI scanning and architecture tests.</summary>
public static class OpsExporterAssembly
{
    public static Assembly Reference => typeof(OpsExporterAssembly).Assembly;
}
