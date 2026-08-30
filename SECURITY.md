# Security Policy

KMS Client Manager reads security-sensitive licensing state and uses a narrowly restricted elevated child process for authorized changes. Please report vulnerabilities privately and avoid exposing organization information.

## Supported versions

| Version | Security fixes |
| --- | --- |
| Latest GitHub Release | Supported |
| Older releases | Not supported |
| Unofficial builds and forks | Contact their publisher |

Security fixes are released for the latest version only. Reproduce an issue with the latest official release or current source when it is safe to do so.

## Reporting a vulnerability

Use the repository's **Security** tab and select **Report a vulnerability** to open a private vulnerability report. If private vulnerability reporting is not available, open a public issue containing only a request for a private contact channel. Do not include technical exploit details in that issue.

Include, when available:

- The affected version and Windows version.
- Whether the issue affects inventory, endpoint validation, trusted tool selection, elevation, rollback, or sensitive-data handling.
- Minimal reproduction steps that do not require an unauthorized activation attempt.
- The expected and observed security boundary.
- Sanitized error codes or screenshots.

Never include product keys, credentials, email addresses, tenant identifiers, internal KMS host names or IP addresses, organization names, or raw licensing output. Replace sensitive values with explicit placeholders such as `<kms-host>`.

Reports are reviewed on a best-effort basis. A confirmed issue will be investigated privately, assigned a severity, and fixed before coordinated disclosure when practical. Please do not publish the issue before a fix or mitigation is available.

## Security issues in scope

Examples include:

- Bypassing Volume KMS Client eligibility checks to modify Retail, OEM, MAK, subscription, mixed, or unknown channels.
- Command or argument injection through the KMS endpoint or elevation boundary.
- Executing an Office or PowerShell script outside the fixed trusted installation paths.
- Elevating an action that was not selected and validated in the normal process.
- Failure to preserve or safely restore a KMS route after an unsuccessful operation.
- Disclosure or persistence of licensing identifiers, KMS endpoints, user identity, or Microsoft 365 account data.
- A dependency or release-workflow compromise that can change the published binary.

The following are normally support issues rather than vulnerabilities:

- A legitimate KMS client cannot reach or activate against its organization KMS host.
- Retail, OEM, MAK, or subscription products remain read-only.
- Microsoft 365 status is unavailable because `vnextdiag.ps1` is absent or blocked.
- UAC is cancelled or organization policy denies elevation.
- SmartScreen warns about the currently unsigned official binary.

## Release trust

Official binaries are published only through GitHub Releases with `SHA256SUMS.txt`. The current binary is not Authenticode-signed and may trigger SmartScreen or Smart App Control. A checksum verifies file integrity against the Release value; it does not provide an Authenticode publisher identity and does not justify bypassing an organization security policy.
