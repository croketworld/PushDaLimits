# Phase 2 deep audit

**Audit date:** 2026-12-03<br>
**Branch:** `dev`<br>
**Starting commit:** `2b90b07` (`Aplicado nivel de análisis "Todo lo más reciente"`)<br>
**Scope:** Phase 2 local Git status and repository discovery, plus the recent CLI/.NET 11 analysis changes.

## Executive result

`PushDaLimits.Core.Git` was present and connected to the CLI. The Phase 2 feature set was broader than the first review captured, but its latest CLI refactor had introduced functional regressions that the existing test suite exposed. The review also found an early-stop bug in bounded discovery and an OS-dependent test comparison.

All findings below have been fixed. The final Release rebuild reports **0 warnings and 0 errors** with `AnalysisLevel=latest-all`; the complete test suite passes **63/63 tests**. No Phase 2 defect remains open in this audit.

## Findings and resolutions

| ID | Severity | Finding | Resolution and regression coverage |
|---|---|---|---|
| P2-AUD-01 | Critical | `CliApplication.RunAsync` parsed scripted commands but its dispatch switch only broke out of each case. Commands returned success without invoking `ExecuteAsync`, leaving output empty and configuration unchanged. | Dispatch now executes each parsed operation and returns its real result. Existing configuration and Git CLI contract tests cover the command paths. |
| P2-AUD-02 | High | With redirected stdin, the menu path wrote a usage error and then still called `RunMenuAsync`. A regular menu session also emitted that redirected-input error. | Redirected input now returns exit code 2 before opening the menu. Interactive input proceeds without a false error. Contract tests cover both cases. |
| P2-AUD-03 | High | Exception mapping was attached only to the menu branch. Scripted configuration and Git failures could escape the CLI boundary, so JSON output and stable exit codes were skipped. | Expected configuration, discovery, Git, and cancellation exceptions are mapped at the shared execution boundary. JSON failures go to stdout; human failures go to stderr. Tests cover invalid configuration, missing projects, Git failure, and invalid JSON-mode arguments. |
| P2-AUD-04 | High | The menu discovery depth condition had inverted/combined checks. A blank depth did not select the documented default, and valid supplied values could be rejected. | `TryParseDepth` now handles blank input as depth 3 and validates only supplied values. A menu contract test checks the default. |
| P2-AUD-05 | High | Discovery stopped its queue loop as soon as the scheduling budget was reached, even when directories already inside the budget were waiting to be visited. Results could omit valid repositories without visiting the scheduled candidates. | Discovery drains the bounded pending queue and refuses to schedule beyond its directory budget. The budget test verifies the exact number of visited directories and the truncation signal. |
| P2-AUD-06 | Medium | Discovery tests compared absolute paths with case-sensitive string equality. On Windows, Git may return a path with different casing from the original argument, causing false test failures despite equivalent paths. | Path assertions now use an OS-appropriate `StringComparer`. |
| P2-AUD-07 | Medium | Git root output used `TrimEnd('\r', '\n')`, which could remove newline characters that belong to a valid POSIX directory name. | Git output handling now removes one protocol line ending only. A test covers a repository whose directory name ends in a newline on platforms that support it. |
| P2-AUD-08 | Medium | A truncated `git rev-list` result could still be parsed as a valid ahead/behind count. | Truncated comparison output now yields `Unavailable` with a warning instead of reporting potentially partial counts. |
| P2-AUD-09 | Medium | Discovery warning limiting could return one entry beyond its configured maximum. | The omission notice now occupies the final warning slot. |
| P2-AUD-10 | Medium | Human project output and not-found diagnostics wrote untrusted display names, paths, or IDs directly to the terminal, allowing control characters to alter the visible output. | Human-readable project values and diagnostics escape control characters. JSON continues to use the JSON serializer. Regression tests cover output fields and show/remove errors. |
| P2-AUD-11 | Medium | `ProjectRegistry` owned a `SemaphoreSlim` but had no disposal contract. | The registry implements `IDisposable`; the CLI host and tests dispose it at their lifetime boundary. |
| P2-AUD-12 | Low | The CLI had an unused `ConfigurationResult` wrapper and the Core `IConfigurationResult` abstraction was not consumed by a use case. | Removed the dead wrapper and interface. Validation result and validation exception retain their focused contracts. |
| P2-AUD-13 | Low | The menu and parser repeated validation and duplicated the `show`/`status` argument handling. | Replaced the inverted boolean with a named depth parser and extracted shared project-ID and key/value option parsing. |

