# Large file import

A person uploads a file of thousands to millions of rows, and the system validates and stores them. Choosing this shape: [Architecture](../system-design.md), Problem shapes. Endpoints, modules and tests otherwise follow [.NET API](../backend/dotnet-api.md).

## Default shape

One module, `Modules/Imports`, inside the API:

1. **Upload**, `POST /api/imports`. The endpoint streams the request body to the import folder: configured, outside the app's folder, without execute permission. The file is named by the import id, never by the client's file name. The endpoint checks the extension, raises the body size limit for this endpoint only (`IHttpMaxRequestBodySizeFeature`, before reading the body), and computes SHA-256 while streaming. It inserts an `imports` row (`Queued`, uploader, hash, size) and returns 202 with `Location: /api/imports/{id}`. A unique index on uploader and hash turns the same file sent twice into 409.
2. **Worker.** A `TimedJob` ([.NET events](../backend/dotnet-events.md); the module list names it under "Later work") in `Features/Imports/`, every few seconds, claims the oldest `Queued` or `Running` import with `FOR UPDATE SKIP LOCKED`, marks it `Running`, commits, and works in its own DI scope. This lock ends at that commit, so it does not protect the work; step 3's lock does. Nothing resets `Running` imports at startup: a working import is locked, and one whose server died is not, so the next claim on any server takes it.
3. **Validate and stage in one pass and one transaction.** The transaction starts by locking the import until it ends: `SELECT ... WHERE id = @id AND status = 'Running' FOR UPDATE SKIP LOCKED`. No row means another worker has it or it is finished: stop. CsvHelper reads the file record by record: a quoted field can hold a line break, so one record can span several lines. Each row maps to a record that the slice's FluentValidation validator checks. Valid rows go to a temporary staging table through Npgsql binary COPY (`BeginBinaryImportAsync`, then always `CompleteAsync`; without it the COPY is discarded). Errors collect as row number, column and message; keep the first 1,000 and count the rest. Run each transaction inside `db.Database.CreateExecutionStrategy().ExecuteAsync(...)`, begin it with `db.ChangeTracker.Clear()`, and open the file inside it: the starter retries after a database restart, and a retry starts the file over.
4. **All or nothing, in that same transaction.** No error: `INSERT ... SELECT` from staging into the real table, and mark the import `Completed` with counts. Any error: skip the `INSERT`, save the errors to `import_errors`, and mark it `Failed`. Then commit.
   - Set the status with `ExecuteUpdateAsync`, in the module's `Database/`, where it is still `Running`, and require one row. A tracked entity keeps `Completed` from an attempt whose commit failed, so the retry sends no update and the file is imported again.
   - The database refuses the `INSERT`: roll back, then save `Failed` and the errors in a new transaction, under the same condition. No row means another worker finished the import: save nothing.
   - After the transaction, delete the file if the import is `Completed` or `Failed`. At startup, delete the files of finished imports, which a crash can leave behind.
5. **Status**, `GET /api/imports/{id}`: status, counts and the first errors, for the uploader and admins; anyone else gets 404.

Memory stays flat whatever the file size, the upload request ends in seconds, a crash leaves nothing half-written, and neither a retry nor a second server can import the same file twice. A server that loses its network keeps its lock until PostgreSQL notices, more than 2 hours by default; `SET LOCAL tcp_keepalives_idle`, `tcp_keepalives_interval` and `tcp_keepalives_count` in step 3's transaction shorten that.

## Choose another when

| Situation | Change |
| --- | --- |
| Files stay under about 10 MB and the person waits for the result | import inside the request, in one handler: the normal API shape |
| The source routinely sends a few bad rows and the owner accepts partial imports | import the valid rows and report the rest; record the decision in the ADR |
| The API runs on more than one instance | upload to blob storage instead of the local folder; the worker stays the same |
| Files arrive on a schedule from another system | a scheduled job feeds the same worker |
| Excel, JSON or XML | the same shape with that reader, which is a package the owner approves |

## Verify

Tests against real PostgreSQL, one per line:

- A generated file of 100,000 rows imports, and the row count matches.
- One bad row among good ones: `Failed`, the error names its row and column, and the real table is unchanged.
- The same file twice: the second upload gets 409.
- Over the size limit: 413, and nothing is stored.
- Cancelling the worker's token mid-import leaves the real table unchanged, and the next run completes the import.
- Quoted fields holding commas, quotes, line breaks and `%` arrive unchanged.
- A second worker starts and looks for work while the first one imports: the rows are stored once.
- The commit fails once and is retried, both before and after it reaches the database (a transaction interceptor throws): the rows are stored once, and the import is `Completed`.
- Another user's import id: 404.

Architecture tests: the upload endpoint references neither CsvHelper nor the staging code, and only the worker uses COPY.

## Record it

The plan names this shape in the project's first ADR ([template](../../../templates/docs/adr.md)): the problem, this shape, the "choose another" rows that did not apply and why, and the consequences.
