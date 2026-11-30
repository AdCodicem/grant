# Grant

[![ci](https://github.com/AdCodicem/grant/actions/workflows/ci.yml/badge.svg)](https://github.com/AdCodicem/grant/actions/workflows/ci.yml)
[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/AdCodicem/grant/badge)](https://scorecard.dev/viewer/?uri=github.com/AdCodicem/grant)
[![codecov](https://codecov.io/gh/AdCodicem/grant/graph/badge.svg)](https://codecov.io/gh/AdCodicem/grant)
[![License](https://img.shields.io/github/license/AdCodicem/grant)](LICENSE)

Grant governs access to production databases: who may connect to which
database, with which rights, for how long, approved by whom, with every action
recorded.

## Why

Production databases are usually reached with shared, long-lived credentials
that nobody revokes, and what was done with them is rarely known. Grant makes
access to them explicit, temporary, approved and audited, without slowing down
the people who need it.

## Status

Grant is in early development: nothing is released yet, and the
[roadmap](docs/roadmap.md) lists what comes next. While the version is 0.x,
any minor release may change the API, the configuration or the data model.

## Install

Grant ships as a container image, built, scanned and attested by this
repository's workflows:

```bash
docker pull ghcr.io/adcodicem/grant:<version>
```

Pin the image by digest in production, and verify it first: see
[Verifying a release](SECURITY.md#verifying-a-release).

## Quick start

To run Grant from source, follow [CONTRIBUTING.md](CONTRIBUTING.md#set-up).

## Documentation

The documentation site is at <https://adcodicem.github.io/grant/> (published
with the first release). Its sources live in [docs/website](docs/website); the
architecture is described in [ARCHITECTURE.md](ARCHITECTURE.md) and the
decisions in [docs/adr](docs/adr).

## Versioning

This project follows [Semantic Versioning](https://semver.org/). Releases and
their notes are generated from [Conventional Commits](https://www.conventionalcommits.org/)
and listed in [CHANGELOG.md](CHANGELOG.md). While the version is 0.x, a minor
release may contain breaking changes. Previews carry no compatibility promise.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Found a security issue? Follow
[SECURITY.md](SECURITY.md) instead of opening a public issue.

## License

MIT: see [LICENSE](LICENSE).
