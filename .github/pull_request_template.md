## Summary

Describe the problem and the user-visible result of this change.

## Change type

- [ ] Bug fix
- [ ] Feature
- [ ] Refactor or maintenance
- [ ] Tests
- [ ] Documentation
- [ ] CI or release

## Validation

- [ ] I ran `./build.ps1 -Version 0.1.0` successfully.
- [ ] I added or updated deterministic tests for changed behavior.
- [ ] Tests use fakes or sanitized fixtures and do not modify real activation state.
- [ ] The Release output remains one x64 EXE within the size limit.

## Licensing and security boundaries

- [ ] The change is limited to authorized, legitimate Volume KMS Client administration or read-only status inspection.
- [ ] It does not add product keys, license conversion or bypass, public KMS hosts, network scanning, remote activation, credentials, or arbitrary commands or paths.
- [ ] Eligibility, endpoint validation, trusted paths, UAC boundaries, verification, rollback, and redaction remain fail-closed.
- [ ] No keys, credentials, internal endpoints, identities, raw licensing output, binaries, or generated files are included.

## Documentation

- [ ] User-facing behavior is documented in both `README.md` and `README.en.md`, or no README update is needed.
- [ ] Source, UI, errors, comments, issue content, and this pull request are in English.

Report vulnerabilities privately according to [SECURITY.md](../SECURITY.md), not in a pull request.
