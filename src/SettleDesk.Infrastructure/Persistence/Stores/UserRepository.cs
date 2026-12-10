using Microsoft.EntityFrameworkCore;
using SettleDesk.Application.Auth;
using SettleDesk.Domain.Users;

namespace SettleDesk.Infrastructure.Persistence.Stores;

internal sealed class UserRepository(SettleDeskDbContext db) : IUserRepository
{
    public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);
}
