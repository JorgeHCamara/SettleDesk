using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SettleDesk.Infrastructure.Persistence;

/// <summary>Used only by <c>dotnet ef</c> to build the model. It never opens a connection.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<SettleDeskDbContext>
{
    public SettleDeskDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SettleDeskDbContext>()
            .UseSqlServer("Server=design-time;Database=SettleDesk;Encrypt=false")
            .Options;
        return new SettleDeskDbContext(options);
    }
}
