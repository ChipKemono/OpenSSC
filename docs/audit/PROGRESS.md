# Audit progress

Branch: `audit/refactor`. Read this first when resuming.

## Status (2026-12-22)

| Phase | State |
| --- | --- |
| 1. Understand | Done: [ARCHITECTURE.md](ARCHITECTURE.md), [PROTOCOLS.md](PROTOCOLS.md) |
| 2. Audit | Done: [FINDINGS.md](FINDINGS.md), with the status of each finding and the protocol questions |
| 3. Tests | Mostly done: 1,201 tests (110 before). The Music Centre protocols still need their byte tests merged |
| 4. Refactor | Mostly done: see the open findings |
| 5. Report | Not started. No measurements after the changes yet |

Last full run, on the merged code: 0 failed, 0 warnings.

## Next

1. Merge `audit/tests-mc` (byte tests for Tandem and MC1, written against `9b404c5`). Expect to adapt them to later fixes. Then list them in the test matrix.
2. Finish or drop the last commit of `audit/fix-views` (flyout colours in high contrast, untested). Everything before it is merged.
3. Open findings: U38, U44, U46, U47, U48, and the message for Music Centre cards in U01.
4. Review the whole diff `afd1d08..HEAD`. A review was begun and stopped without a result. The Bluetooth project needs it most: it has almost no tests. The start-up and accessibility fixes have not been reviewed by anyone but their author.
5. Measure again with `tools/Measure-App.ps1` on a Release build and compare with the baseline. Run `tools/Test-Coverage.ps1`.
6. Write `REPORT.md`, with a checklist for real devices.

Recommend only: Avalonia 12.2.2, xunit.v3 4.0.4.

## Baseline (commit `024e633`)

The repository had no commits. `3ab8af7` holds what was staged, `024e633` the later changes in the working tree.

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
