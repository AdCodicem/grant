# Architecture of the code

How the solution is laid out, which dependencies are allowed, and where a new
feature goes. The architecture tests (`tests/Grant.ArchitectureTests`) enforce
the dependency rules: a change that breaks one fails the build.

## Shape

A **modular monolith**: one deployable host, one module per business capability,
each module organized in **vertical slices** (one folder per use case). Modules
can become services later, because they only know each other's contracts.

```text
src/
  Grant.Host/                 The only web host: composition root, backend for frontend
                              (OIDC sign-in, session cookie refreshed at the provider),
                              the /api group, the SPA's files
  Grant.MigrationService/     One-shot worker: applies every module's migrations, then exits
  Grant.AppHost/              Aspire, local development only: PostgreSQL, Keycloak, sample
                              target databases, the host and the SPA
  Grant.ServiceDefaults/      Telemetry (OpenTelemetry, Serilog over OTLP), health checks, resilience
  Shared/Grant.SharedKernel/  What every module shares: UserId and GroupName, audit fields
                              and their interceptor, the module database abstraction,
                              HostName, PortNumber and ServerEndpoint, SecretName and the
                              connection secret store that binds each secret to its
                              servers (configuration until M10), the enums' wire names
  Modules/<Module>/
    Grant.<Module>/           Domain, Persistence, Features/<UseCase>/, <Module>Module.cs
    Grant.<Module>.Contracts/ What other modules may reference: identifiers, enums, messages
  web/                        React SPA (Vite), served by the host in production
tests/
  Grant.UnitTests/            Domain rules and value objects, no I/O
  Grant.IntegrationTests/     The host over HTTP against PostgreSQL in a container
  Grant.ArchitectureTests/    The rules below
```

| Module | Capability | State |
| --- | --- | --- |
| Identity | The people who signed in (subject, name, email, groups, last seen), found by name or by group; the Data Protection keys that encrypt sessions | M02: the people directory, recorded at sign-in and session refresh, and the session keys |
| Inventory | The databases Grant governs: engine, environment, endpoint, catalog, owners, the reference to Grant's connection | M01: environments and their kind, hosting, owners, edit and retire, the connection check, and its screens in the SPA |
| Access | Access requests, their approval by someone other than the requester, time-bound grants, break-glass | M02: approval policies, requests, decisions and time-bound grants, and their screens in the SPA; break-glass in M06 |
| Audit | The append-only record of every decision and action, and the statements collected from the engines' own audit | M03: the hash-chained records, fed by every module's events and the host's direct entries, their integrity check and retention purge; M05 |
| Credentials | Short-lived accounts on the governed databases (PostgreSQL, SQL Server), then secret managers and cloud identity as backends | Skeleton; M04, M10 |
| Policies | Statement policies and the risk of a statement (M07) | Planned |
| Console | The governed SQL editor and the MCP server for agents (M08, M09) | Planned |

## Dependency rules

- A module references another module's **`Contracts` project only**, never its
  internals, its `DbContext` or its tables.
- Each module owns **one PostgreSQL schema** (`inventory`, ...) through its own
  `DbContext`; no query joins two schemas.
- `Grant.SharedKernel` depends on no module.
- `Contracts` projects know nothing of EF Core.
- A module's `Domain` knows neither EF Core, ASP.NET Core nor its `Persistence`.
- Endpoints never touch a `DbContext`: they send a command or a query through
  Mediator; handlers own the data access.
- Handlers are `sealed`.

## A request, end to end

1. The SPA calls `/api/inventory/databases` with the session cookie (same origin)
   and, for a state-changing call, the `X-CSRF: 1` header.
2. The host authenticates the cookie (deny by default: every endpoint needs a
   signed-in user unless it says otherwise), checks the endpoint's policy
   (`inventory.write` needs the `grant-inventory-admin` role), and binds the body:
   value objects reject an invalid value with RFC 9457 problem details.
3. The endpoint sends the command (`RegisterDatabase`) through Mediator.
4. The handler loads or creates the aggregate, saves once; `AuditInterceptor`
   stamps `CreatedBy`/`ModifiedBy` (the OIDC `sub`) and the times (from
   `TimeProvider`).
5. Expected failures are results, not exceptions: `RegisterDatabaseOutcome` is a
   C# union, mapped to `201` or `409` at the edge.

