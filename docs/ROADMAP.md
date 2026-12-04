# Development roadmap

**Roadmap owner:** CroketWorld<br>
**Updated:** 2026-12-04<br>
**Current phase:** Phase 5 — GitHub read-only integration<br>
**Publication:** Local commits only during this work; the owner will push to origin.

## How to use this roadmap

A phase is complete only when its acceptance gate is met, required tests pass, documentation is updated in both the requested working docs directory and the repository docs/ copy, STATUS.md and INDEX.md describe the same current state, and the phase is committed locally.

Each code phase follows the red / green / refactor cycle in [TDD.md](TDD.md). Do not begin a dependent phase while its predecessor's gate is open. If a design change is needed, record an ADR before implementation.

## Phase summary

| Phase | Name | Gate | Status |
|---|---|---|---|
| 0 | Charter and repository bootstrap | Public-ready skeleton, documentation, MIT license, Visual Studio solution, local origin configured | Complete |
| 1 | Application foundation | Core, project registry, CLI/menu shell, validated config | Complete |
| 2 | Local Git state | Reliable repo, branch, dirty, upstream, and ahead/behind snapshots | Complete |
| 3 | Agent exchange and Markdown state | Versioned inbox, reports, validation, idempotent processing | Complete |
| 4 | Test profiles and result history | Safe configured tests tied to exact commit SHA | Complete |
| 5 | GitHub read-only | PR, review, and checks snapshots with auth/rate-limit handling | Planned |
| 6 | Controlled GitHub writes | Existing-commit push and PR create/update under policy | Planned |
| 7 | Automation and operational menu | Watch/queue/locking and complete non-interactive workflows | Planned |
| 8 | Core application operational release | Full CLI/menu workflow, docs, packaging, no MCP dependency | Planned |
| 9 | MCP server | Local typed tools/resources over existing Core use cases | Planned |
| 10 | Agent Skills and installers | Portable skills plus reversible setup adapters for supported agents | Planned |
| 11 | Cross-agent validation and public release | Supported-client matrix, end-to-end acceptance, versioned release docs | Planned |

## Phase 0 — Charter and repository bootstrap

### Objective

Create the local MIT-licensed repository with a Visual Studio-debuggable .NET 11 console shell, public README, decision baseline, and complete navigation documents.

### Deliverables

- Standard Visual Studio solution and CLI project targeting net11.0.
- English public README and MIT LICENSE.
- Ignore/editor configuration and contribution instructions.
- Technical design, project brief, architecture, exchange contract, decision log, roadmap, status, and index.
- Requested working documentation copy synchronized with tracked repository docs/.
- Local Git repository on main and origin set to the provided empty GitHub URL. No push.

### Acceptance gate

- The solution builds with the installed .NET 11 SDK.
- The CLI launches and prints a truthful bootstrap message.
- The README clearly says which functionality exists and which is planned.
- The index provides a first route for a human or AI agent to understand purpose, architecture, current state, and next task.
- All internal document links resolve in the repository copy.
- Both docs directories contain the same named planning files.
- A local phase commit exists and is recorded in STATUS.md.
- No remote refs were pushed.

### Documentation to update

All phase 0 documents and both copies of docs/STATUS.md. Add later decisions as ADRs.

### Expected commit

- chore: bootstrap PushDaLimits repository

## Phase 1 — Application foundation

### Objective

Build the maintainable .NET core, validated user configuration, project registry, and interactive/non-interactive CLI shell.

### Scope

- Add Core, Infrastructure, and xUnit unit-test projects to the Visual Studio solution.
- Define project registration, versioned configuration contracts, structured validation issues, and service composition.
- Implement CLI parsing, help, human/JSON output, stable initial exit codes, and menu navigation.
- Load and save versioned user configuration. Validate duplicate IDs, missing or relative paths, duplicate paths, invalid exchange roots, and unsupported schema versions.
- Add project add/list/show/remove flows. Removal must not delete project or exchange files and must allow recovery from a moved/removed project path.
- Keep secrets out of configuration and keep Git/GitHub operations out of this phase.

### TDD and verification

- Tests first for config roundtrip, missing/invalid configuration, duplicate project IDs, path rules, command parsing, JSON output, exit codes, and removal safety.
- Verify non-interactive commands never prompt for stdin.
- Verify the menu and CLI use the same ProjectRegistry service.
- Build and run the test suite on Windows; cross-platform CI setup can start here.

### Acceptance gate

- A clean user config can be initialized with config init.
- Projects can be registered, listed, shown, and unregistered without changing repository contents.
- Invalid config returns a stable error and an actionable message.
- The standard Visual Studio solution builds with Core references available to the CLI for debugging.
- The CLI and menu can be used without Git or GitHub operations.

