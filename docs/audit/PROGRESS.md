# Audit progress

Branch: `audit/refactor`. Read this first when resuming.

## Status

| Phase | State |
| --- | --- |
| 1. Understand | Done: baseline, [ARCHITECTURE.md](ARCHITECTURE.md), [PROTOCOLS.md](PROTOCOLS.md) |
| 2. Audit | In progress: findings go to `FINDINGS.md` |
| 3. Tests | Not started |
| 4. Refactor | Not started |
| 5. Report | Not started |

## Baseline (commit `024e633`)

The repository had no commits. `3ab8af7` holds what was staged, `024e633` the later changes in the working tree.

| Check | Result |
| --- | --- |
| `dotnet build OpenSSC.sln --no-incremental` | 0 warnings, 0 errors |
| `dotnet test --solution OpenSSC.sln` | 110 passed, 0 failed, 0 skipped (Core 12.6 s, App 15.5 s) |
| Vulnerable packages | none |
| Outdated packages | Avalonia 12.1.6 → 12.2.2, xunit.v3 4.0.3 → 4.0.4 |
| Start-up to responsive window | median 984 ms (950 to 1044, 7 launches) |
| Idle CPU, window open / in background | 0.73 % / 0.42 % of one core |
| Working set, window open / in background | 232.6 MB / 167.6 MB |
| Private memory, window open / in background | 140.9 MB / 87.3 MB |

Measured with [tools/Measure-App.ps1](../../tools/Measure-App.ps1) on a Release build in demo mode.

## Rules

- No device is contacted by any test or measurement.
- Bytes sent to devices don't change in the refactor.
- Test and build before each commit.

## Log

- 2026-12-22: baseline, architecture and protocol documents, measuring script.
