using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Project.Api.Modules.Accounts.Domain;

namespace Project.Api.Modules.Accounts.Data;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> account)
    {
        account.Property(a => a.Id).ValueGeneratedNever();   // UUID v7 from BaseEntity
        account.ToTable(table => table.HasCheckConstraint("ck_accounts_role", $"role IN ('{Roles.User}', '{Roles.Admin}')"));
        account.HasIndex(a => a.Username).IsUnique();
    }
}

internal sealed class AccountSessionConfiguration : IEntityTypeConfiguration<AccountSession>
{
    public void Configure(EntityTypeBuilder<AccountSession> session)
    {
        session.Property(s => s.Id).ValueGeneratedNever();
        session.HasOne(s => s.Account).WithMany().HasForeignKey(s => s.AccountId);
    }
}
