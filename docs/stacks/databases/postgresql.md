# PostgreSQL

House choices and pitfalls for PostgreSQL. Examples use Npgsql and EF Core; the rules hold for Drizzle too (last section). Read the section that matches the task. EF Core usage (tracking, projections, `ExecuteUpdate`, concurrency exceptions) is in [.NET](../backend/dotnet.md), EF Core.

## Schema

- Names in snake_case: `options.UseNpgsql(...).UseSnakeCaseNamingConvention()` (EFCore.NamingConventions). Hand-written SQL then needs no quoted identifiers.
- Primary keys: UUID v7 created in the app, `Guid.CreateVersion7()` in the entity factory. Time-ordered, index-friendly, safe in URLs, independent of the PostgreSQL version.
- Timestamps: `timestamptz` only, written as UTC. Npgsql rejects a `DateTime` whose `Kind` is not `Utc` for `timestamptz`; use UTC `DateTime`, or `DateTimeOffset` with offset zero.
- Strings: `text`, with a check constraint when a length limit is a business rule.
- Money and exact quantities: `numeric(p, s)`. `real`, `double precision` and the `money` type are wrong for money.
- Columns are `NOT NULL` unless absence has a meaning.
- Status values: `text` plus a check constraint, or a lookup table. A PostgreSQL `enum` type is hard to change later.
- `jsonb` only for data that is genuinely schemaless (external payloads, settings); anything queried or joined gets real columns.

## Constraints and indexes