### Documentation and commit

Update the public README, reusable README template, TDD, architecture, configuration contract, STATUS, and INDEX. Keep both requested documentation copies synchronized. Commit locally: feat: add project registration and configuration CLI.
## Phase 2 — Local Git state

### Objective

Provide an accurate local repository snapshot and reliable detection of committed work not yet published.

### Scope

- Resolve repository roots, including .git file/worktree cases.
- Read branch, detached state, HEAD SHA, staged/unstaged/untracked state, selected remote, upstream, and ahead/behind.
- Distinguish no upstream, missing local tracking ref, unavailable comparison, equal, ahead, behind, and diverged. Report remote freshness as unknown because status never contacts the network.
- Add explicit bounded project discovery; registration remains authoritative.
- Do not fetch or mutate automatically in a status query.

### TDD and verification

- Temporary repositories and local commit graphs for clean, dirty, staged, unstaged, untracked, ahead, behind, diverged, detached, no-upstream, missing tracking ref, renamed-branch, unborn, and worktree cases.
- Test unusual paths, spaces, non-ASCII, and NUL-delimited porcelain parsing.
- Test non-Git directories and deleted/moved registrations.
- Confirm Git calls use argument lists and timeouts.

### Acceptance gate

A status report accurately describes local facts and indicates when remote ancestry cannot be determined. The report identifies the exact HEAD SHA and never conflates uncommitted changes with pending commits.

Status compares only with the locally cached upstream ref and performs no fetch. A missing ref is reported as missing; the app does not label the machine offline without a network attempt. Discovery is bounded, skips excluded directories and reparse points, and never auto-registers results.

### Documentation and commit

Update ARCHITECTURE, TDD Git behavior, configuration, README current capabilities and examples, STATUS, and INDEX. Keep both documentation copies synchronized. Commit locally: feat: inspect local git state.

## Phase 3 — Agent exchange and Markdown state

### Objective

Let agents consume compact state and submit safe, structured requests through their project exchange directory.

### Scope

- Implement strict versioned request parsing from Markdown JSON metadata.
- Implement request lifecycle, size/path checks, schema validation, deduplication, expected SHA, registered action allowlist, and receipts.
- Generate state Markdown and JSON projections atomically.
- Add process-requests and request status commands.
- Use a deterministic serializer and bounded outputs.
- Keep user content out of shell arguments and tool policy.

### TDD and verification

- Valid/invalid fixtures, unknown versions, duplicate IDs, stale SHA, unregistered project, path traversal, oversized input, malformed comment, unexpected fields, partial writes, duplicate processing, and output escaping.
- Assert every rejected request leaves the repository unchanged.
- Assert report SHA and time are always present.
- Test both the configured external exchange path and a path inside a temporary repository.

### Acceptance gate

An agent can write a supported v1 request, the app validates the registered project, explicit action allowlist, branch, and expected HEAD, processes it once, and writes deterministic state and receipt projections. Replays return the original receipt. Arbitrary Markdown context is never executed. Phase 3 implements only the read-only `refresh-state` action; no GitHub operation, test runner, or repository mutation is part of this gate.

### Documentation and commit

Update AGENT_EXCHANGE schema, examples, supported actions, security rules, README workflow, STATUS, INDEX, and compatibility fixtures. Commit locally: feat: add agent exchange protocol.

## Phase 4 — Test profiles and result history

### Objective

Run named project-owned test profiles and report outcomes against the exact tested commit.

### Scope

- Add profile configuration with executable and argument list, working directory, timeout, output bounds, and environment allowlist.
- Add request schema v2 for the configured `profile` field; preserve v1 `refresh-state` compatibility and strict per-version field validation.
- Execute without a shell; capture exit code, duration, cancellation, and bounded logs.
- Store results and report summaries keyed by profile and commit SHA.
- Do not accept executable/argument overrides from agent requests.
- Mark a result stale if HEAD changed since the run.

### TDD and verification

- Keep fixture and compatibility tests for both v1 refresh requests and v2 test-profile requests.
- Success/failure/timeout/cancel/start failure/large output paths.
- Verify separate arguments survive spaces and special characters.
- Verify output and errors are bounded and secrets redacted.
- Verify a changed HEAD makes prior success stale.
- Use a harmless test helper executable, never a project-provided arbitrary command from the inbox.

### Acceptance gate

The project owner can configure a profile, invoke it by name interactively or through CLI/request, and get a compact, truthful result tied to a SHA.

### Documentation and commit

