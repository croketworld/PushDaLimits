# Architecture overview

**Status:** Phases 1–4 implemented; GitHub, MCP, and agent installers remain planned<br>
**Updated:** 2026-12-04

## Design shape

PushDaLimits is a local-first application with one application core and multiple entry points. The menu, CLI, and future MCP server call the same application services; none reimplements Git or GitHub policy.

**User or agent → Interface → Application services → Ports → Local Git / GitHub / storage / test processes**

The intended layout is:

| Project or area | Responsibility |
|---|---|
| PushDaLimits.Cli | Console menu, command parsing, output formatting, and process exit codes. |
| PushDaLimits.Core | Use cases, domain models, validation, policy decisions, and interfaces. |
| PushDaLimits.Infrastructure | Git and test process adapters, configuration and agent-exchange file stores; future GitHub API adapter and operation history. |
| PushDaLimits.Mcp | Future MCP transport adapter over Core; added after the CLI application is operational. |
| PushDaLimits.UnitTests | xUnit v3/VSTest unit and CLI contract tests. |
| tests/PushDaLimits.IntegrationTests | Temporary repositories, local process behavior, and mocked HTTP/API boundaries. |

The current solution includes CLI, Core, Infrastructure, UnitTests, and the harmless TestProcess helper used to exercise child-process behavior. Agent exchange and test profile use cases live in Core; process and filesystem adapters live in Infrastructure. Later projects are introduced as their responsibilities become active, rather than as empty placeholders.

## Dependency direction

- Interfaces define application needs in Core.
- Infrastructure implements Core interfaces.
- CLI and MCP depend on Core and composition setup; Core never depends on either adapter.
- Tests use Core directly and replace external boundaries with fakes or temporary Git repositories.
- The MCP adapter exposes existing application services. It must not contain a second implementation of project policy.

## Runtime components

### Console host

The CLI provides an interactive menu when launched without a command or when explicitly requested. Script mode uses named subcommands, stable exit codes, and optional JSON output. Interactive prompts are never used in non-interactive mode.

The application dispatches parsed commands through one execution boundary. Expected configuration, discovery, Git, and cancellation failures map to stable exit codes; `--json` errors are serialized to stdout. Human-facing project values and diagnostics escape control characters before writing to the terminal.

A shared operation registry maps both interfaces to the same use cases. This keeps menu and CLI behavior consistent.

### Application core

Core owns operations such as registering a project, reading its state, generating a report, validating an agent request, running a configured test profile, and authorizing an allowed GitHub operation. `AgentExchangeService` resolves a registered project, serializes exchange work, validates the request against project policy and the current Git branch/SHA, and builds state and receipt models.

Use cases return structured results. `TestProfileService` resolves a configured profile, requires a committed HEAD and clean working tree, and ties the run to the observed SHA. It verifies repository state again after the process and marks the result stale if the checkout changed or could not be inspected. Direct CLI runs acquire the per-project exchange lock; request processing reuses its existing lock. Interface adapters render results as console text, Markdown, JSON, or future MCP output.

### Git adapter

Git is invoked as a child process with a fixed executable, argument list, explicit working directory, a 15-second command timeout, cancellation, and captured stdout/stderr. Terminal prompting and optional locks are disabled for these read operations. Do not construct shell command strings from branch names, paths, or agent-provided text.

Use `git status --porcelain=v1 -z --untracked-files=all --no-renames` for machine-readable working-tree data. Resolve the repository root, current branch, and HEAD through Git itself; do not assume the selected directory is the root. Keep working-tree state separate from branch ancestry and upstream state. Ahead/behind counts compare only against the local tracking ref. Status never fetches, so it reports remote freshness as unknown rather than claiming the remote is current or reachable.

### GitHub adapter

The GitHub boundary resolves a configured host and repository identity, performs read operations first, and later supports narrowly scoped writes. API calls use typed request/response models, pagination, rate-limit handling, and cancellation.

For Git pushes, use Git so existing remotes and Git credential helpers remain authoritative. GitHub API credentials are discovered through an explicit supported integration and are never copied into generated reports.

The exact .NET API library and auth flow are to be selected by an ADR before the read-only GitHub phase.

### Configuration and persistence

