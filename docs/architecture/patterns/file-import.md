# Large file import

A person uploads a file of thousands to millions of rows, and the system validates and stores them. Choosing this shape: [Architecture](../system-design.md), Problem shapes. Endpoints, modules and tests otherwise follow [.NET API](../backend/dotnet-api.md).

## Default shape

One module, `Modules/Imports`, inside the API:

1. **Upload**, `POST /api/imports`. The endpoint streams the request body to the import folder: configured, outside the app's folder, without execute permission. The file is named by the import id, never by the client's file name. The endpoint checks the extension, raises the body size limit for this endpoint only (`IHttpMaxRequestBodySizeFeature`, before reading the body), and computes SHA-256 while streaming. It inserts an `imports` row (`Queued`, uploader, hash, size) and returns 202 with `Location: /api/imports/{id}`. A unique index on uploader and hash turns the same file sent twice into 409.
2. **Worker.** A `BackgroundService` claims the oldest queued import with `FOR UPDATE SKIP LOCKED`, marks it `Running`, and works in its own DI scope. At startup it returns `Running` imports to `Queued`; step 3's transaction makes the rerun safe.
3. **Validate and stage in one pass and one transaction.** CsvHelper reads the file record by record: a quoted field can hold a line break, so one record can span several lines. Each row maps to a record that the slice's FluentValidation validator checks. Valid rows go to a temporary staging table through Npgsql binary COPY (`BeginBinaryImportAsync`, then always `CompleteAsync`; without it the COPY is discarded). Errors collect as row number, column and message; keep the first 1,000 and count the rest. Run the transaction inside `db.Database.CreateExecutionStrategy().ExecuteAsync(...)` and open the file inside it: the starter retries after a database restart, and a retry starts the file over.
4. **All or nothing.** Any error: roll back, mark the import `Failed`, and save the errors to `import_errors`. No error: `INSERT ... SELECT` from staging into the real table, commit, and mark it `Completed` with counts. Delete the file either way.
5. **Status**, `GET /api/imports/{id}`: status, counts and the first errors, for the uploader and admins; anyone else gets 404.

Memory stays flat whatever the file size, the upload request ends in seconds, a crash leaves nothing half-written, and a retry cannot import the same file twice.

## Choose another when

| Situation | Change |
| --- | --- |
| Files stay under about 10 MB and the person waits for the result | import inside the request, in one handler: the normal API shape |
| The source routinely sends a few bad rows and the owner accepts partial imports | import the valid rows and report the rest; record the decision in the ADR |
| The API runs on more than one instance | upload to blob storage instead of the local folder |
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
- Another user's import id: 404.

Architecture tests: the upload endpoint references neither CsvHelper nor the staging code, and only the worker uses COPY.

## Record it

The plan names this shape in the project's first ADR ([template](../../../templates/docs/adr.md)): the problem, this shape, the "choose another" rows that did not apply and why, and the consequences.