Updated the profile configuration contract, v1/v2 agent exchange contract, README examples, TDD, architecture, status, and index. Added the harmless `PushDaLimits.TestProcess` executable to exercise real process behavior without running project-provided commands from a request.

Phase gate: Release rebuild passed with **0 warnings and 0 errors**; **130 tests passed**; manual CLI smoke passed for profile add/list, direct execution, SHA-bound reports, and a schema v2 request. Format verification, documentation mirror check, and local commit are recorded in STATUS.md.

## Phase 5 — GitHub read-only integration

### Objective

Show accurate remote state without enabling remote mutations.

### Scope

- Resolve GitHub.com and configured Enterprise hosts from selected remotes.
- Choose and document a credential integration that avoids plaintext token storage.
- Read branch/commit association, open/closed PR, reviews, and check/CI summaries.
- Add pagination, rate-limit, missing-auth, permission, and offline behavior.
- Cache only with explicit freshness and invalidate by branch/commit changes.

### TDD and verification

- Mock HTTP fixtures for success, empty results, pagination, permissions, rate-limit reset, server error, and stale cache.
- Validate API responses against typed models.
- Ensure no credential appears in logs, error output, Markdown, JSON, or snapshots.
- Keep live smoke checks opt-in and read-only.

### Acceptance gate

The status report combines local facts with remote PR/check facts and visibly reports when GitHub is unavailable or stale. No remote write endpoint is called.

### Documentation and commit

Record GitHub client/auth choice in ADR, update README setup, TDD API behavior, API permissions, STATUS, INDEX, and test fixtures. Commit locally: feat: read github pull request status.

## Phase 6 — Controlled GitHub writes

### Objective

Publish already-created local commits and manage pull requests under explicit per-project policy.

### Scope

- Push an existing branch only after clean preflight checks, expected SHA validation, remote resolution, and policy authorization.
- Create or update an existing PR idempotently; derive body from explicit configured/template data and request context, not a full diff by default.
- Add dry-run and operation receipts.
- Protect default branch and prohibit force push, remote reset, merge, delete, and commit creation in the initial release.
- Reconcile remote state before retrying uncertain mutations.

### TDD and verification

- Policy denial, missing upstream, dirty worktree policy, wrong branch, stale SHA, divergent history, already-pushed branch, existing PR, PR creation retry, auth failure, and interrupted request.
- Use a local bare remote for Git push tests.
- Mock GitHub writes; do not require live credentials or mutate a public repo in normal tests.
- Verify app never invokes git commit or history rewriting commands.

### Acceptance gate

An authorized request can push the exact already-committed SHA and ensure one PR without creating duplicates. A stale or disallowed request fails closed and leaves the remote unchanged.

### Documentation and commit

Update permission matrix, CLI and agent request contracts, security review, README examples, STATUS, INDEX, and ADRs. Commit locally: feat: publish branches and manage pull requests.

## Phase 7 — Automation, watcher, and complete menu

### Objective

Make repeated and chained operations reliable in interactive and unattended local workflows.

### Scope

- Finish the menu across all supported operations.
- Add process-requests --all, sync --all, explicit action chains, --format json, --dry-run, and non-interactive behavior.
- Add watch mode with debouncing, startup reconciliation, graceful shutdown, and status output.
- Add per-repository and cross-process locks, operation log, bounded retry/recovery, cancellation, and idempotency.
- Document Task Scheduler/cron examples; avoid a privileged background service.

### TDD and verification

- Multiple requests arrive, watcher sees partial writes, same request is delivered twice, process exits while work is pending, lock contention, restart recovery, cancellation, and long-running action cases.
- Ensure CLI, menu, and watcher use identical application services.
- Test actions never prompt when running without a terminal.
- Confirm only configured roots are watched.

### Acceptance gate

The full supported workflow can be run manually, in a script, or as a local watch process; operations survive restart with clear pending/terminal state and no duplicate remote side effects.

### Documentation and commit

Update command reference, watch/config guide, operational examples, CLI exit map, STATUS, INDEX, and troubleshooting. Commit locally: feat: automate project workflows.

## Phase 8 — Operational core release gate

### Objective

Declare the non-MCP app operational before starting agent-protocol integration.

### Scope

- Complete the end-to-end flow: register project, inspect branch, run profile, read GitHub state, process validated request, push an existing commit, ensure PR, and refresh state.
- Review README, LICENSE, docs links, error text, first-run setup, user-data paths, and upgrade/config migration behavior.
- Add Release build and test workflow, code quality checks, and packaging decision.
- Test Visual Studio debugging and CLI use from a clean clone.
- Publish local release artifacts only as appropriate; do not publish or push the repository.

