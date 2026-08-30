# KMS Client Manager

[Traditional Chinese](README.md) | English

KMS Client Manager is a lightweight, portable Windows GUI for inspecting local Windows, Office, Project, Visio, and Microsoft 365 Apps licensing status and for managing the KMS route and activation of an **existing, legitimately licensed Volume KMS Client**.

![KMS Client Manager application window](docs/images/kms-client-manager-safe-v2.jpg)

> Sanitized application screenshot; the route and licensing state shown are illustrative. Windows product names may follow the operating system language, and the image contains no product keys, account data, or internal KMS host.

The application uses an English interface and ships as one x64 EXE. It requires no installer and carries no third-party runtime files.

> [!IMPORTANT]
> This project is only for devices you are authorized to manage and legitimate KMS infrastructure provided by your organization. It is not a KMS server, crack, or licensing bypass. It does not provide product keys, install GVLKs, create a public KMS host, or convert Retail, OEM, MAK, or Microsoft 365 subscription licenses to KMS. Follow the Microsoft license terms and your organization's policies.

## Features

- Reads the local Windows name, version, build, license channel, activation state, remaining grace period, and KMS route without administrator rights.
- Shows recognizable Volume, Retail, MAK, and other channels for Office, Project, and Visio.
- Shows Microsoft 365 subscription licensing through Microsoft's official `vnextdiag.ps1`; this area is always read-only.
- Enables change controls only when it finds an unambiguous Volume KMS Client that can be operated on safely, and never selects an operation target automatically.
- Sets an organization-provided KMS host and port for Windows, Office, or both, then requests activation.
- Requests activation with the current route or removes an explicit host to restore DNS discovery.
- Does not show UAC for ordinary startup or refresh. A single administrator approval is requested only for a change or activation action.
- Captures the previous route, re-reads the applied route, and attempts rollback after failure. Windows and Office report independently, so one failed target does not undo a successful target.
- Targets a release EXE below 1 MB and rejects an EXE above 2 MB; Releases contain no installer or additional runtime files.

## Compatibility and limitations

| System or product | Support level | Notes |
| --- | --- | --- |
| Windows 10/11 x64 | Supported | Shows licensing status; only an unambiguous Volume KMS Client can run KMS actions. |
| Windows Server 2016–2025 x64 with Desktop Experience | Supported | A graphical desktop is required; Server Core is not supported. |
| Office 2016/2019 volume editions | Recognized and actionable when eligible | Uses the Office16 licensing tools and shows an out-of-support warning. |
| Office LTSC 2021/2024 volume editions | Supported | Reads and operates on an existing Volume KMS Client through trusted `Office16\OSPP.VBS`. |
| Volume editions of Project and Visio | Supported | Uses the same KMS eligibility and trusted-path rules as the associated Office installation. |
| Microsoft 365 Apps and subscription Project/Visio | Read-only | Shows subscription licensing only when a trusted `vnextdiag.ps1` is available. |
| 32-bit Office on x64 Windows | Supported | Only one trusted script in a fixed Microsoft Office installation location is accepted. |
| x86 (32-bit) Windows, Windows Server Core, native ARM Windows | Not supported | The project publishes an x64 WinForms EXE only. |

The target computer needs .NET Framework 4.6.2 or a compatible later 4.x runtime. Technical recognition does not imply continued Microsoft product support.

- No support for remote computer management, KMS host deployment, network scanning, credentials, or product-key management.
- KMS activation still depends on a correctly licensed product, an organization KMS host, DNS, network and firewall access, and KMS activation thresholds. This tool does not change those requirements.

## Download and SHA-256 verification

Official binaries are published only through this project's GitHub **Releases**. Each release contains:

- `KmsClientManager-vX.Y.Z-win-x64.exe`
- `SHA256SUMS.txt`

Download both files and verify them in PowerShell:

```powershell
$exe = '.\KmsClientManager-v0.1.0-win-x64.exe'
$expected = ((Get-Content -LiteralPath .\SHA256SUMS.txt) -split '\s+')[0]
$actual = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
$actual -ieq $expected
```

The result must be `True`, and the file name must match the version you downloaded. SHA-256 confirms that the file matches the content listed by the Release, but it is not a substitute for an Authenticode signature.

### Unsigned binary and SmartScreen

The current GitHub Release EXE is **not Authenticode-signed**. Microsoft Defender SmartScreen may show "Windows protected your PC," and organization policy or Windows 11 Smart App Control may block an unsigned application completely. Download only from this project's official Releases, verify SHA-256, and review the project before running it. Do not disable SmartScreen or an organization security policy to use this tool.

A self-signed certificate does not improve SmartScreen reputation. If a trusted signing service is adopted later, the change will be announced explicitly in the release notes and this document.

## Usage

