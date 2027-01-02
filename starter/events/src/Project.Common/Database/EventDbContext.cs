using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Project.Common.Domain;
using Project.Common.Inbox;
using Project.Common.Outbox;

namespace Project.Common.Database;

public abstract class EventDbContext(DbContextOptions options, string schema) : ModuleDbContext(options, schema)
{
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        AddEventsToOutbox();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        AddEventsToOutbox();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public Task<OutboxMessage?> ClaimNextAsync(
        IReadOnlyCollection<string> names, DateTimeOffset now, CancellationToken cancellationToken)
    {
        string sql = $$"""
            SELECT * FROM {{Model.GetDefaultSchema()}}.outbox_messages
            WHERE processed_at IS NULL AND attempts < {0} AND next_attempt_at <= {1} AND name = ANY({2})
            ORDER BY id LIMIT 1 FOR UPDATE SKIP LOCKED
            """;
        return OutboxMessages
            .FromSql(FormattableStringFactory.Create(sql, OutboxMessage.MaxAttempts, now, names.ToArray()))
            .AsAsyncEnumerable()
            .FirstOrDefaultAsync(cancellationToken)
            .AsTask();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<OutboxMessage>(ConfigureOutbox);
        modelBuilder.Entity<InboxMessage>(ConfigureInbox);
    }

    private static void ConfigureOutbox(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages");
        builder.HasKey(message => message.Id);
        builder.Property(message => message.Id).ValueGeneratedNever();
        builder.Property(message => message.Content).HasColumnType("jsonb");
        builder.Property(message => message.NextAttemptAt).HasDefaultValueSql("now()");
        builder.HasIndex(message => message.Id)
            .HasDatabaseName("ix_outbox_messages_waiting")
            .HasFilter("processed_at IS NULL");
    }

    private static void ConfigureInbox(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable("inbox_messages");
        builder.HasKey(message => new { message.EventId, message.Handler });
    }

    private void AddEventsToOutbox()
    {
        DomainEvent[] events = ChangeTracker.Entries<Entity>()
            .SelectMany(entry => entry.Entity.GetDomainEvents())
            .ToArray();
        foreach (DomainEvent domainEvent in events)
        {
            if (OutboxMessages.Local.FindEntry(domainEvent.Id) is null)
            {
                OutboxMessages.Add(OutboxMessage.Create(domainEvent));
            }
        }
    }
}
