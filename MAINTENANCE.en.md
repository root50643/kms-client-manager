# KMS Client Manager Maintenance Guide

[Traditional Chinese](MAINTENANCE.md) | English

This guide is for maintainers, reviewers, and release managers. It documents the current architecture, data flows, security boundaries, test strategy, and publication process. General users should start with [README.en.md](README.en.md); see [CONTRIBUTING.md](CONTRIBUTING.md) and [SECURITY.md](SECURITY.md) for contribution and vulnerability-reporting rules.

## 1. Purpose and non-expandable boundaries

KMS Client Manager is a local, lightweight, x64 WinForms client tool. It is limited to:

- Reading licensing status for Windows, Office, Project, Visio, and Microsoft 365 Apps.
- Showing the explicitly configured or DNS-discovered Windows KMS route and the Office KMS route verified for the exact eligible product set by modern `SoftwareLicensingProduct`. Office registry values are an internal, non-authoritative fallback only; they cannot enable operations and are hidden from the UI.
- Performing limited route and activation operations only for Windows or Office installations that are already legitimate Volume KMS Clients and can be classified unambiguously.

The following capabilities are outside this project and must not be added during maintenance:

- Providing, generating, installing, removing, displaying, or collecting product keys.
- Converting Retail, OEM, MAK, subscription, or unknown channels to KMS.
- Public KMS host lists, KMS host deployment, network scanning, or centralized remote administration.
- Arbitrary commands, arbitrary OSPP arguments, user-provided script paths, credentials, or remote-computer arguments.
- Licensing bypasses, background services, scheduled tasks, automatic updates, persistent configuration, logs, or telemetry.

Microsoft 365 subscription status is always read-only. The fact that a Windows or Office interface can technically be called does not make that capability appropriate for this project.

## 2. Technical baseline

| Item | Current baseline |
| --- | --- |
| Application | SDK-style WinForms |
| Target framework | .NET Framework 4.6.2 (`net462`) |
| Language | C# 7.3 |
| Platform | x64; `Prefer32Bit=false` |
| Distribution | One EXE, with no installer or third-party runtime files |
| Build SDK | .NET SDK 10.0.400 pinned by `global.json` |
| NuGet | Build-only private `Microsoft.NETFramework.ReferenceAssemblies.net462` 1.0.3 |
| Tests | Custom console test runner with no third-party test framework |
| UI, source, and GitHub documents | English; the README and this guide also have complete Traditional Chinese editions |

Do not change the target framework or platform or add a runtime dependency without a separate compatibility proposal, test matrix, and size assessment.

## 3. Repository and component architecture

```text
KMS/
├─ src/KmsClientManager/
│  ├─ Program.cs                  Entry point and normal/elevated mode dispatch
│  ├─ MainForm.cs                 English WinForms UI and async lifecycle
│  ├─ Core/                       Read-only inventory, models, parsing, and trust decisions
│  ├─ Actions/                    Restricted elevation protocol and Windows/Office actions
│  ├─ app.manifest                Normal startup privilege declaration
│  └─ KmsClientManager.csproj     net462, x64, version, and sole package
├─ tests/KmsClientManager.Tests/  Custom runner, fixtures, and fakes
├─ .github/
│  ├─ workflows/ci.yml            Push and pull-request validation
│  ├─ workflows/release.yml       Tag-driven Release
│  └─ ISSUE_TEMPLATE/             English issue forms and pull-request template
├─ build.ps1                      Shared local and CI build entry point
├─ global.json                    Pinned .NET SDK
├─ README.md / README.en.md       User documentation
└─ MAINTENANCE.md / MAINTENANCE.en.md
```

The folders represent responsibility layers. The classes currently share the `KmsClientManager` namespace to keep the small executable uncomplicated.

### 3.1 High-level data flow

```text
Normal-privilege process
MainForm
  └─ LicenseInventoryReader
      ├─ BoundedWmiQuery ── Windows / Office licensing WMI
      ├─ TrustedPathResolver ── fixed Microsoft tools
      ├─ BoundedProcessRunner ── vnextdiag.ps1 (read-only)
      ├─ parsers / provider merger / eligibility evaluator
      └─ InventorySnapshot ── InventoryPresentation ── UI

Elevated process (same EXE through UAC runas)
MainForm ── ElevationLauncher
  └─ Program + ElevatedCommandLine
      └─ PrivilegedActionRunner
          ├─ WindowsLicensingActions ── WMI methods
          └─ OfficeLicensingActions ── fixed OSPP.VBS switches
              └─ exact-ID WMI re-read, bounded retry, and target-local rollback
```

The normal process never performs licensing changes directly. The elevated process does not trust eligibility established by the normal process; it re-reads inventory and revalidates inputs and tool paths.

## 4. Principal files and responsibilities

