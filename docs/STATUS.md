# Development status

**Last updated:** 2026-12-04<br>
**Current phase:** Phase 3 complete; Phase 4 — Test profiles and result history is next<br>
**Active branch:** `dev` (local)<br>
**Publication:** Local commits only; do not push. The repository owner publishes to origin.

## Current product state

PushDaLimits is a public MIT-licensed .NET 11 console application. It has a Visual Studio solution with CLI, Core, Infrastructure, and xUnit test projects. The app supports project registration, read-only local Git inspection and bounded repository discovery, compact state reports, and a strict local Markdown exchange for the read-only `refresh-state` action. It does not yet run configured test profiles, call GitHub, publish branches, manage pull requests, or expose MCP tools/Agent Skills.

The solution targets `net11.0` and keeps `AnalysisLevel=latest-all`. Agents may create commits in a project repository; PushDaLimits never creates or rewrites project commits.

## Completed phases

### Phase 0 — Charter and repository bootstrap

- Established the MIT-licensed repository, .NET 11 Visual Studio solution, public README baseline, and documentation/handoff structure.
- Configured the local repository and origin. This agent does not push.

### Phase 1 — Application foundation

- Added Core, Infrastructure, and xUnit v3/VSTest projects.
- Implemented versioned JSON configuration, project add/list/show/remove, validation, atomic persistence, interactive menu, non-interactive CLI, structured JSON output, and stable initial exit codes.
- Added `PUSHDALIMITS_CONFIG_PATH` and Visual Studio debugging guidance.

### Phase 2 — Local Git state

- Implemented bounded Git invocation and read-only snapshots for repository root, branch/detached state, HEAD, worktree changes, remote/upstream, and cached ahead/behind comparison. Status never fetches.
- Added bounded repository discovery, including linked worktrees, without auto-registration.
- Deep-audited and corrected Git/CLI behavior, path/output escaping, and discovery limits. See [Phase 2 deep audit](PHASE2_AUDIT.md).

### Phase 3 — Agent exchange and Markdown state

- Added schema v1 parsing for UTF-8 Markdown envelopes: 64 KiB input cap, strict JSON, exact required fields, duplicate/unknown field rejection, safe IDs, SHA/timestamp checks, and inert trailing context.
- Added the project `allowedAgentActions` list. Missing fields in existing version 1 configs default to empty; new projects enable no actions unless explicitly opted in.
- Implemented only `refresh-state`, which requires a registered matching project, explicit action permission, current branch, and expected HEAD SHA. It inspects Git and writes reports; it does not modify the repository or contact GitHub.
- Added per-project cross-process lock, inbox claims/recovery, queue and batch bounds, contained paths, reparse-point checks, atomic output files, idempotency lookup, and Markdown/JSON receipts.
- Added deterministic compact Markdown/JSON state projections and `project sync`, `project process-requests`, and `project request-status` in both scripted CLI and interactive menu.
- Added parser fixtures; service, storage, policy, config compatibility, and CLI/menu tests. Requests with malformed content or stale state leave project Git data untouched.
- Phase boundary commit: `feat: add agent exchange protocol` on the local `dev` branch.

## Verification

- .NET SDK 11.0.100 is available in the development environment.
- Full Release rebuild: `dotnet build PushDaLimits.sln -t:Rebuild -c Release --no-restore --disable-build-servers -m:1 -v:minimal` — **0 warnings, 0 errors**.
- Full Release test suite: **101 passed, 0 failed, 0 skipped**.
- Whitespace format verification: `dotnet format whitespace PushDaLimits.sln --verify-no-changes --no-restore -v minimal` — passed.
- `git diff --check` — passed.
- Manual CLI smoke on a disposable Git repository: config init, project registration with explicit permission, v1 request processing, state Markdown/JSON generation, and request status lookup — passed.
- Repository `docs/` and the configured external documentation mirror were synchronized and SHA-256 checked for every Markdown file.
- No GitHub API calls, live credentials, pushes, or mutations to a real project repository were used.

## Implemented command surface

~~~text
config init
project add --id <id> --name <name> --repo <path> --exchange-dir <path> [--remote <name>] [--allow-agent-action <action>]
project list [--json]
project show <id> [--json]
project remove <id>
project status <id> [--json]
project discover --root <path> [--max-depth 0-20] [--json]
project sync <id> [--json]
project process-requests <id> [--json]
project request-status <id> <request-id> [--json]
~~~

Request-level rejection/failure results are written as receipts inside a successful `process-requests` batch response. Exit code 5 indicates an agent-exchange storage or lock failure; exit code 130 indicates cancellation.

## Current limitations and deferred work

- The only supported agent request action is read-only `refresh-state`. Test and GitHub actions remain unavailable.
- No automatic file watcher, process-all-projects command, workflow chains, or service/background daemon exists yet.
- Git status compares with local tracking refs only and does not fetch.
- Exchange files stored inside a project working tree can appear in Git status; exclude the selected exchange directory if that is undesirable.
- MCP is planned only after the non-MCP core operational gate (Phase 8). Agent Skills and documented client setup adapters follow MCP in Phases 9–10.

## Next task: Phase 4 — Test profiles and result history

Start with [INDEX.md](INDEX.md), then read Phase 4 in [ROADMAP.md](ROADMAP.md), [TDD.md](TDD.md), [ARCHITECTURE.md](ARCHITECTURE.md), and the configuration contract. Implement project-owned named test profiles with executable and argument list kept separate, working directory, timeout, output bounds, and environment allowlist. Execute without a shell; store results and concise reports against the exact tested SHA; reject agent-supplied executable/argument overrides; mark results stale when HEAD changes. Introduce request schema v2 for the configured `profile` field, retain v1 `refresh-state` processing, and keep strict per-version field validation. Add tests for schema compatibility, success, failure, timeout, cancellation, launch error, large output, argument preservation, redaction, and stale SHA. Update docs, STATUS, INDEX, mirror, and create a local phase commit before moving to Phase 5.

## Handoff rules

1. Read [INDEX.md](INDEX.md) and this file before changing code; inspect local Git status and history because status can lag edits.
2. Follow the active phase gate in [ROADMAP.md](ROADMAP.md) and keep Core independent of CLI/MCP transports.
3. Keep `AnalysisLevel=latest-all`; fix analyzer findings at the source. Run Release rebuild, full tests, format verification, and the phase's documented smoke checks.
4. Update repository docs and the configured external docs mirror after every phase; update STATUS and INDEX together.
5. Commit code and phase documentation locally at the phase boundary. Do not push this repository to origin.
6. Preserve the invariants: no arbitrary agent commands, no credentials in reports/config, and PushDaLimits does not create or rewrite project commits.
