using Microsoft.EntityFrameworkCore;
using Project.Api.Domain.Common;
using Project.Api.Infrastructure.Persistence;
using Project.Api.Modules.Accounts.Domain;

namespace Project.Api.Modules.Accounts.Features.MakeAdmin;

// No endpoint: only someone with access to the server runs it, through Program.cs.
internal sealed record Command(string Username);

internal sealed class Handler(AppDbContext db)
{
    public async Task<Result> Handle(Command command, CancellationToken ct)
    {
        var username = Account.Normalize(command.Username);
        var account = await db.Accounts.SingleOrDefaultAsync(a => a.Username == username, ct);
        if (account is null) return AccountErrors.NotFound(username);

        account.MakeAdmin();
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