| File | Primary responsibility |
| --- | --- |
| `Program.cs` | Reject public command lines; recognize the strict internal `--elevated` mode; check administrator identity; show per-target results. |
| `MainForm.cs` | Build the English UI, manage refresh/operation states, display snapshots, keep targets unselected until explicitly authorized by the user, permit only eligible targets, request UAC once, and refresh afterward. |
| `Core/Models.cs` | Define immutable-style inventory, route, eligibility, error, and product models. |
| `Core/LicenseInventoryReader.cs` | Coordinate read-only Windows, Office, and Microsoft 365 queries; authoritatively re-read routes for an exact canonical ID set through the modern Office provider; aggregate errors; and produce a snapshot. |
| `Core/BoundedWmiQuery.cs` | Collect explicit fields asynchronously through an observer, limit rows, and enforce a hard caller deadline and cancellation. |
| `Core/BoundedProcessRunner.cs` | Run a fixed external process with timeout, output-size, and output-completeness limits. |
| `Core/LicenseParsers.cs` | Map numeric status and channel values; parse Microsoft 365 output fail-closed and detect sensitive data. |
| `Core/OfficeProviderMerger.cs` | Deduplicate modern and legacy Office providers by product GUID and mark inconsistent records unreliable. |
| `Core/LicenseEligibilityEvaluator.cs` | Decide whether Windows or Office can be operated on; all mixed, unknown, or unreliable states remain read-only. |
| `Core/TrustedPathResolver.cs` | Restrict official tool locations and validate containment, reparse points, owner, and ACL. |
| `Core/OfficeRegistryViewSelector.cs` | Determine Office bitness from the Program Files root containing the one trusted Office script, for selecting the fixed `cscript.exe` and the non-authoritative fallback registry view. |
| `Core/EndpointValidator.cs` | Validate and normalize ASCII DNS, single-label names, FQDNs, IPv4, and ports. |
| `Actions/ElevatedCommandLine.cs` | Define the sole allowed elevation grammar, fixed option order, and canonical serialization. |
| `Actions/AdministratorContext.cs` | Inspect the token, start the same EXE through `runas`, and recognize UAC cancellation. |
| `Actions/PrivilegedActionRunner.cs` | Revalidate the request, eligibility, and tools after elevation and coordinate Windows and Office independently. |
| `Actions/WindowsLicensingActions.cs` | Perform the Windows KMS-route transaction, interpret WMI method-result semantics, activate one Activation ID, verify direct/fresh postconditions, and roll back. |
| `Actions/OfficeLicensingActions.cs` | Perform fixed OSPP operations, modern-provider exact-ID route transactions, safe result handling, bounded re-read verification, bitness-matched `cscript.exe` selection, and rollback. |
| `Actions/ActionResult.cs` | Define safe result codes, per-target success state, and bitwise process exit codes. |

## 5. Main data models

The models are centralized in [`Core/Models.cs`](src/KmsClientManager/Core/Models.cs). Maintenance must continue to prevent raw command output or unnecessary identifiers from entering presentation models.

| Model | Purpose and constraints |
| --- | --- |
| `ProductTarget` | A `[Flags]` enum allowing only `Windows`, `Office`, or both. Microsoft 365 has no writable target. |
| `LicenseState` | Directly maps official numeric states. An unrecognized value is `Unknown` and must never be guessed as licensed. |
| `LicenseChannel` | Retail, OEM, Volume KMS Client, MAK, other Volume, Subscription, or Unknown. |
| `ProductLicenseRecord` | Holds a Windows/Office product Activation ID, name, description, state, channel, grace period, add-on flag, source, and support warning. The Activation ID is required only for eligibility and precise activation; it is not a product key and must not be logged or shown in the UI. |
| `Microsoft365LicenseRecord` | Contains only `Product`, `LicenseType`, and `State`; it has no email address, tenant, License ID, or user identifier. |
| `KmsRoute` | Holds a host, optional port, source, and ambiguity flag. `DisplayText` presents only a validated route. |
| `EligibilityInfo` | Holds `IsEligible`, a stable reason code, an English explanation, and the product ID required for an operation. |
| `InventoryError` | Contains a fixed, safe-to-display error code and nonsensitive message. |
| `InventorySnapshot` | Holds one read's UTC time, system details, product collections, routes, whether the Office route came from the authoritative provider, the trusted Office script, eligibility, and errors. Collections are copied into read-only wrappers. A non-authoritative Office route must never become operable or visible. |
| `ElevatedRequest` | Contains only a fixed action, targets, and the host/port permitted only for `set-activate`. |
| `ActionResult` | Holds a per-target result and must never contain raw WMI, OSPP, or PowerShell output. |

Before adding a field, answer three questions: Is it truly required, does it expand the sensitive-data surface, and can it come from a stable structured value instead of localized text? Product-key fields are always prohibited.

## 6. Normal-privilege inventory flow

When `MainForm` is shown or the user selects `Refresh`, the application proceeds as follows:

1. Create a new `CancellationTokenSource`, set `isRefreshing`, and disable controls that could overlap the read.
2. `LicenseInventoryReader.ReadAsync()` runs `ReadCore(..., includeMicrosoft365: true)` on a background task.
3. Read `Win32_OperatingSystem` through an explicit projection. There must be exactly one row, or the Windows version is marked as not reliably readable.
4. Query Windows, modern Office, and legacy Office licensing providers with fixed `ApplicationID` values and explicit fields. The query excludes the product-SKU-not-installed state, but it must not use `LicenseStatus > 0`, because an installed legitimate KMS client that is not yet activated still needs to be recognized.
5. `BoundedWmiQuery` accepts at most 256 rows, copies only allowed fields, and gives the caller an eight-second hard deadline. Cancellation or timeout fails closed. A missing legacy Office WMI class is an allowed scenario; other query failures do not prove that Office is absent.
6. `OfficeProviderMerger` merges modern and legacy providers by canonical GUID. An unparseable ID or a channel, state, or add-on disagreement for the same ID marks the providers as conflicting.
7. Find one trusted Office script and determine Office bitness from its fixed Program Files root. Parse, deduplicate, and normalize the merged Volume KMS Client Activation IDs into an exact set of canonical GUIDs.
8. Treat only modern `SoftwareLicensingProduct` as authoritative for the Office route. Query the fixed Office `ApplicationID` and every exact ID above while projecting only `ID`, the configured KMS host/port, and the discovered KMS host/port. Every expected ID must be returned exactly once, and all products must report the same semantic route.
9. Only when the authoritative Office WMI route cannot be read reliably, read the registry view matching Office bitness as an internal, non-authoritative fallback. That value is hidden from the UI and cannot make Office eligible or verify an operation or rollback.
10. Read the Windows route from exactly one `SoftwareLicensingService`. An explicitly configured route takes precedence, followed by the DNS-discovered route and then DNS discovery.
11. If the normal inventory includes Microsoft 365, execute the read-only privacy pipeline in section 7.
12. `LicenseEligibilityEvaluator` produces an eligible result only when all required data is reliable.
13. Create `InventorySnapshot`. The UI consumes the snapshot and fixed presentation methods instead of querying the system directly; a non-authoritative Office route appears as not reliably readable instead of exposing a registry host or port.

Errors accumulate as `InventoryError` values so partial reliable data can still be shown. However, an error affecting a target's eligibility must keep that target read-only. The UI must distinguish an empty collection from a failed query.

### 6.1 Operation eligibility rules

Windows is operable only when all of the following hold:

- Licensing inventory and the KMS route are reliable.
- Exactly one primary licensing record remains after add-ons are excluded.
- That record is exactly `VolumeKmsClient`, and its state and channel are recognized.
- Its Activation ID is a valid GUID.

Office is operable only when all of the following hold:

- Modern and legacy provider queries are reliable and do not conflict.
- There is exactly one trusted `OSPP.VBS`, and modern `SoftwareLicensingProduct` reports one authoritative, non-ambiguous common route for the exact canonical eligible ID set.
- There is at least one Office, Project, or Visio record; every record is a recognized `VolumeKmsClient` with a valid ID.
- There is no mixed Retail, MAK, Subscription, other Volume, or Unknown channel.

Office may contain several legitimate Volume KMS Clients, such as Office, Project, and Visio. Coexisting Microsoft 365 records never make subscription products writable targets.

## 7. Microsoft 365 privacy pipeline

Microsoft 365 inventory is read-only and isolated from elevated actions:

1. Search only for `Office16\vnextdiag.ps1` under fixed Microsoft Office Program Files locations. No result means no available diagnostic; more than one is ambiguous and stops the read.
2. Use only the 64-bit Windows PowerShell under the Windows directory after it passes the same trust checks.
3. Fix the arguments to `-NoLogo -NoProfile -NonInteractive -File <trusted-path> -action list`. Do not bypass ExecutionPolicy or accept a user path or extra arguments.
4. `BoundedProcessRunner` enforces a 15-second timeout and a 256 KiB stdout limit. It drains and discards stderr and terminates a timed-out process.
5. A start failure, timeout, cancellation, nonzero exit code, truncated output, or incompletely drained reader is an unreliable read.
6. The parser accepts only product, license type, and license state fields; each field is at most 512 printable ASCII characters, and at most 64 records are accepted.
7. The state must be on a defined allowlist. If an accepted field contains an email address, GUID, or compact 32-digit hexadecimal identifier, the entire parse fails instead of carrying the value into a model.
8. Account, tenant, License ID, and all other fields do not enter `Microsoft365LicenseRecord`, and raw output is never written to disk.

The elevated process calls `ReadForPrivilegedAction()`, which sets `includeMicrosoft365` to `false`. Never run vnextdiag on an elevated path, and never log stdout or stderr for debugging.

## 8. UAC and the internal elevation protocol

