# CLAUDE.md

Guidance for Claude Code in this repository. One rule per bullet: the fact or
the instruction, then why in one clause, with exact names.

## What this is

Grant governs access to production databases: who may connect to which
database, with which rights, for how long, approved by whom, with every action
recorded. It is one ASP.NET Core host (API, backend for frontend, React SPA)
shipped as a container image on GHCR. It is not a wire-protocol proxy or a
secret manager, and it never issues tokens or keeps a password it generates:
an external OpenID Connect provider signs users in. Its positioning is
`docs/adr/0003-positioning.md`: native, short-lived database accounts first,
then a governed SQL editor and an MCP server that run statements under
policies.

## Commands

```bash
# .NET (CI: dotnet-format, dotnet-build)
dotnet format whitespace --folder --verify-no-changes
dotnet build --configuration Release
dotnet test --configuration Release        # integration tests need Docker; they skip without it locally
dotnet tool restore && dotnet ef migrations has-pending-model-changes --project src/Modules/Inventory/Grant.Inventory --startup-project src/Modules/Inventory/Grant.Inventory
dotnet ef migrations has-pending-model-changes --project src/Modules/Access/Grant.Access --startup-project src/Modules/Access/Grant.Access
dotnet ef migrations has-pending-model-changes --project src/Modules/Identity/Grant.Identity --startup-project src/Modules/Identity/Grant.Identity
dotnet ef migrations has-pending-model-changes --project src/Modules/Audit/Grant.Audit --startup-project src/Modules/Audit/Grant.Audit

# React front end (CI: react-*), from src/web
pnpm install --frozen-lockfile
pnpm run format:check && pnpm run lint && pnpm run typecheck && pnpm run test && pnpm run build
pnpm run test:e2e
pnpm run test:e2e:host                     # the access journeys against the real host; needs Docker and the .NET SDK

# Documentation site (CI: docs-build), from docs/website
npm ci --ignore-scripts && npm run typecheck && npm run build

# Container image (CI: container-build, container-scan)
docker build --tag grant:dev .

# Whole local stack (Aspire CLI): PostgreSQL, Keycloak, sample databases, host, SPA
aspire run --project src/Grant.AppHost

# Hooks (CI: pre-commit)
pre-commit run --all-files
```

## Rules

- Pull request titles are Conventional Commits, because the squash commit
  decides the next version (`feat` a minor, `fix` and `perf` a patch,
  `build(pack)` and `docs(readme)` a patch, the rest nothing).
- Sign off every commit (`git commit -s`), because the `dco` job refuses a
  pull request with an unsigned commit (DCO, OSPS Baseline level 2).
- Never bump a version or edit `CHANGELOG.md` by hand: semantic-release owns
  both.
- Merging publishes nothing; a release is a dispatch of `release.yml` approved
  in the `release` environment, which tags the already-built image and attaches
  the migrations bundles.
- Workflows pin actions by full SHA and are locked in
  `.github/workflows/actions.lock`: after changing a `uses:`, run
  `gh actions-lock`.
- Everything is written in American English.
- The module rules of `docs/architecture.md` are enforced by
  `tests/Grant.ArchitectureTests`: a module references another module's
  `Contracts` only, owns one PostgreSQL schema, and endpoints go through
  Mediator, never a `DbContext`.
- Package versions live in `Directory.Packages.props` only (central package
  management): add packages with `dotnet add package`, never with a version in
  a project file (NU1008).
- Warnings are errors, including the .NET security analyzers and NuGet audit:
  suppress a rule where it fires, with a reason, never through a global `NoWarn`.
- Time comes from `TimeProvider` and instants are `DateTimeOffset`, because
  tests fix the clock and the audit fields depend on it.
- Domain primitives are value objects (`[ValueObject<T>]`, AdCodicem.ValueObjects),
  each with a contract test in `tests/Grant.UnitTests`; never restate a value
  object's rule in a validator.
- Audit fields (`CreatedBy`, `ModifiedBy`, times) are set by `AuditInterceptor`
  only; entities keep private setters.
- A schema change is a migration generated with `dotnet ef migrations add` and
  read before committing; migrations never run at the host's startup.
- Every endpoint needs a signed-in user unless it says `AllowAnonymous()`, and
  every state-changing call needs the `X-CSRF: 1` header: keep both when adding
  endpoints.
