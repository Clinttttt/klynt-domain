using Microsoft.EntityFrameworkCore;

namespace Project.Common.Database;

public abstract class ModuleDbContext(DbContextOptions options, string schema) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(schema);
        modelBuilder.ApplyConfigurationsFromAssembly(
            GetType().Assembly, configuration => configuration.Namespace == GetType().Namespace);
    }
}