The application manifest does not request administrator rights. Only three user actions cause `ElevationLauncher` to restart the same EXE through `runas`:

```text
--elevated set-activate --targets windows|office|windows,office --host <host> --port <port>
--elevated activate     --targets windows|office|windows,office
--elevated restore      --targets windows|office|windows,office
```

This is not a public CLI. The parser requires an exact case-sensitive action, argument count, order, and target spelling:

- Only `set-activate` can carry a host and port, which are validated and canonicalized both when leaving and entering the normal process.
- `activate` and `restore` reject extra data.
- Unknown actions/targets, arbitrary commands, scripts, keys, credentials, remote computers, and raw command-line fragments are rejected.
- Normal mode rejects operation when any arguments are supplied.
- The elevated process confirms that the current token belongs to Administrators.

UAC cancellation is recognized as Win32 error 1223 and returns to the normal UI with an explicit no-operation message. One button action must produce at most one UAC request.

### 8.1 Independent per-target transactions

`TargetActionOrchestrator` runs Windows and Office separately. Each target re-reads its eligibility. If Windows succeeds and Office fails, the Windows success is not reverted, and vice versa. Exit-code bit 1 denotes a Windows failure, while bit 2 denotes an Office failure.

For a target whose route may change, the transaction principle is:

1. Capture the original route; Office accepts only a route from the authoritative modern provider.
2. Apply the fixed change.
3. Re-read the route through the direct interface and a fresh inventory; Office must retain the exact same canonical eligible ID set and eligibility.
4. Activate the specifically selected product.
5. Re-read inventory, confirm that the exact product set is unchanged, and confirm that the correct products are actually Licensed.
6. If any step fails, restore only that target's original route and verify the rollback through the same provider used for operation verification.

`Activate Now` does not change a route, so a failure needs no route rollback. A WMI method return, script exit code, or successful process start alone must never be treated as success.

## 9. Fixed Windows and Office operations

### 9.1 Windows

Windows uses only official Software Protection WMI classes in local `root\cimv2`:

- `SoftwareLicensingService.SetKeyManagementServiceMachine`
- `SoftwareLicensingService.SetKeyManagementServicePort`
- `SoftwareLicensingService.ClearKeyManagementServiceMachine`
- `SoftwareLicensingService.ClearKeyManagementServicePort`
- `Activate()` on exactly one selected `SoftwareLicensingProduct`

Service and product queries must each resolve to exactly one object, and WMI options use an eight-second timeout. The activation query may use only a previously validated canonical GUID; never replace it with name matching or broad activation.

Outputs from `SoftwareLicensingService` and `SoftwareLicensingProduct` methods have these semantics:

- When the output contains a parseable `ReturnValue`, a nonzero value is an immediate method failure. Zero means only that the provider did not report a known method failure; it does not by itself prove that the requested system state was achieved.
- A null output, an output without a `ReturnValue` property, or a null/`DBNull` value is indeterminate and must not directly be declared either success or failure. Processing must continue to the existing postconditions: a route mutation is checked first by direct `ReadRoute()` and then by fresh inventory, while activation is checked as `Licensed` for the exact Activation ID in fresh inventory.
- If the provider silently accepts a call without changing state, the direct or fresh reread must fail closed. Neither the absence of an exception, missing output, nor `ReturnValue=0` may be treated as proof that a silent no-op succeeded.
- Rollback follows the same rule: restore-method results do not replace a reread. The route must be read directly again and exactly compared with the saved route; if restoration cannot be proved, rollback is reported as unverified.

### 9.2 Office

Office runs only one trusted `Office16\OSPP.VBS` through a fixed Windows Script Host matching Office bitness, using these four fixed switches. x64 Office uses `System32\cscript.exe` beneath the Windows directory; x86 Office on x64 Windows uses `SysWOW64\cscript.exe`. Selection depends only on whether the trusted script is under Program Files or Program Files (x86); the application must not search `PATH` or accept a caller-provided executable:

- `/sethst:<validated-host>`
- `/setprt:<validated-port>`
- `/remhst`
- `/act`

Do not add `/inpkey`, `/unpkey`, `/rearm`, license-file operations, or arbitrary switch pass-through. Each script has a 60-second maximum. Full stdout and stderr are not retained; only a nonzero safe `0xXXXXXXXX` error code is collected. A nonzero safe HRESULT is a failure even when the exit code is zero.

Office route and operation verification have these additional contracts:

- The authoritative route reread queries only modern `SoftwareLicensingProduct`. Its WMI query fixes the Office `ApplicationID`, builds allowlist predicates from the parsed and canonicalized exact Activation IDs in the initial eligible snapshot, and projects only `ID`, `KeyManagementServiceMachine`, `KeyManagementServicePort`, `DiscoveredKeyManagementServiceMachineName`, and `DiscoveredKeyManagementServiceMachinePort`. Never add partial/full product-key fields or replace this projection with `SELECT *`.
- Every reread creates a fresh inventory, revalidates Office eligibility, and requires the current canonical Volume KMS Client ID set to exactly equal the initial set. A missing, extra, duplicate, invalid, or reclassified product fails closed.
- Modern provider results must contain every exact ID exactly once, and all rows must resolve to the same configured route, DNS-discovered route, or DNS discovery. The registry fallback is always non-authoritative; it cannot pass route or rollback verification and is never shown in the UI.
- Provider synchronization can briefly delay a route update. Route verification after set, restore, or rollback therefore reads at most three times, waiting exactly 150 ms between failed attempts. Only the state read is retried; `/sethst`, `/setprt`, and `/remhst` mutations must not be resent.
- `/act` runs only after route verification succeeds. A fresh inventory then confirms the exact ID set, eligibility, and `Licensed` state of every target record. A started script or zero exit code alone never proves success.

Office rollback preserves an original explicit route, DNS discovery, or DNS discovery with a custom port. When an explicit host had no stated port, rollback restores the semantic default port 1688. After the restore mutation, rollback must be verified through the same modern `SoftwareLicensingProduct` provider, the same exact canonical IDs, and the same three-read/150-ms policy; the registry fallback cannot prove rollback success.

## 10. Endpoint and trusted-path security

### 10.1 Endpoint

`EndpointValidator` accepts only:

- An ASCII single-label DNS name or FQDN.
- Canonical IPv4.
- A decimal port from `1` through `65535`.

One trailing dot on an FQDN is normalized away. URLs, whitespace, path separators, shell metacharacters, Unicode hosts, IPv6 literals, noncanonical IPv4, and malformed DNS must be rejected. Do not replace validation with shell escaping. The host ultimately remains a data value supplied to a fixed API or fixed switch, never a command.

### 10.2 Trusted paths, ACLs, and reparse points

The only allowed tool locations are:

- `Program Files\Microsoft Office\Office16\OSPP.VBS`
- `Program Files\Microsoft Office\root\Office16\OSPP.VBS`
- `Program Files\Microsoft Office\Office16\vnextdiag.ps1`
- Fixed `System32\WindowsPowerShell\v1.0\powershell.exe` beneath the Windows directory

Every candidate must meet all of these requirements:

1. After `Path.GetFullPath`, it is a strict descendant of the trusted root, and both the file and root exist.
2. Neither the file nor any directory up to the trusted root is a reparse point.
3. A DACL is present and is not a null DACL.
4. The owner is Local System, Built-in Administrators, or TrustedInstaller.
5. No dangerous allow rule grants write access to Everyone, Authenticated Users, Users, Guests, Anonymous, Interactive, the current user, any current caller group, or another untrusted SID.

Any I/O, ACL, SID-translation, or parsing exception fails closed. An Office path discovered during normal inventory is compared with an exact allowed path and receives the complete trust check again in the elevated process, preventing time-of-check/time-of-use replacement.

Do not generalize the resolver to accept environment variables, the current directory, PATH searches, arbitrary registry paths, or user files. Before adding an official path, verify Microsoft documentation, the 32-bit/64-bit registry view, ACL behavior, and ambiguity tests.

## 11. UI asynchronous lifecycle

`MainForm` uses three state values to prevent races: the current `snapshot`, `isRefreshing`, and `isOperating`.

- `Shown` and `Refresh` call `RefreshInventoryAsync()`. The method returns immediately if a refresh or operation is already active.
- A refresh creates a CTS and performs inventory on a background task. Closing the form cancels and disposes it.
- After every `await`, disposal state is checked before controls are updated.
- Actions are disabled while refreshing, and refresh is disabled during an operation, preventing eligibility and presentation states from interleaving.
- Checkbox `Enabled` values derive entirely from the latest snapshot eligibility. Eligibility is technical operability, not organization authorization, so the first successful snapshot enables eligible targets without selecting any of them.
- Before a later refresh, the UI captures only targets explicitly selected by the user. `TargetSelectionPolicy` retains a target only if it remains eligible and its identity is unchanged: the same canonical Windows product ID or the same sorted canonical Office product-ID set. A newly eligible, ineligible, duplicate-ID, malformed-ID, or identity-changed target is unselected. The policy must never add a target that the user did not select.
- The settings area keeps a visible English notice that users must select only targets explicitly authorized by their organization.
- After the UAC child exits, success or failure is followed by a refresh that replaces the stale snapshot with actual state.
- An unexpected inventory exception displays only a fixed safe message rather than exception details.

New asynchronous UI work must follow the same principles: cancellation, no UI-thread blocking, reentrancy prevention, closed-form handling, and protection from an older result overwriting a newer one. All visible strings must be English and covered by presentation or repository tests.

## 12. Test architecture and fixtures

The test project is a `net462` x64 console EXE. It tests internal logic through `InternalsVisibleTo` in [`Core/AssemblyInfo.cs`](src/KmsClientManager/Core/AssemblyInfo.cs) and has no third-party framework:

- `Program.cs` registers three groups and returns exit code 0 or 1.
- `TestSuite.cs` provides sequential execution and `AssertEx`.
- `CoreTests.cs` covers endpoints, mappings, eligibility, safe target-selection retention and identity changes, provider merging, the M365 parser, redaction, trusted paths/ACLs, Office exact-ID route queries/authority, hiding non-authoritative registry routes, registry views, the WMI deadline, and process timeout.
- `ActionTests.cs` covers the elevation parser, UAC cancellation, per-target isolation, Windows/Office success, Windows nonzero-`ReturnValue` rejection, indeterminate missing method output, silent-no-op postcondition failure, rollback rereads, Office fresh exact-ID/eligibility verification, three-read/150-ms route retries without resending mutations, same-provider rollback, and x86/x64 `cscript.exe` selection.
- `RepositoryTests.cs` statically checks WMI projections, the product-key prohibition, the OSPP switch allowlist, English surface text, pinned Action SHAs, workflow boundaries, dependencies, and safe cleanup policy.
- `TestData.cs` constructs only conspicuously synthetic GUIDs, products, routes, and snapshots.

`FakeWindowsWmiClient`, `FakeOfficeScriptExecutor`, and delegate-based inventory sequences replace real system operations. Automated tests must never:

- Call real Activate, Set, or Clear operations.
- Depend on a real KMS host or DNS.
- Contain organization hosts, accounts, tenants, product-ID dumps, or product keys.
- Vary their result according to Office installed on the test computer.

For a new behavior, add at least success, input rejection, ambiguous/unknown, timeout/cancellation, verification reread failure, and rollback cases when a route can change. Protect security boundaries with both behavioral tests and source-policy checks in `RepositoryTests`.

## 13. Build process

Local builds and GitHub Actions must both invoke this from the repository root:

```powershell
.\build.ps1 -Version 0.1.0
```

Keep `bin` and `obj` for debugging with:

```powershell
.\build.ps1 -Version 0.1.0 -KeepBuildOutput
```

[`build.ps1`](build.ps1) proceeds in this order and enforces these guarantees:

1. Find `dotnet` on PATH. The current development machine also has a fixed fallback; CI and other computers must rely on PATH.
2. Confirm that the project root is not a reparse point. Cleanup is limited to known output trees inside the project and refuses to traverse or contain a reparse point.
3. Remove and recreate `dist`.
4. Check `src`, `tests`, `.github`, and English documents for unexpected CJK surface text.
5. Restore from lock files with NuGet audit enabled and treat NU1901 through NU1904 as errors.
6. Perform a deterministic Release x64 build with a supplied SemVer and `MAJOR.MINOR.PATCH.0` file version.
7. Run the custom test EXE.
8. Verify the file version, exactly one EXE in `dist`, and an EXE size no greater than 2 MiB.
9. Excluding `.git` and generated output, verify that the source repository is below 1 MiB.
10. After success, safely remove app and test `bin`/`obj` unless `-KeepBuildOutput` was supplied.

Diagnostic output remains after a failed build. After success, `dist\KmsClientManager.exe` is the sole local deliverable. It must not be committed.

## 14. CI and Release workflows

### 14.1 CI

`.github/workflows/ci.yml` runs for pushes or pull requests to `main` and for manual dispatch:

- Pin `windows-2022`, a 15-minute timeout, and `contents: read`.
- Pin checkout and setup-dotnet to full immutable commit SHAs.
- Install the SDK matching `global.json` and run the same `build.ps1`.
- Cancel an older CI run for the same ref through concurrency.
- Upload no EXE and perform no real licensing change.

### 14.2 Release

`.github/workflows/release.yml` is entered only by a `v*` tag, after which the job validates exact `vMAJOR.MINOR.PATCH` syntax:

1. Check out the tag and install the pinned SDK.
2. Re-run the full build and tests with the tag version.
3. Rename the EXE to `KmsClientManager-vX.Y.Z-win-x64.exe`.
4. Generate ASCII `SHA256SUMS.txt`.
5. Grant `contents: write` only to the release job and use the runner's `gh` to create a GitHub Release verified against the tag.
6. Prefix generated release notes with the unsigned-binary, SmartScreen, and checksum-is-not-a-signature warning.

Do not let ordinary CI upload an EXE that could be mistaken for an official release. Never place a long-lived token, KMS information, or signing secret in a workflow. A future Authenticode integration requires a separate threat model, secret management, signature verification, and documentation update.

## 15. Version and dependency upgrades

### 15.1 Release version

- Use SemVer `MAJOR.MINOR.PATCH`; the Release tag is the same version prefixed with `v`.
- `build.ps1 -Version` sets the package/product version and maps the file version to `MAJOR.MINOR.PATCH.0`.
- `AssemblyVersion` is currently fixed in the project file. Change it only after a compatibility assessment to avoid accidental CLR binding changes.
- Never manually create a Release version that differs from its tag.