1. Open the EXE directly. The initial status query does not require administrator rights.
2. Wait for the refresh to finish. The application displays Windows and Office KMS routes, product channels, activation states, and eligibility reasons.
3. Only eligible `Windows` or `Office` targets can be selected, but eligibility means only that the target is technically operable; it is not organization authorization. The application never selects a target automatically. Select only items your organization explicitly instructed you to change. If its instructions apply only to Office, do not select Windows. Retail, OEM, MAK, subscription, mixed, and unreliable installations remain read-only. Refresh retains an existing selection only while the target remains eligible and its product identity is unchanged.
4. To specify a route, enter the ASCII DNS/FQDN, single-label host name, or IPv4 address supplied by your organization and a port from `1` through `65535`; the default is `1688`. URLs, whitespace, command characters, and IPv6 literals are rejected.
5. Choose an action:
   - **Set and Activate** sets the host and port, verifies the route, and requests activation.
   - **Activate Now** requests activation through the current route.
   - **Restore DNS Discovery** removes the explicit KMS host, restores DNS discovery, and requests activation.
   - **Refresh** only reads current status.
6. A change action displays UAC. Cancelling it performs no operation. After completion, the main window reads the actual licensing state again; successful process startup alone is never reported as successful activation.

The restricted elevation arguments are not a public command-line interface. Arbitrary commands, script paths, remote targets, credentials, and product keys are rejected.

## Privacy and security design

- No configuration file, history log, telemetry, background service, or scheduled task is created.
- KMS host input and licensing query results remain in process memory and are not retained after exit.
- Full or partial product keys, Microsoft 365 email addresses, tenant identifiers, and user identifiers are not displayed or stored.
- The application uses built-in Windows licensing interfaces and only `OSPP.VBS` or `vnextdiag.ps1` found in fixed Microsoft Office installation locations. User-supplied script paths are not accepted.
- Normal KMS and DNS traffic is performed by Windows or Office licensing components according to system settings. This project has no telemetry endpoint and bundles no third-party KMS address.

Report security issues privately according to [SECURITY.md](SECURITY.md). Do not post exploit details, internal KMS host names, product keys, or organization information in a public issue.

## Build from source

Requirements:

- x64 Windows
- PowerShell 5.1 or later
- .NET SDK 10.0.400 available through `PATH` (pinned by `global.json`)
- Access to NuGet.org to restore the locked build-time reference assemblies

Run from the repository root:

```powershell
.\build.ps1 -Version 0.1.0
```

The script performs locked restore, NuGet vulnerability auditing, Release x64 build, the test runner, English-text validation, the single-EXE check, and size limits. The successful output is `dist\KmsClientManager.exe`; `bin` and `obj` are removed by default. Keep build output for debugging with:

```powershell
.\build.ps1 -Version 0.1.0 -KeepBuildOutput
```

CI uses fakes and fixed fixtures only. It never changes Windows or Office activation on a GitHub runner. Only a tag matching `vMAJOR.MINOR.PATCH` creates a GitHub Release.

## Troubleshooting

- **A target cannot be selected:** The product is not an unambiguous Volume KMS Client, licensing records are mixed or conflicting, the Office tool path is ambiguous, or status cannot be read reliably. The interface shows a reason code and explanation.
- **Status cannot be read reliably:** Refresh once. If it still fails, verify that Windows Management Instrumentation, Software Protection, and the Office installation have not been disabled or damaged.
- **No Microsoft 365 data:** The device may have no supported subscription product, the official `vnextdiag.ps1` may be unavailable, or the diagnostic may have timed out. The application does not guess that licensing succeeded.
- **UAC was cancelled:** No change was performed. Select the action again to request approval.
- **Activation failed:** Confirm that the product is legitimately volume licensed, then ask your organization administrator to verify the KMS host, DNS, TCP port, firewall, system time, and KMS activation threshold. Do not switch to an unknown KMS host found online.
- **SmartScreen blocked the app:** See the unsigned-binary section above. A managed device may require administrator approval or managed deployment; do not bypass policy.

For ordinary bugs, use the GitHub issue template after removing internal hosts, users, tenant information, product keys, and other sensitive data.

## Contributing

Read [CONTRIBUTING.md](CONTRIBUTING.md) first. Code, UI, issues, and pull requests use English. The functional content of the primary Traditional Chinese README and the English README must remain aligned.

For architecture, security invariants, testing, and release procedures, read the [English maintenance guide](MAINTENANCE.en.md) or its [Traditional Chinese edition](MAINTENANCE.md).

## License

This project is available under the [MIT License](LICENSE). It is not affiliated with or endorsed by Microsoft. Microsoft, Windows, Office, Project, and Visio are trademarks of their respective owners.

## Official references

- [Windows licensing and Slmgr options](https://learn.microsoft.com/en-us/windows-server/get-started/activation-slmgr-vbs-options)
- [Office volume activation management tools](https://learn.microsoft.com/en-us/office/volume-license-activation/tools-to-manage-volume-activation-of-office)
- [Microsoft 365 Apps licensing diagnostic tool](https://learn.microsoft.com/en-us/microsoft-365-apps/licensing-activation/vnextdiag)
- [.NET Framework system requirements](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements)
- [SmartScreen reputation for Windows app developers](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)
