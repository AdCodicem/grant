# Security policy

## Supported versions

The latest release is supported, for bug and security fixes alike, until the
next release; from that moment the earlier release receives no security
update, and fixes are not backported. Previews receive none of their own: the
fix ships in the next release and the previews that follow it.

## Reporting a vulnerability

Please **do not** open a public issue for a vulnerability.

Use GitHub's private vulnerability reporting instead: open the **Security** tab
of this repository, then **Report a vulnerability**. The report stays private
between you and the maintainers until a fix is published.

Security contact: [@AdCodicem](https://github.com/AdCodicem), through
private vulnerability reporting.

## Coordinated disclosure

1. **Within 14 days**: a first answer, confirming the report or explaining why
   it is not a vulnerability.
2. **Within 90 days of the report**: a fix, developed privately in a GitHub
   security advisory, released, then the advisory published with its CVE, the
   affected and fixed versions, and credit to the reporter unless they prefer
   otherwise.
3. If a fix needs longer, a new date is agreed with the reporter. If the
   vulnerability is already public or actively exploited, the advisory is
   published as soon as a fix or a mitigation exists.

Published advisories are listed under the repository's
[Security advisories](https://github.com/AdCodicem/grant/security/advisories).

## Verifying a release

Every release is built by GitHub Actions and shipped as a container image on
GitHub Container Registry, `ghcr.io/adcodicem/grant`. Each image carries a
signed build provenance attestation (Sigstore), its SBOM and its BuildKit
provenance. To check that an image was built by this repository's workflows
from `main`, and not by a person or another workflow, verify it by digest:

```bash
gh attestation verify oci://ghcr.io/adcodicem/grant@<digest>   --repo AdCodicem/grant   --signer-workflow AdCodicem/grant/.github/workflows/container.yml   --source-ref refs/heads/main
```

The command fails if the image changed after the build, if the attestation was
not issued by GitHub's Sigstore instance, or if the signer is not that
workflow on `main`. Deploy by digest (or by the `sha-<commit>` tag), never by
`latest`.

## Vulnerability management policy

**Dependencies (software composition analysis).**

- Every pull request runs GitHub's dependency review (the `dependency-review`
  job behind `gate`). It blocks a change that adds a dependency with a known
  vulnerability of moderate severity or higher, a malware advisory, or a
  license outside the allow list in `.github/dependency-review-config.yml`.
- A finding that does not affect the project is suppressed only with a
  written reason in that file (`allow-ghsas`), and is published as a VEX
  statement (OpenVEX, in the release notes and the security advisory) saying
  why it is not exploitable.
- Dependabot alerts are fixed within 7 days for critical, 30 days for high,
  90 days for moderate and low, in practice through Renovate's pull requests.
- No release is published while an open critical or high alert applies to
  what that release ships.

**Code (static analysis).** CodeQL runs on every pull request and every push to `main`, and its check
is required for every change. A new finding of error or high severity blocks
the merge; medium and lower are fixed within 90 days. A finding is dismissed
only with a written reason, visible in the code scanning history.