### TDD and verification

- Full local end-to-end suite with temporary repo and mocked GitHub.
- Manual checklist on clean configuration and a disposable GitHub test repository, if credentials are explicitly available.
- Security review for paths, shell, credentials, Markdown, logs, remote effects, and user agent config.
- Record any unavailable real-host check instead of assuming it passed.

### Acceptance gate

All first-release core use cases work without MCP; phase documentation, tests, and local package instructions are complete. This gate is mandatory before Phase 9.

### Documentation and commit

Update release readiness checklist, supported OS/dependencies, troubleshooting, README status, STATUS, INDEX, and security notes. Commit locally: release: operational core.

## Phase 9 — MCP server

### Objective

Expose already-operational use cases as a local MCP server without duplicating core rules.

### Scope

- Add MCP host using a maintained .NET MCP SDK selected at phase start.
- Start with local stdio transport and documented per-client config.
- Expose narrow read and mutation tools, resource templates for compact state and receipts, and optional prompts only where useful.
- Use typed JSON schemas, bounded results, cancellation, operation IDs, and existing project policies.
- Do not expose a generic shell/Git command tool or arbitrary file access.

### TDD and verification

- Protocol initialize/list/call/read flows, invalid argument schema, unknown project, policy denial, stale SHA, cancellation, large output, process shutdown, and exception mapping.
- Integration client tests call the same application service as CLI.
- Confirm stdout is reserved for MCP protocol traffic; diagnostics go to stderr.
- Test no credentials or full diffs leak in tool outputs.

### Acceptance gate

At least one compatible MCP client can inspect project state and perform one policy-approved operation through the same Core flow as CLI. Remote effects are clearly described and policy-enforced.

### Documentation and commit

Update MCP tool catalog, schemas, transport/config examples, security boundaries, compatibility matrix, README, STATUS, and INDEX. Commit locally: feat: expose local mcp server.

## Phase 10 — Portable Agent Skills and setup adapters

### Objective

Teach supported agents to use MCP workflows and make skill/server setup practical across clients.

### Scope

- Add standard skills directories with SKILL.md metadata and focused workflows.
- Add a setup command or installer adapter for each explicitly supported agent, using documented MCP config and skill-discovery paths.
- Support install, verify/doctor, update, and uninstall with safe ownership markers, backup, no overwrite of user files, and scope selection.
- Offer manual install instructions where automation is not stable/documented.
- Optionally package a plugin for products with a compatible bundle format, while retaining portable standard files.
- Publish a client capability matrix and pin the skills package version.

### TDD and verification

- Validate each skill against Agent Skills schema tooling.
- Activation/decline examples for direct, indirect, ambiguous, and unsupported requests.
- Test agent configuration adapters against temporary home directories, missing config, existing user config, malformed JSON/TOML, update, rollback, and uninstall.
- Verify every skill names only tools shipped by this app.
- A real client smoke test is optional and must be conducted with a test project; record exact client/version and result.

### Acceptance gate

Each claimed client has a reproducible install/verify/uninstall guide; one portable skill can guide a read workflow and a policy-approved mutation. Unsupported clients are clearly marked rather than implied to work.

### Documentation and commit

Update skills, client matrix, compatibility policy, install guide, README Agent integration, security/trust notice, STATUS, and INDEX. Commit locally: feat: package agent skills and setup adapters.

## Phase 11 — Cross-agent validation and public release

### Objective

Prove the app and skills work as a coherent public product and prepare owner-controlled GitHub publication.

### Scope

- Repeat install/build/use flows from a clean clone.
- Validate public docs links, MIT license, sample configs, no secrets or local paths in tracked files.
- Confirm tool names and skill instructions match the released version.
- Finalize versioning, changelog, support policy, known limitations, and release checklist.
- Prepare release artifacts and a publish checklist for the owner.

### TDD and verification

- Required automated suite and Release build on supported OS/SDK matrix.
- Contract tests and at least one smoke path for every claimed agent client.
- Repository content audit and dependency/license review.
- No push or release publication by the development agent unless separately authorized.

### Acceptance gate

A new contributor can understand the project from INDEX.md, build/debug it in Visual Studio, configure one project, use one supported agent integration, and recover from common failures using the docs.

### Documentation and commit

Update all public docs and STATUS, record release commit and artifacts, then commit locally: chore: prepare public release.

## Post-release ideas (not committed scope)

Consider a local dashboard, webhook-triggered updates, more Git hosting providers, richer policy packs, branch worktree orchestration, test selection by changed paths, and optional telemetry only after user demand and privacy review. These are not prerequisites for the first usable release.