### 15.2 .NET SDK

An SDK upgrade must update all of these together:

1. The version in `global.json`.
2. `dotnet-version` in both `ci.yml` and `release.yml`.
3. If `actions/setup-dotnet` changes, use the full commit SHA corresponding to an official tag and verify its source.
4. Run locked restore and the complete `build.ps1` in a clean environment, confirming net462 output, file version, size, and workflow consistency.

### 15.3 NuGet reference assemblies

The sole package must retain an exact version and `PrivateAssets=all`, and it must not enter the EXE. For a necessary upgrade:

1. Change the exact version in both the application and test projects.
2. Regenerate both `packages.lock.json` files with a restore that explicitly allows lock updates, for example:

   ```powershell
   dotnet restore .\KmsClientManager.sln --force-evaluate -p:RestoreLockedMode=false
   ```

3. Review the lock diff, source, transitive dependencies, and NuGet audit.
4. Run `build.ps1` again in its default locked mode.

Before adding any package, demonstrate that built-in .NET or Windows APIs are insufficient, that the package cannot enter runtime output, that supply-chain risk is controlled, and that size limits still pass. New dependencies should normally be rejected.

## 16. Common maintenance tasks

### Add an inventory display field

1. Confirm that it is not a product key, account, tenant, or unnecessary identifier.
2. Add the explicit field to both the WMI query and projected-field allowlist; never change the query to `SELECT *`.
3. Update the model, reader mapping, UI presentation, and fail-closed behavior.
4. Add mapping, missing/invalid-value, and English-UI tests.

### Change eligibility

First express the allow and deny matrix as fixtures around `LicenseEligibilityEvaluator`, then change implementation. New unknown, mixed, duplicate, invalid-ID, or provider-conflict conditions must default to read-only. Never bypass the evaluator with UI name-string logic.

### Support a new Office installation path or version

Accept only a fixed path confirmed by official Microsoft documentation. Update the candidate allowlist, elevated exact-path policy, installation-root-based `System32`/`SysWOW64` script-host selection, non-authoritative fallback registry view, reparse/ACL tests, ambiguity scenarios, compatibility tables, and both document languages. Never accept an arbitrary script path from the registry or user input.

### Add or change an elevated action

This is a high-risk change. Review the canonical CLI, validation before and after elevation, eligibility reread, per-target transaction, success reread, rollback, exit code, UAC count, and fakes together. An action requiring arbitrary parameters, product keys, or general-purpose elevation is out of scope.

### Add an error code

Use a stable uppercase underscore code grouped by subsystem, such as `WINDOWS_`, `OFFICE_`, or `VNEXT_`. The message should describe a safe, actionable result without an exception, raw output, full path, host, or identifier. An empty product collection and a failed read must not share presentation semantics.

### Change user-visible behavior

UI strings, source, errors, and GitHub templates use English. Update `README.md`, `README.en.md`, both languages of this guide, and relevant tests together. Both maintenance-guide languages should change in the same pull request.

## 17. Debugging guide

Start with:

```powershell
.\build.ps1 -Version 0.1.0 -KeepBuildOutput
```

Then follow the symptom:

- **Compilation or locked restore fails:** Confirm `dotnet --version` against `global.json` and make sure both lock files match the exact PackageReference. Do not hide a CI problem with an unlocked restore.
- **A test fails:** Run `tests\KmsClientManager.Tests\bin\x64\Release\net462\KmsClientManager.Tests.exe` directly. The first failure is usually closest to the broken security contract.
- **Inventory times out:** Use `InventoryError.Code` to identify the Windows, Office, or vnext subsystem. Validate cancellation and deadline behavior; do not remove the timeout or replace it with an infinite wait.
- **Office is ambiguous or its route is not reliably readable:** Check for multiple trusted scripts, provider conflicts, or modern `SoftwareLicensingProduct` omitting an exact eligible ID, returning a duplicate ID, or reporting different routes across IDs. Registry values are a hidden, non-authoritative fallback and cannot override this result. ACL, path, and host details can be sensitive; inspect them locally in an authorized environment and do not paste them into a public issue.
- **M365 has no data:** Distinguish an absent script from a `VNEXT_*` error. Never save raw diagnostic output; reproduce parser defects with a synthetic fixture.
- **UAC is cancelled or fails to start:** Confirm that error 1223 cancellation is distinct from other startup failures and that the normal process does not request UAC a second time.
- **An operation reports failure:** Use the safe code to distinguish apply, route reread, activation reread, and rollback failures. Do not interpret exit code zero as activation.
- **A trusted path is rejected:** Inspect canonical location, reparse points, owner, and ACL. Do not weaken policy for one computer.

Persistent logging is prohibited. Prefer a debugger and synthetic data for temporary instrumentation. Any temporary output must exclude raw licensing data and must be removed before commit.

## 18. Release checklist

### Before the tag