## Where a new feature goes

- **A use case of an existing module**: `src/Modules/<Module>/Grant.<Module>/Features/<UseCase>/`,
  with the command or query, its handler and its endpoint; map the endpoint in
  `<Module>Module.Map<Module>Endpoints`. Unit tests for the domain rules,
  integration tests for the HTTP contract.
- **A domain primitive** (an identifier, a code, a name with rules): a value
  object (`[ValueObject<T>]`) in the module's `Domain`, or in its `Contracts`
  when other modules use it, with a contract test in `tests/Grant.UnitTests`.
- **A schema change**: change the model, then
  `dotnet ef migrations add <Name> --project src/Modules/<Module>/Grant.<Module> --output-dir Persistence/Migrations`;
  read the generated code and SQL before committing. Migrations run once per
  release, from `Grant.MigrationService` or a migrations bundle, never at the
  host's startup.
- **A new module**: `Grant.<Module>` and `Grant.<Module>.Contracts` under
  `src/Modules/<Module>/`, an `Add<Module>Module` and `Map<Module>Endpoints`
  called from `Grant.Host/Program.cs`, its schema registered as an
  `IModuleDatabase` (in `Grant.MigrationService` too), and its name added to
  `ModuleTests.Modules` and to the module names `Grant.SharedKernel` may not
  depend on; its projects copied in the `Dockerfile`, and, once it has
  migrations, its `has-pending-model-changes` check in `ci.yml` and its
  migrations bundle in `preview.yml` and `release.yml`.
- **Cross-module behavior**: through the other module's `Contracts`: a query it
  answers, or an integration event it publishes. An event is a sealed record
  deriving from `IntegrationEvent`, named by `[IntegrationEvent("<module>.<resource>.<verb>")]`,
  raised by an aggregate (`IPublishesEvents`) or published with
  `DbContext.Publish`; the shared `OutboxInterceptor` writes it to the module's
  `outbox` table in the change's transaction, and the module's relay
  (`AddOutboxRelay<TContext>`) hands it to every `IIntegrationEventSubscriber<T>`
  registered for its type or a base type, at least once, so a subscriber drops
  an event it already handled by its `Id`
  ([ADR 5](adr/0005-module-outboxes-and-an-in-process-relay.md)). A module that
  publishes maps the outbox (`modelBuilder.AddOutbox()`) and registers its
  `Contracts` with `AddIntegrationEvents`.
- **A use of Grant's privileged credential** on a governed server (the
  connection check; M04's account creation and removal): run it through
  `PrivilegedUse.RunAsync` (`Grant.SharedKernel.Auditing`), as
  `CheckConnectionHandler` does. It records the use whatever ends it: its own
  result, a cancelled call (`PrivilegedUseInterruption.Cancelled`) or an
  exception nothing classified (`Failed`), which it throws again once recorded.
  The record (publish the event, save) gets a token bound by
  `PrivilegedUse.RecordTimeout`, never the call's, so a client that goes away
  once the credential reached the server cannot keep the use out of the trail;
  a record that fails fails the call. It records after the use: a process that
  dies during the use records nothing, so an action that changes a governed
  server should also write its intent before it acts (M04's specification).
- **A refusal**: an endpoint that refuses a caller answers `401` or `403`
  (`TypedResults.Problem`, `Forbid()`), and records nothing itself:
  `RefusedCallFilter` on the `/api` group records it once as
  `security.call.refused`, as `AuditingAuthorizationResultHandler` does for the
  authorization middleware's refusals; the reads filter leaves refused reads
  to them. What the caller may not see is a `404`, not a refusal. A `401` to
  a caller who is not signed in, and the rate limiter's `429`, are counted
  (`HostAudit.CountRefusal`, `IAuditCounter`) rather than appended: the
  Audit module's `AuditCounter` writes one record per address and reason per
  interval. Anything else anyone can repeat without signing in is counted
  too, or appended only behind the rate limiter, as a failed sign-in is.

## Conventions

- Time from `TimeProvider`, instants as `DateTimeOffset`, never `DateTime.Now`.
- Logs through `ILogger` with `[LoggerMessage]`; never a secret, token or
  connection string in a log.
- JSON with System.Text.Json; enums as strings.
- Queries read with `AsNoTracking` and project to the response; commands load
  the aggregate tracked and save once.