- User-level configuration stores registered project paths, exchange paths, default branches, remote selection, `allowedAgentActions`, test profile names, timeouts, and policy.
- The action allowlist is empty by default, including when a legacy version 1 registration omits the field.
- Credentials are not stored in ordinary project configuration.
- Operation history stores IDs, timestamps, state transitions, commit SHAs, durations, and report references; it excludes secret values and unbounded raw output.
- A project may define up to 100 test profiles. Each stores a fixed executable, separate argument list, project-relative working directory, timeout, output cap, and inherited-environment allowlist.
- The exchange directory contains the agent-facing Markdown and request queue. It manages `inbox`, `processing`, `done`, `failed`, `outbox/state`, `outbox/operations`, and `outbox/tests/<profile>/<sha>/`. Claims and report projections use bounded files, contained paths, atomic moves/writes, and a cross-process project lock.
- Test output is bounded per stream. Environment values copied to the child are redacted before results are persisted.
- The repository report copy is not the authoritative database.

Use an atomic file-write pattern for reports and request status transitions. Add SQLite only if durable queue behavior or concurrent projects make JSON configuration and append-only operation records insufficient; document that choice in an ADR.

## Project registration and discovery

The primary source of project roots is explicit registration. `project discover` scans a caller-supplied root to a bounded depth (maximum 20), recognizes normal repositories and `.git` file worktrees, skips common generated/system directories, and does not follow directory reparse points. It reports candidates only; it never registers them automatically.

Discovery also caps visited directories, reported repositories, and warnings. If its scan reaches a bound or a filesystem/Git check is incomplete, the result reports truncation/completeness explicitly rather than presenting a partial scan as exhaustive.

Each repository is addressed by a stable project ID plus its resolved working directory. Revalidate the path before every operation to catch moved or removed repositories.

## State model

A snapshot should identify:

- Project ID and resolved repository root.
- Local branch, current HEAD SHA, and snapshot time.
- Working-tree state, including staged, unstaged, untracked, and conflict counts plus NUL-safe path records.
- Upstream branch if configured, local ahead/behind counts, and an explicit state: no upstream, missing tracking ref, unavailable, equal, ahead, behind, or diverged.
- A warning that local tracking data may be stale because status does not fetch.
- Latest configured local test result and the exact SHA it tested.
- GitHub branch/PR/check summary when the remote can be queried.
- Warnings such as no upstream, detached HEAD, unavailable network, missing credentials, or stale data.

Never summarize a test as passing if it was run against a different commit than the current HEAD.

## Interfaces

The CLI command surface is versioned by documented behavior. Commands return structured success/failure results and stable exit codes. JSON output is designed for scripts and MCP consumers; Markdown is for people and agent context. `project profile add/list/remove` and `project test` configure and run local profiles, and menu option 10 runs a configured profile. Agent request schema v1 supports `refresh-state`; schema v2 supports `run-test-profile` with a profile ID only. Both actions use project policy, branch, and expected SHA checks. Neither action calls GitHub; `refresh-state` is read-only, while a test profile can execute locally configured code.

The MCP server is a separate host that composes the same Core services. Local stdio is the first transport candidate. The server exposes a deliberately small set of typed tools and selected resources, never a generic arbitrary-command tool.

Portable Agent Skills are packaged separately from the .NET MCP process. Skills guide the model; the server enforces local project selection, authorization, validation, and action policy.

## Error and concurrency behavior

- Use operation IDs and idempotency keys for request processing.
- Serialize exchange operations per registered project with a cross-process file lock. Future repository mutations must also serialize per repository.
- Read-only status queries can run concurrently if Git access is safe.
- Classify expected failures: invalid config, not a repository, dirty worktree, missing upstream, authentication, rate limit, timeout, conflict, stale request, and remote failure.
- Preserve the original request and write a terminal failure status when processing fails.
- Retries are bounded and apply only to transient operations; do not blindly retry a push or pull request mutation without checking current remote state.

## Trust boundaries

- Repository content and agent-written Markdown are untrusted input.
- Project configuration is local policy and must be validated before use.
- Git output and GitHub API data are external data; sanitize them before rendering Markdown.
- Test execution runs code from the repository and therefore uses the user's normal trust boundary. It requires a clean checkout and is an explicit configured profile, not an arbitrary command supplied by an agent. The runner disables shell execution, enforces timeout/output bounds, limits inherited environment variables, and redacts their values.
- MCP tools are capabilities. Mutating tools must be clearly named, narrowly typed, and checked by policy on every call.
- Credentials and full environment dumps must never enter logs, reports, or MCP responses.

## Observability

Every operation should include an operation ID and a concise outcome. Logs are local, structured, bounded, and redact token-like values. User-facing reports explain what was inspected or changed, which commit SHA was involved, and where a full diagnostic is stored.

## Related documents

- [Technical Design Document and TDD strategy](TDD.md)
- [Agent exchange contract](AGENT_EXCHANGE.md)
- [Roadmap](ROADMAP.md)
- [Architecture decisions](DECISIONS.md)
