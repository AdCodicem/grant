# Governance

Grant is run by a single maintainer. This page says who can change what, who
holds which credential, and how decisions are made.

## Members and roles

| Member | Role | Responsibilities |
| --- | --- | --- |
| [@AdCodicem](https://github.com/AdCodicem) | Maintainer, repository admin | Reviews and merges pull requests, approves releases, triages issues and vulnerability reports, owns the repository settings and the GitHub Apps |
| Contributors | Anyone opening an issue, a discussion or a pull request | Follow [CONTRIBUTING](CONTRIBUTING.md), sign off their commits (DCO) |

## Access to sensitive resources

| Resource | Who has access |
| --- | --- |
| Repository administration, rulesets, settings | @AdCodicem (multi-factor authentication required) |
| `release` environment (publishing approval, registry trusted publishing) | @AdCodicem, the required reviewer |
| Release GitHub App `adcodicem-release`, ID 5993342, shared by the account's repositories (changelog commit, tags, draft releases) | Installed on this repository, owned by @AdCodicem; may bypass the `main` ruleset; its key lives only in the `release` environment |
| Renovate GitHub App `adcodicem-renovate`, ID 5953776 (dependency updates) | Installed on this repository; exempt from the `main-human-gates` ruleset; its key lives in the `AdCodicem/renovate` runner |
| Private vulnerability reports and security advisories | @AdCodicem |
| Container images on `ghcr.io/adcodicem/grant` | Pushed only by `container.yml` with the run's `GITHUB_TOKEN`; package settings owned by @AdCodicem |

No other person has write access. Access is reviewed when this page changes.

## Granting access

Before anyone receives write access, admin rights, a reviewer role on an
environment, or access to a secret, the maintainer reviews them: a history of
accepted contributions, an account with multi-factor authentication, and a
stated need. Access is granted at the lowest role that meets that need,
recorded in the table above in the same pull request, and removed when it is
no longer used. GitHub Apps follow the same rule: only the permissions they
use, installed only on the repositories they serve.

## Secrets and credentials

- **Storage**: secrets live only in GitHub environment secrets limited to
  `main`; never in repository secrets, files, issues or logs. gitleaks and
  push protection refuse a commit that contains one.
- **Access**: only the jobs that need a secret run in its environment, and no
  job that installs or builds third-party code holds one.
- **Preference**: no long-lived secret when an alternative exists (OIDC,
  trusted publishing, short-lived GitHub App tokens minted per run).
- **Rotation**: GitHub App private keys and API tokens are rotated every
  12 months, and at once when a leak is suspected or a person with access
  leaves: create the new key, update the environment secret, run the
  workflow, then delete the old key.

## Decisions

The maintainer decides. Decisions that are hard to reverse are recorded as
[decision records](docs/adr) and superseded by a new record, never edited.
Proposals and questions are welcome in issues and Discussions.

## Continuity

The project is released under the MIT license: anyone may fork it and carry
it on if the maintainer stops. Releases and their attestations stay verifiable
without the maintainer.
