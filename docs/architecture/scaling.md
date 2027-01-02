# Scaling

Klynt fixes no user count. Each project writes its targets in `.klynt/project.md`, under Scale ([template](../../templates/docs/project.md)); "unknown, measure first" is a valid answer. Act on a measured signal that misses a target, never on a user count. The starter already limits sign-in attempts per address, which is needed at any size. This page covers what matters only under load.

## Signals

The API sends these when `OTEL_EXPORTER_OTLP_ENDPOINT` is set: `deploy.ps1` and `dev.ps1 start -Dashboard` print a dashboard's address; a host uses its own monitoring.

| Watch | Where | Act when |
| --- | --- | --- |
| p95 latency | `http.server.request.duration` | over the target |
| 5xx and 429 responses | `http.server.request.duration` by status; `aspnetcore.rate_limiting.requests` by result | over 1%, or rising |
| CPU and thread-pool queue | `dotnet.process.cpu.time`, `dotnet.thread_pool.queue.length` | CPU near 100%, or the queue keeps growing |
| Connection pool | `db.client.connection.count` against `db.client.connection.max`, `db.client.connection.npgsql.pending_requests` | requests wait for a connection |
| Database | CPU, `pg_stat_statements` (slow queries), `pg_stat_activity` (lock waits, connections against `max_connections`) | one query dominates, or locks queue |
| Growth | `pg_total_relation_size` per table and index, free disk | a table grows with no limit, or the disk fills within a month |

## Order of moves

1. Measure and find the bottleneck with the signals above.
2. Fix the code: a missing index, N+1 queries, fetching more than the response needs, a list with no limit ([PostgreSQL](../stacks/databases/postgresql.md), Queries).
3. Move to a bigger machine.
4. Add API servers, after [Before the second server](#before-the-second-server).
5. Cache the reads that are measured hot ([Code structure](code-structure.md), Add only when).
6. Database: the connection budget, then PgBouncer, then a read replica, then partitioning.
7. Spikes: queue the work (202 and a worker) or turn requests away with 503 and `Retry-After`; clients retry with backoff and jitter.
8. Split a module into its own service, last ([Architecture](system-design.md), Modules).

A known peak date (a sale, a launch, enrollment) is the one reason to prepare early: have step 7 ready and the capacity test passing at the expected peak before that date.

## Problems

| Problem | Signal | First response | Lasting fix | Prepare before |
| --- | --- | --- | --- | --- |
| Slow responses | p95 over the target | find the slow endpoint and its queries in the traces | step 2, then the next step in the order | the capacity test at the Peak target |
| Errors after a deploy | 5xx rise right after the release | roll back (`deploy.ps1 rollback`, or the previous revision) | a test that fails on the cause | the smoke test; migrations that only add |
| Database overloaded | database CPU, slow queries, lock waits | stop or slow the heaviest caller; cancel runaway queries | indexes and query fixes, then a bigger database, then a read replica for reads that may lag | `pg_stat_statements` on |
| No free connections | pending connection requests, timeouts | fewer API servers or a smaller pool, so the sum fits | PgBouncer in transaction mode ([PostgreSQL](../stacks/databases/postgresql.md), Connections and operations) | the pool budget in the second-server checklist |
| Sign-in burst or attack | 429 on sign-in, CPU high, many failed sign-ins | an edge limit (proxy or firewall) on `/api/users/login` and `/register` | keep the in-app limit. It counts per address, so guesses at one username from many addresses need the edge limit or MFA, as `project.md` requires | the edge limit, once hosting is chosen |
| Sudden spike | requests far over normal | let autoscale add servers; shed or queue the expensive work | queue the work (202 and a worker) | the spike test; for a known date, step 7 before it |
| Steady growth | the monthly comparison with the targets | none needed yet | the next step in the order of moves | compare the signals with `project.md` every month |
| Tables that keep growing | table size climbs month after month | delete what retention allows, in batches | a timed cleanup job, then partitioning by time | a retention rule in `project.md` for each growing table |
| Database restart or failover | `/health/ready` fails on every server at once; 5xx with SQLSTATE 57P01 or connection errors | wait: commands retry for about 4 seconds, then fail fast until the database is back | zone-redundant high availability when the uptime target needs it | the database restart row in the second-server checklist |
| A server is down | `/health/ready` fails; requests fail | restart it, or move traffic to the others | at least 2 servers when the uptime target needs it | the uptime target sets the minimum number of servers |
| Data loss | missing or wrong rows | stop writes to the damaged data | point-in-time restore to a new server, then copy back what was lost | `deploy.ps1 restore-test`, and a recovery time recorded against Data loss |

## Before the second server

The starter is set up for one server. Before a second one runs, each item passes its check. With `-Delivery`, `tests\two-servers\rehearse.ps1` runs every check except background jobs, which the starter has none of, on this PC: two servers behind a proxy on one database.

| Item | Check |
| --- | --- |
| Data Protection (CSRF) keys in shared storage, and one `Jwt:SecretKey` ([.NET sign-in](backend/dotnet-sign-in.md)) | sign in on server 1, then change something on server 2: no 400 or 401 |
| Forwarded headers | the sign-in limit counts the client's address, not the proxy's |
| Rate limits count per server | the effective limit is noted (per server times servers), or the limit moves to the edge |
| Pool budget | the sum of `Max Pool Size` across servers stays below `max_connections`, with room for migrations and admin. On each server, every module with events uses up to two connections in the background |
| Background jobs | each one is safe on many servers: the job's row stays locked (`FOR UPDATE SKIP LOCKED`) in the transaction that saves its result ([Large file import](patterns/file-import.md)), deletes that can run twice |
| Two versions at once | a rolling deploy runs the old and new release side by side: the old one serves on the new schema, and a rollback works with both servers up |
| Database restart | after a restart or failover, requests succeed on new connections: no 5xx once the database is back |

## Overload

- Autoscale on concurrent requests per server, up to a maximum number of servers. Azure Container Apps does this with an HTTP scale rule and `maxReplicas`; it adds servers, it does not cap requests.
- Inside the app, limit only expensive work, as the starter does for sign-in. The starter has no global limit: any number would be wrong on another machine.
- Shed load (503 and `Retry-After`) or queue the work only for a known spike.

## Default tools

Named here only; add each when its problem is measured.

- **HybridCache** (`Microsoft.Extensions.Caching.Hybrid`): in memory first; add Redis behind it (`Microsoft.Extensions.Caching.StackExchangeRedis`) only once 2 or more servers need a shared cache. Output caching for public reads.
- **A PostgreSQL queue table** claimed with `SKIP LOCKED`. A broker (RabbitMQ, Azure Service Bus) only when that table is measured as the limit, or another service must read the queue ([Integration patterns](patterns/integration.md), Transactional outbox).
- **PgBouncer before read replicas.** A read replica only for reads that may be a few seconds out of date.

## Incidents

- During an incident, roll back or switch the feature off first; fix it afterwards.
- Afterwards, add one row to `.klynt/incidents.md`: what happened, the signal, how long it took to notice, how long to fix, and the check or test added so it cannot come back unnoticed.
- No signal noticed it first? Adding that signal is part of the fix.
