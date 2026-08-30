# Contributing to KMS Client Manager

Thank you for helping improve KMS Client Manager. This project accepts changes that support legitimate Microsoft volume-licensing administration on computers the operator is authorized to manage.

## Scope boundaries

Contributions must not:

- Provide, generate, install, or collect product keys.
- Convert Retail, OEM, MAK, or subscription products to a KMS channel.
- Add public KMS hosts, host discovery, network scanning, credential handling, remote activation, or licensing bypasses.
- Accept arbitrary commands, script paths, or untrusted executable locations.
- Weaken eligibility checks, endpoint validation, UAC boundaries, route verification, rollback, redaction, or trusted-path rules.

Microsoft 365 subscription licensing is read-only. Real activation attempts must never be run in CI or on a computer you are not authorized to manage.

## Development requirements

- x64 Windows
- PowerShell 5.1 or later
- .NET SDK 10.0.400 available through `PATH` (pinned by `global.json`)
- Network access to NuGet.org for locked restore

Build and run all checks from the repository root:

```powershell
.\build.ps1 -Version 0.1.0 -KeepBuildOutput
```

The script restores locked dependencies, audits NuGet packages, builds Release x64, runs the standalone test executable, verifies English project text, and enforces repository and binary size limits.

## Design rules

- Keep runtime output to one small x64 EXE with no third-party runtime dependencies.
- Target .NET Framework 4.6.2 and C# 7.3 unless a separate proposal establishes a compatibility migration.
- Use English for source, UI text, errors, code comments, issue content, and pull requests.
- Keep the primary Traditional Chinese `README.md` and `README.en.md` functionally equivalent when user-visible behavior changes.
- Keep `MAINTENANCE.md` and `MAINTENANCE.en.md` functionally equivalent when architecture, security, build, or release behavior changes.
- Use built-in Windows licensing APIs and fixed Microsoft Office tool locations. Do not parse localized display text when a stable API value is available.
- Query only required fields, bound external processes with timeouts, re-read state before reporting success, and fail closed when state is ambiguous.
- Avoid new dependencies. Any proposed dependency must explain why built-in .NET or Windows functionality is insufficient and how release size and supply-chain risk are controlled.
- Do not commit generated binaries, packages, logs, test output, IDE state, internal host names, or sensitive fixtures.

## Tests

Add deterministic tests for behavior changes. Tests must use fakes or sanitized fixtures for WMI, Office scripts, process execution, UAC launch results, and licensing output. Cover success, ambiguity, timeout, cancellation, partial failure, verification failure, and rollback where relevant.

Do not add tests that change the runner's Windows or Office activation state or require access to a real KMS host.

## Pull requests

Before opening a pull request:

1. Keep the change focused and explain its user-visible effect and security impact.
2. Run `./build.ps1 -Version 0.1.0` successfully.
3. Update both README languages when behavior, compatibility, setup, or troubleshooting changes.
4. Confirm that no product keys, credentials, internal endpoints, personal information, binaries, or generated files are present.
5. Complete the pull request template and allow CI and security checks to finish.

Report vulnerabilities according to [SECURITY.md](SECURITY.md), not through a public issue or pull request.

By contributing, you agree that your contribution is licensed under the repository's [MIT License](LICENSE).
