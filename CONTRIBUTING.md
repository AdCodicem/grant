# Contributing

Thank you for considering a contribution. This project follows GitHub Flow:
`main` is always releasable, work happens on short-lived branches, and every
change lands through a pull request that is squash-merged.

## Report a bug or ask for a feature

1. Search the [open issues](https://github.com/AdCodicem/grant/issues) first.
2. Open an issue with the **Bug report** or **Feature request** form:
   <https://github.com/AdCodicem/grant/issues/new/choose>. For a bug, give
   the version, what you did, what you expected and what happened, and the
   smallest reproduction.
3. Questions go to [Discussions](https://github.com/AdCodicem/grant/discussions).

A security problem never goes in a public issue: follow [SECURITY](SECURITY.md).

## Set up

```bash
git clone https://github.com/AdCodicem/grant.git
cd grant
dotnet restore
pnpm install --dir src/web
pre-commit install   # or: prek install
```

Prerequisites: the .NET SDK pinned in `global.json`, Node.js at the version
in `.nvmrc` with pnpm at the version `src/web/package.json` pins
(`packageManager`), and Docker for the integration tests and the container
image. The local stack runs with the [Aspire CLI](https://aspire.dev):
`aspire run` starts PostgreSQL, Keycloak, sample databases, the host and the
SPA (`aspire secret set` asks for the development secrets on first run).

## Build and test

```bash
# .NET
dotnet format whitespace --folder --verify-no-changes
dotnet build --configuration Release
dotnet test --configuration Release

# React front end (src/web)
pnpm --dir src/web run format:check
pnpm --dir src/web run lint
pnpm --dir src/web run typecheck
pnpm --dir src/web run test
pnpm --dir src/web run build
pnpm --dir src/web run test:e2e
pnpm --dir src/web run test:e2e:host   # needs Docker and the .NET SDK

# Container image
docker build --tag grant:dev .
```

The end-to-end tests run twice. `test:e2e` runs `src/web/e2e` against
`e2e/fake-host.ts`, an in-memory host behind Playwright's routes: fast, and
able to stage any state. `test:e2e:host` runs the access journeys of
`src/web/e2e-host` against the real `Grant.Host`: its global setup
(`e2e-host/stack.ts`) starts PostgreSQL in a container, migrates it with
`Grant.MigrationService`, starts a fake OpenID Connect provider
(`e2e-host/identity-provider.ts`, which signs in whoever the test names, no
password) and the host with `dotnet run`, then stops them all. The host's and
the migrations' output lands in `src/web/e2e-host/logs/`. It uses the ports
4183, 5291 and 5292, apart from the Aspire stack's. When the fake host and the
real one disagree, fix the fake host (and the SPA if it followed the fake), not
the test against the host.

## Pull request titles: Conventional Commits

Pull requests are squash-merged, and the title becomes the commit on `main`.
Releases and version numbers are computed from those commits, so the title
must follow [Conventional Commits](https://www.conventionalcommits.org/):

```text
<type>[optional scope]: <description>
```

| Type | Use for | Releases |
| --- | --- | --- |
| `feat` | a new feature | a minor version |
| `fix` | a bug fix | a patch |
| `perf` | a performance improvement | a patch |
| `build(pack)`, `docs(readme)` | package metadata, the package README | a patch |
| `docs`, `refactor`, `test`, `build`, `ci`, `chore`, `style` | everything else | nothing |

A breaking change adds `!` after the type (`feat!: drop the synchronous API`)
or a `BREAKING CHANGE:` footer. While the version is 0.x it releases a minor
version, afterwards a major one. CI checks every pull request title.

## Sign off your commits (DCO)

Every commit must certify the [Developer Certificate of Origin](https://developercertificate.org):
that you wrote it, or otherwise have the right to submit it under the
project's license. Sign off with `-s`, which adds a `Signed-off-by` line with
your name and email:

```bash
git commit -s -m "fix: handle an empty input"
```

The `DCO` check fails a pull request with an unsigned commit. To sign off
the commits of a branch already pushed:

```bash
git rebase --signoff origin/main
git push --force-with-lease
```

Commits made by the project's GitHub Apps (Renovate, the release App) are
exempt; merges made in GitHub's interface are signed off by GitHub.

## Pull requests

1. Branch from `main`.
2. Keep each pull request to one logical change.
3. Add or update tests for every behavior change.
4. Run the format and lint commands before pushing; CI runs them too.
5. Fill in the pull request template.

## Code style

`.editorconfig` and the ecosystem's analyzers or linters define the style;
the format commands above apply most of it.