- Nothing prefixed `VITE_` holds a secret: it ends up in the public bundle.
- Never commit a secret, even a development one: the Aspire AppHost reads them
  from secret parameters (user secrets, `aspire secret set`), and the Keycloak
  realm file reads them from environment variables.

## Issues and milestones

- `docs/roadmap.md` is the reference for the milestones; the Tracking workflow
  mirrors it to GitHub. Change the roadmap or a specification in
  `docs/milestones/`, never a milestone or a label on GitHub, because the next
  run puts it back.
- Labels come from `.github/labels.json`: `slice` for a slice of the milestone
  the issue is filed under, `debt` for a defect or missing piece recorded
  rather than fixed on the way, `review` for a milestone review or a finding it
  kept, `maintainer` for what only the maintainer can do (a setting, an
  account), plus the `area: *` labels. Add a label to that file, not on GitHub.
- File every issue under the milestone that will close it; one filed under no
  milestone goes stale after 60 days.
- Write dependencies in the issue body, one line each: `Blocked by: #12, #13`
  and `Blocks: #20`. The workflow turns them into GitHub's dependencies; never
  set those by hand.
- A pull request says `Closes #12` for each issue it completes and `Refs #12`
  for one it only advances; commits carry the same `Refs #12` footer.
- A milestone closes when its row says `done`, after its review slice
  (`docs/milestone-review.md`); a release does not close anything.

## OpenSSF claims: keep them true

The project aims at the OpenSSF Best Practices badge, passing and OSPS Baseline
level 2 (level 3 needs a second maintainer for OSPS-QA-07.01). Every change that
touches what a claim rests on updates its evidence in the same pull request:

- A GitHub App, collaborator, environment, secret or permission added,
  changed or removed: `GOVERNANCE.md` (access table, rotation).
- A new entry point, network call, workflow trigger or release step:
  `docs/security-assessment.md` (attack surface, threats, review date) and
  `ARCHITECTURE.md` (actors, interfaces).
- A new dependency type, registry or license: `ARCHITECTURE.md`
  (dependencies) and `.github/dependency-review-config.yml`.
- A change to releases, support or verification: `SECURITY.md`.
- Never remove or weaken `gate`, `dco`, `dependency-review`, the code
  scanning check, attestations, the release approval, the rulesets or the
  private reporting channel without the maintainer's decision, recorded in an
  ADR.
- To check for drift, run `/repo:compliance`.

## Layout

- `src/Grant.Host`: composition root, sign-in (`Authentication/`), the `/api` group.
- `src/Modules/<Module>/Grant.<Module>`: `Domain/`, `Persistence/` (DbContext,
  migrations), `Features/<UseCase>/` (command or query, handler, endpoint).
- `src/Shared/Grant.SharedKernel`: `UserId`, `GroupName`, audit, module database
  abstraction, `HostName`, `PortNumber` and `ServerEndpoint`, `SecretName` and
  the connection secret store (which gives a credential only for the servers its
  secret names), enum wire names.
- `src/Grant.AppHost`: local stack only; `Realms/` holds the Keycloak realm.
- `src/web`: React SPA (Vite); Vite proxies `/api`, `/bff` and the OIDC callbacks to the host.
- `docs/architecture.md`: code layout and where a new feature goes;
  `ARCHITECTURE.md`: actors, interfaces, dependencies; `docs/adr/`: decisions.

## Known traps

- `.editorconfig` marks `**/Persistence/Migrations/*.cs` as generated code:
  without it (for example a Docker build that does not copy it) the analyzers
  fail the build on EF Core's generated names.
- The OIDC handler runs with `MapInboundClaims = false`: read `sub`, `name` and
  `roles`, never `ClaimTypes.NameIdentifier`.
- Mediator's source generator runs in `Grant.Host` and must see the handlers:
  keep handlers `public sealed` in the module projects.
- The realm's redirect URIs name the Vite port 5173: the SPA in development
  must be opened through Vite, not through the host's port.
- Node.js 26 ships no corepack: the Dockerfile installs the pnpm version that
  `src/web/package.json` pins in `packageManager`.
- Outside `Development` the host refuses to start without
  `DataProtection:Certificate:Path`: the integration tests set it from
  `TestCertificate`, a certificate generated at run time.
- The session cookie is refreshed through `SessionCookieEvents`, which needs
  the provider's tokens: integration tests that sign in through `Browser` go
  through `FakeIdentityProvider`; the others authenticate with the
  `X-Test-Subject` header and skip the refresh.
