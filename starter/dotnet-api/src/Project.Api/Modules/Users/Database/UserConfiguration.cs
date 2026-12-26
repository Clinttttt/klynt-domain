using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Project.Api.Modules.Users.Contracts;
using Project.Api.Modules.Users.Domain.Users;

namespace Project.Api.Modules.Users.Database;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> user)
    {
        user.ToTable("users", "users", table =>
            table.HasCheckConstraint("ck_users_role", $"role IN ('{Roles.User}', '{Roles.Admin}')"));
        user.Property(u => u.Id).ValueGeneratedNever();
        user.HasIndex(u => u.Username).IsUnique();
    }
}