## Phase 2 coverage review

The audit confirmed that the Core Git layer already contains `GitStatusService`, `IGitRepositoryInspector`, `IRepositoryDiscovery`, the repository snapshot/state models, and typed Git failures. Infrastructure uses argument lists, a fixed working directory, output bounds, cancellation, timeouts, porcelain `-z` parsing, and validated repository roots. Status compares only with local tracking refs and does not fetch. Discovery is candidate-only, bounded by depth/directories/results, skips generated directories, and does not traverse directory reparse points.

The Phase 2 test suite now explicitly covers:

- Clean and dirty trees, staged/unstaged/untracked paths, conflict paths, Unicode names, and a bounded path list with total counts.
- Branch, detached HEAD, unborn repository, exact commit SHA, linked worktree, moved registration, and non-repository failures.
- No upstream, missing tracking reference, equal/ahead/behind/diverged ancestry, and no-fetch freshness wording.
- Git process timeout and stdout/stderr limits.
- Discovery depth and directory budget, linked worktrees, false `.git` markers, excluded directories, and reparse points.
- CLI command execution, JSON success and failure output, redirected stdin, menu discovery defaults, and terminal-safe human output and errors.

## `latest-all` analyzer cleanup

A forced Release rebuild at the start of the audit produced 442 warnings. The counts below are the original warning totals, before fixes.

| Rule | Count | Resolution |
|---|---:|---|
| CA2007 | 272 | Added `ConfigureAwait(false)` to application/library awaits. |
| CA2016 | 76 | Propagated cancellation tokens to async reads/writes. |
| CA1307 | 30 | Made string comparison intent explicit; used ordinal path/string comparisons. |
| CA1032 | 14 | Added standard exception constructors with meaningful typed defaults. |
| CA1859 | 12 | Used concrete collection types for private implementation parameters. |
| CA1515 | 10 | Made CLI-only types internal and granted test access through `InternalsVisibleTo`. |
| CA1031 | 4 | Removed broad catches; map expected exception types and let unexpected failures retain their stack. |
| CA1305 | 4 | Made control-character formatting culture invariant. |
| CA1512 | 4 | Used `ArgumentOutOfRangeException.ThrowIfNegativeOrZero`. |
| CA1822 | 4 | Made stateless parsing and validation operations static. |
| CA1001 | 2 | Added explicit disposal for the registry's semaphore. |
| CA1002 | 2 | Changed the public project collection to `Collection<T>`. |
| CA1308 | 2 | Used invariant uppercase normalization for command dispatch. |
| CA1508 | 2 | Removed an impossible dispatch condition during the CLI rewrite. |
| CA1849 | 2 | Used asynchronous file I/O in tests. |
| CA1852 | 2 | Removed the unused CLI result wrapper. |
| **Total** | **442** | **0 warnings after the final forced Release rebuild.** |

No analyzer rules were globally disabled or suppressed to obtain the clean build.

## Final verification

- `dotnet build PushDaLimits.sln -t:Rebuild -c Release --no-restore --disable-build-servers -m:1 -v:minimal` — passed; 0 warnings, 0 errors.
- `dotnet test PushDaLimits.sln -c Release --no-build --no-restore --disable-build-servers -m:1 -v:minimal` — passed; 63 tests, 0 failures.
- `dotnet format whitespace PushDaLimits.sln --verify-no-changes --no-restore -v minimal` — passed.
- CLI smoke: config init and JSON project list returned 0; missing project JSON returned 2 with `project.not_found`; redirected menu returned 2 without prompting.

## Handoff

Phase 2 is complete and audited. Continue with Phase 3 in [ROADMAP.md](ROADMAP.md): define the versioned Markdown exchange contract, then implement strict parsing, atomic reports, request lifecycle, and idempotent processing tests. MCP and Agent Skills remain scheduled only after the core CLI workflow is operational.
