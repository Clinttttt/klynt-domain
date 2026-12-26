using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Project.Api.Modules.Accounts.Contracts;
using Project.Api.Modules.Accounts.Domain.Accounts;

namespace Project.Api.Modules.Accounts.Database;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> account)
    {
        account.ToTable("accounts", "accounts", table =>
            table.HasCheckConstraint("ck_accounts_role", $"role IN ('{Roles.User}', '{Roles.Admin}')"));
        account.Property(a => a.Id).ValueGeneratedNever();
        account.HasIndex(a => a.Username).IsUnique();
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> refreshToken)
    {
        refreshToken.ToTable("refresh_tokens", "accounts");
        refreshToken.Property(r => r.Id).ValueGeneratedNever();
        refreshToken.Property(r => r.TokenHash).IsConcurrencyToken();
        refreshToken.HasIndex(r => r.TokenHash).IsUnique();
        refreshToken.HasOne(r => r.Account).WithMany().HasForeignKey(r => r.AccountId);
    }
}
