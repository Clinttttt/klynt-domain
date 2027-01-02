using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Users.Domain.Users;
using Project.Common.Database;

namespace Project.Api.Modules.Users.Database;

internal sealed class UsersDbContext(DbContextOptions<UsersDbContext> options)
    : ModuleDbContext(options, Schemas.Users)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
}