- Enforce rules in the database too: unique constraints for business uniqueness, foreign keys, check constraints for valid states. Application checks lose races; constraints do not.
- Index every foreign-key column. PostgreSQL does not create these automatically, and deletes on the parent scan the child table without one.
- Soft delete: make uniqueness ignore deleted rows with a partial unique index, `... WHERE deleted_at IS NULL`.
- Index for queries that actually run. Composite index order: equality columns first, then the range or sort column. Partial indexes for hot subsets (`WHERE status = 'pending'`).
- `ILIKE '%term%'` cannot use a B-tree index: use `pg_trgm` with a GIN index, or full-text search. User input in a pattern: escape `\`, `%` and `_`, then pass the escape character (`EF.Functions.ILike(column, pattern, "\\")`); otherwise a search for `%` matches every row.
- Translate a unique violation (SQLSTATE `23505`) into a 409 Conflict, not a 500.

## Queries

- Read the plan before and after a fix: `EXPLAIN (ANALYZE, BUFFERS)`. Find real slow queries with `pg_stat_statements`.
- Deep or large lists use keyset pagination (`WHERE (created_at, id) < (@lastCreatedAt, @lastId) ORDER BY created_at DESC, id DESC`); `OFFSET` reads and discards every skipped row.
- Select the columns the response needs; load related data in one query, not one query per row (N+1).

## Transactions and concurrency

- The default isolation is Read Committed: two requests can read the same row and the second write silently overwrites the first (lost update). Prevent it with the EF concurrency token (`Property<uint>("Version").IsRowVersion()` in the entity's configuration, which Npgsql maps to `xmin`; its migration adds no column), a conditional `UPDATE ... WHERE status = 'expected'`, or `SELECT ... FOR UPDATE`.
- Job queues and outbox relays claim rows with `FOR UPDATE SKIP LOCKED`. The lock ends at the commit, so a job holds it in the transaction that saves its result; otherwise a second worker can repeat the work ([Large file import](../../architecture/patterns/file-import.md)).
- Serializable isolation needs a retry of the whole transaction on SQLSTATE `40001`.
- With EF's `EnableRetryOnFailure`, an explicit transaction runs inside `db.Database.CreateExecutionStrategy().ExecuteAsync(...)`, so a retry repeats all of it; EF throws on a transaction started outside one. The .NET starter's `db.InTransactionAsync(...)` does this: it commits only when the work returns a success, and a second call inside the first joins it, so return the second one's failure. Load what you change inside the block: each run starts with an empty change tracker.
  - A repeat can happen after a commit whose answer was lost. Work that must happen once needs a key with a unique index: a request id from the client, or the event's id.
  - Read other modules before the block. Inside it, their context takes a second connection, and requests that each hold one and wait for another stop at a full pool.
- Keep transactions short: no HTTP calls, file I/O or user waits inside one. Two exceptions hold their claim: a job that reads its file, as in the import above, and an event handler that calls another system, with a timeout of a few seconds.

## Safe migrations

Assume the table has data and the app is running.

- Indexes on existing tables: `CREATE INDEX CONCURRENTLY` (Npgsql: `HasIndex(...).IsCreatedConcurrently()`); it cannot run inside a transaction. The .NET starter's architecture tests fail on a plain index on a table an earlier migration created.
- Set `lock_timeout` (for example `SET lock_timeout = '5s'`) so a migration waiting on a lock fails fast instead of queueing every query behind it.
- Adding a column: nullable, or with a constant default, is instant. A volatile default (`gen_random_uuid()`) rewrites the table.
- Adding `NOT NULL` or a foreign key to a large table: add the constraint `NOT VALID`, then `VALIDATE CONSTRAINT` in a separate step.
- Renaming or dropping a column or table: expand and contract, one release per row. A deploy migrates before it switches, and a rollback runs the previous release on the new schema, so each release must run on the schema of the next. Renaming `description` to `summary`:

  | Release | Migration | Code |
  | --- | --- | --- |
  | 1 | add `summary`, nullable | writes both, reads `description` |
  | 2 | copy `description` into `summary` (in batches on a large table) | writes both, reads `summary` |
  | 3 | none: stop mapping `description`; `migrations add` writes a `DropColumn` here, so empty its `Up()`. The column allows null | writes and reads `summary` |
  | 4 | drop `description` | as 3 |

  Rehearsed with `deploy.ps1`, a rollback and a roll-forward after each release; the same rename in one release fails after a rollback. The .NET starter's architecture tests stop releases 2 and 4 until the owner adds them to the approved list.
- Backfill large tables in batches of a few thousand rows, each its own transaction.
- A migration that has run anywhere shared is never edited; fix it with a new migration.

## Connections and operations

- Npgsql pools connections by default. The sum of `Max Pool Size` across all app instances must stay below the server's `max_connections`.
- Behind PgBouncer in transaction mode, session state does not survive between transactions: avoid `SET` without `LOCAL`, session advisory locks and `LISTEN`.
- Separate roles: the app's role reads and writes data; a migration role changes the schema; neither is a superuser.
- Connection strings live in user-secrets or a secret store. Production uses SSL.
- Backups count only when a restore has been tested. Use point-in-time recovery for production data.

## Testing

- Testcontainers with the same major version, image and extensions as production (`postgis/postgis` where PostGIS is used). A test on 18 proves nothing about a server on 16.
- Reset data between tests with Respawn; keep the schema and migrations real.

## PostGIS

- `geography` for real-world distances in metres; `geometry` for planar maths or when a projection is chosen. Store WGS 84 (SRID 4326) unless the domain requires another.
- Spatial filters need a GiST index. Use `ST_DWithin` for "within distance" (it can use the index); `ST_Distance(...) < x` cannot.

## Drizzle (TypeScript)

- Column names written out in snake_case: `timestamp("created_at", { withTimezone: true })`.
- UUID v7 from `v7()` in the `uuid` package, or `uuidv7()` as the column default once production runs PostgreSQL 18+.
- Shared and production databases change through SQL files from `drizzle-kit generate`, read before they run, applied by the project's migrate command. `drizzle-kit push` applies a diff with no file to review; keep it for local prototyping.
- Queries take values through the query builder or the `sql` template tag, which parameterizes them; `sql.raw()` with user input is an injection bug.
