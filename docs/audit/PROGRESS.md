# Audit progress

Branch: `audit/refactor`. Read this first when resuming.

## Status (2026-12-23)

| Phase | State |
| --- | --- |
| 1. Understand | Done: [ARCHITECTURE.md](ARCHITECTURE.md), [PROTOCOLS.md](PROTOCOLS.md) |
| 2. Audit | Done: [FINDINGS.md](FINDINGS.md), with the status of each finding and the protocol questions |
| 3. Tests | Done: 1,805 tests (110 before), listed in the test matrix in PROTOCOLS.md |
| 4. Refactor | Done: no finding is open. The changes were reviewed, the Bluetooth project line by line |
| 5. Report | Done: [REPORT.md](REPORT.md) |

Last full run, in Release on Linux: 0 warnings, 1,802 passed, 3 failed. The 3 test how Windows locks and replaces files.

## Next

Both need Windows, and the work moved to Linux before they could be done:

1. Run all tests, and `tools/Measure-App.ps1` on a Release build. Compare with the baseline below.
2. Go through the checklist in REPORT.md with real devices.

Recommend only: Avalonia 12.2.2, xunit.v3 4.0.4.

## Baseline (commit `7c351e8`)

The repository had no commits. `4dce4ef` holds what was staged, `7c351e8` the later changes in the working tree.

| Check | Result |
| --- | --- |
| `dotnet build OpenSSC.sln --no-incremental` | 0 warnings, 0 errors |
| `dotnet test --solution OpenSSC.sln` | 110 passed, 0 failed, 0 skipped (Core 12.6 s, App 15.5 s) |
| Coverage | 70.8 % of lines, 58.0 % of branches |
| Vulnerable packages | none |
| Start-up to responsive window | median 984 ms (950 to 1044, 7 launches) |
| Idle CPU, window open / in background | 0.73 % / 0.42 % of one core |
| Working set, window open / in background | 232.6 MB / 167.6 MB |
| Private memory, window open / in background | 140.9 MB / 87.3 MB |
| Size of a build of the app | about 570 MB (now 90 MB) |

Measured with [tools/Measure-App.ps1](../../tools/Measure-App.ps1) on a Release build in demo mode.

## Rules

- No device is contacted by any test or measurement.
- Bytes sent to devices don't change in the refactor.
- Test and build before each commit.
- The specification that comments cite as "spec §x.y" is no longer available. Use PROTOCOLS.md.
