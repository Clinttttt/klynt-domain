using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Project.Api.Modules.Users.Contracts;
using Project.Api.Modules.Users.Domain.Users;

namespace Project.Api.Modules.Users.Database;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", table =>
            table.HasCheckConstraint("ck_users_role", $"role IN ('{Roles.User}', '{Roles.Admin}')"));
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.HasIndex(u => u.Username).IsUnique();
    }
}