- [ ] The change remains within legitimate KMS client administration and adds no product key, public host, arbitrary command, or general-purpose elevation.
- [ ] The worktree contains only intended source and documentation, with no EXE, ZIP, `dist`, `bin`, `obj`, log, IDE state, or sensitive data.
- [ ] UI, source, tests, and GitHub documents are English; both READMEs and both maintenance guides remain aligned.
- [ ] Retake the README application image from a sanitized environment after any relevant UI change. It must contain no internal host, account, tenant, product key, or organization data, and it must show the safe initial state with eligible targets unselected and action buttons disabled.
- [ ] Run the target version through `build.ps1` on a clean x64 Windows system; locked restore, audit, tests, English checks, and size checks all pass.
- [ ] `dist` contains one x64 EXE, its file version is `MAJOR.MINOR.PATCH.0`, and it is no larger than 2 MiB.
- [ ] Perform a read-only startup/refresh smoke test on an authorized test machine and confirm no UAC prompt, UI freeze, or persistent file.
- [ ] If a change-operation smoke test is needed, use only an organization-authorized KMS client and internal infrastructure, then verify the success reread and failure rollback.
- [ ] Security or privacy work was handled privately under `SECURITY.md`; public notes contain no undisclosed vulnerability details.

### Create and verify the Release

- [ ] Create an exact `vMAJOR.MINOR.PATCH` tag and confirm it points to the reviewed commit.
- [ ] Wait for the Release workflow to rebuild from the tag; do not upload an unverified substitute local EXE.
- [ ] Confirm that the Release contains only the versioned EXE and `SHA256SUMS.txt`, and that notes include the unsigned/SmartScreen warning.
- [ ] Download the Release assets, calculate SHA-256 independently, and compare the checksum and filename.
- [ ] Confirm that no ordinary CI artifact can be mistaken for the official binary.

## 19. Security invariants

No refactor, optimization, or feature may break these conditions:

1. Normal inventory needs no UAC. Only an explicitly selected change or activation elevates, once.
2. Only an existing, unambiguously classified Volume KMS Client is writable. Retail, OEM, MAK, Subscription, mixed, unknown, and unreliable states are always read-only.
3. Full or partial product keys are never queried, displayed, entered, stored, or forwarded.
4. WMI queries only required fields and has row and time limits; Office route queries are additionally pinned to the modern provider and the exact canonical eligible ID set. Unknown, missing, duplicate, or timed out is neither success nor proof that a product is absent.
5. Microsoft 365 is always read-only. Its model retains only product/type/state, raw diagnostics are never persisted, and the elevated process never runs it.
6. Host and port are revalidated in normal and elevated processes. Shell text, URLs, paths, Unicode, and IPv6 literals are rejected.
7. The elevation CLI is a fixed allowlist grammar with no arbitrary commands, script paths, remote targets, credentials, or keys.
8. Official Office and PowerShell tools come from fixed paths and pass containment, reparse, owner, and ACL checks, repeated after elevation. The Office script host is fixed to x64 `System32` or x86 `SysWOW64` from the trusted installation root and is never searched through `PATH`.
9. Windows calls only fixed Software Licensing WMI methods. A present nonzero `ReturnValue` is a failure, while missing output/`ReturnValue` is indeterminate; neither can bypass the postcondition. Office calls only `/sethst`, `/setprt`, `/remhst`, and `/act`.
10. Success is proven by re-reading the route and licensing state; a Windows silent no-op must fail closed, and Office must use the modern provider, a fresh exact ID set, and fresh eligibility. A non-authoritative registry value, process startup, missing method output, or exit code zero is insufficient.
11. Route changes are per-target transactions. Windows and Office rollback must be verified by rereading state; Office route retry re-reads only and never resends a mutation, and rollback is verified by the same provider. A failure rolls back only that target and does not undo another target's verified success.
12. The application creates no configuration, persistent log, telemetry, background service, scheduled task, automatic updater, or secret store.
13. Automated tests use only fakes and sanitized fixtures and never touch real KMS configuration.
14. The deliverable is one small x64 EXE. Binaries are published only through GitHub Releases and never committed.
15. Full Action SHAs, minimum permissions, locked restore, NuGet audit, and checksum generation remain enforced.

If a requirement conflicts with any invariant, reject it or create a separate project instead of adding an exception switch to KMS Client Manager.

## 20. Documentation maintenance

When usage, compatibility, permissions, security boundaries, builds, or publication changes, update all applicable documents in the same pull request:

- `README.md` and `README.en.md`.
- `MAINTENANCE.md` and `MAINTENANCE.en.md`.
- `CONTRIBUTING.md`, `SECURITY.md`, and GitHub templates when applicable.

Traditional Chinese is the primary user and maintenance documentation; the English editions must remain functionally equivalent. Class names, error codes, button text, and command-line grammar remain in their original English even in the Chinese guide so maintainers can match them directly to source.
