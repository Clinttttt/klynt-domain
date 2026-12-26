using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Project.Api.Modules.Users.Domain.Users;

namespace Project.Api.Modules.Users.Database;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> refreshToken)
    {
        refreshToken.ToTable("refresh_tokens", "users");
        refreshToken.Property(r => r.Id).ValueGeneratedNever();
        refreshToken.Property(r => r.TokenHash).IsConcurrencyToken();
        refreshToken.HasIndex(r => r.TokenHash).IsUnique();
        refreshToken.HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId);
    }
}
