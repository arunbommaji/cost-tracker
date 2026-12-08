# Construction Project Cost & Labor Tracker API

An ASP.NET Core Web API (.NET 8) for tracking project budgets, labor hours and expenses by cost code, with budget-vs-actual reporting and an audit trail. It models the kind of internal project-accounting and labor-management service used by a construction organization. All data in the tests and benchmark is synthetic.

**Stack:** C# 12, ASP.NET Core Web API, Entity Framework Core 8, SQL Server 2022, xUnit, Docker, GitHub Actions.

## What it does

| Area | Endpoints |
|---|---|
| Projects and cost codes | `POST/GET /api/projects`, `POST/GET /api/projects/{id}/cost-codes` |
| Workers | `POST/GET /api/workers` |
| Pay periods | `POST /api/pay-periods`, `POST /api/pay-periods/{id}/approve` |
| Time entries | `POST/GET /api/time-entries`, `PUT /api/time-entries/{id}` |
| Expenses | `POST/GET /api/expenses` |
| Reports | `GET /api/reports/budget-vs-actual?projectId=`, `/overruns`, `/labor-hours` |
| Audit trail | `GET /api/audit?entity=&entityId=` |

## Design decisions

- **Business rules live in a pure class** (`TimeEntryRules` in `CostTracker.Domain`, no database): no overlapping entries for a worker, at most 16 hours per worker per day, no changes inside an approved pay period. This keeps the rules unit-testable.
- **No double-booking under concurrency.** Checking for overlap and inserting are two steps, so two simultaneous requests could both pass the check. Create and update take a transaction-scoped SQL Server application lock (`sp_getapplock`) per worker and day, so those requests run one at a time.
- **No lost updates.** Time entries carry a SQL Server `rowversion`. `PUT` must send the version it read; if the row changed since, the API returns `409 Conflict`.
- **Audit trail.** Every create, update and approval writes an `AuditLog` row in the same transaction as the change.
- **Covering index for reports.** The budget-vs-actual report aggregates labor by cost code; `IX_TimeEntries_Project_CostCode (ProjectId, CostCodeId) INCLUDE (WorkerId, Hours)` serves it. The benchmark below measures the effect.
- Errors use RFC 7807 problem details: `400` validation, `404` not found, `409` conflict, `422` business-rule violation. Logs are structured JSON, one line per request.
- The schema is created with `EnsureCreated()` to keep setup simple. A production system would use EF Core migrations.

## Run it

You need the .NET 8 SDK and Docker.

```bash
docker compose up -d sqlserver          # SQL Server on localhost:1433
dotnet run --project src/CostTracker.Api
# http://localhost:5000/health  (see console output for the actual port)
```

Or run everything in containers: `docker compose up --build` (API on http://localhost:8080).

## Test it

```bash
docker compose up -d sqlserver
dotnet test --filter "Category!=Benchmark"
```

The integration tests start the real API in-process against a real SQL Server and create a throw-away database per test class. To use another server, set `CT_SQL` to a connection string without a `Database=` part.

Tests cover: the business rules (11 unit tests), HTTP behavior (201/400/404/409/422), approved pay periods, hand-checked budget-vs-actual figures, overrun and labor-hours reports, the audit log, and two concurrency tests: 16 simultaneous overlapping creates produce exactly one `201`, and 8 simultaneous updates from the same version produce exactly one `200`.

## Benchmark

```bash
BENCH=1 dotnet test --filter Category=Benchmark --logger "console;verbosity=detailed"
```

Seeds 100,000 time entries (5 projects, 200 workers), then times `GET /api/reports/budget-vs-actual` (100 requests after 5 warm-ups) with and without the covering index. Results are printed and written to `bench-results.md`.

### Results

> Fill this in from your own run. Do not publish numbers you did not measure.

| Configuration | p50 (ms) | p95 (ms) |
|---|---|---|
| With covering index | _ | _ |
| Without covering index | _ | _ |

Test environment: _your machine, SQL Server 2022 container_.

## Project layout

```
src/CostTracker.Domain   entities and business rules (no dependencies)
src/CostTracker.Api      controllers, DTOs, EF Core DbContext
tests/CostTracker.Tests  xUnit unit, integration and benchmark tests
```
