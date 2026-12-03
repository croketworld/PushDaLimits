# Architecture overview

**Status:** Proposed design<br>
**Updated:** 2026-12-03

## Design shape

PushDaLimits is a local-first application with one application core and multiple entry points. The menu, CLI, and future MCP server call the same application services; none reimplements Git or GitHub policy.

**User or agent → Interface → Application services → Ports → Local Git / GitHub / storage / test processes**

The intended layout is:

| Project or area | Responsibility |
|---|---|
| PushDaLimits.Cli | Console menu, command parsing, output formatting, and process exit codes. |
| PushDaLimits.Core | Use cases, domain models, validation, policy decisions, and interfaces. |
| PushDaLimits.Infrastructure | Git process adapter, GitHub API adapter, configuration, file exchange, test runner, and operation history. |
| PushDaLimits.Mcp | Future MCP transport adapter over Core; added after the CLI application is operational. |
| tests/PushDaLimits.Core.Tests | Fast unit tests for policies, validation, state projections, and use cases. |
| tests/PushDaLimits.IntegrationTests | Temporary repositories, local process behavior, and mocked HTTP/API boundaries. |

Only the CLI project exists in the bootstrap commit. Projects are introduced as their responsibilities become active, rather than as empty placeholders.

## Dependency direction

- Interfaces define application needs in Core.
- Infrastructure implements Core interfaces.
- CLI and MCP depend on Core and composition setup; Core never depends on either adapter.
- Tests use Core directly and replace external boundaries with fakes or temporary Git repositories.
- The MCP adapter exposes existing application services. It must not contain a second implementation of project policy.

## Runtime components

### Console host

The CLI provides an interactive menu when launched without a command or when explicitly requested. Script mode uses named subcommands, stable exit codes, and optional JSON output. Interactive prompts are never used in non-interactive mode.

A shared operation registry maps both interfaces to the same use cases. This keeps menu and CLI behavior consistent.

### Application core

Core owns operations such as registering a project, reading its state, generating a report, validating an agent request, running a configured test profile, and authorizing an allowed GitHub operation.

Use cases return structured results. Interface adapters decide how to render those results as a table, Markdown, JSON, or MCP output.

### Git adapter

Git is invoked as a child process with a fixed executable, argument list, explicit working directory, timeout, cancellation, and captured stdout/stderr. Do not construct shell command strings from branch names, paths, or agent-provided text.

Use machine-readable Git output where available. Resolve the repository root and current branch through Git itself; do not assume the selected directory is the root. Keep working-tree state separate from branch ancestry and upstream state.

### GitHub adapter

The GitHub boundary resolves a configured host and repository identity, performs read operations first, and later supports narrowly scoped writes. API calls use typed request/response models, pagination, rate-limit handling, and cancellation.

For Git pushes, use Git so existing remotes and Git credential helpers remain authoritative. GitHub API credentials are discovered through an explicit supported integration and are never copied into generated reports.

The exact .NET API library and auth flow are to be selected by an ADR before the read-only GitHub phase.

### Configuration and persistence

- User-level configuration stores registered project paths, exchange paths, default branches, remote selection, test profile names, timeouts, and policy.
- Credentials are not stored in ordinary project configuration.
- Operation history stores IDs, timestamps, state transitions, commit SHAs, durations, and report references; it excludes secret values and unbounded raw output.
- The exchange directory contains the agent-facing Markdown and request queue.
- The repository report copy is not the authoritative database.

Use an atomic file-write pattern for reports and request status transitions. Add SQLite only if durable queue behavior or concurrent projects make JSON configuration and append-only operation records insufficient; document that choice in an ADR.

## Project registration and discovery

The primary source of project roots is explicit registration. Optional discovery scans only user-configured roots and a bounded depth, recognizes normal repositories and worktrees, skips ignored/system directories, and reports ambiguous matches rather than selecting one silently.

Each repository is addressed by a stable project ID plus its resolved working directory. Revalidate the path before every operation to catch moved or removed repositories.

## State model

A snapshot should identify:

- Project ID and resolved repository root.
- Local branch, current HEAD SHA, and snapshot time.
- Working-tree state, including staged, unstaged, and untracked counts and paths when requested.
- Upstream branch if configured, ahead/behind counts, and whether comparison was available.
- Latest configured local test result and the exact SHA it tested.
- GitHub branch/PR/check summary when the remote can be queried.
- Warnings such as no upstream, detached HEAD, unavailable network, missing credentials, or stale data.

Never summarize a test as passing if it was run against a different commit than the current HEAD.

## Interfaces

The CLI command surface is versioned by documented behavior. Commands return structured success/failure results and stable exit codes. JSON output is designed for scripts and MCP consumers; Markdown is for people and agent context.

The MCP server is a separate host that composes the same Core services. Local stdio is the first transport candidate. The server exposes a deliberately small set of typed tools and selected resources, never a generic arbitrary-command tool.

Portable Agent Skills are packaged separately from the .NET MCP process. Skills guide the model; the server enforces local project selection, authorization, validation, and action policy.

## Error and concurrency behavior

- Use operation IDs and idempotency keys for request processing.
- Serialize mutating operations per repository with a process-level and cross-process lock.
- Read-only status queries can run concurrently if Git access is safe.
- Classify expected failures: invalid config, not a repository, dirty worktree, missing upstream, authentication, rate limit, timeout, conflict, stale request, and remote failure.
- Preserve the original request and write a terminal failure status when processing fails.
- Retries are bounded and apply only to transient operations; do not blindly retry a push or pull request mutation without checking current remote state.

## Trust boundaries

- Repository content and agent-written Markdown are untrusted input.
- Project configuration is local policy and must be validated before use.
- Git output and GitHub API data are external data; sanitize them before rendering Markdown.
- Test execution runs code from the repository and therefore uses the user's normal trust boundary. It is an explicit configured profile, not an arbitrary command supplied by an agent.
- MCP tools are capabilities. Mutating tools must be clearly named, narrowly typed, and checked by policy on every call.
- Credentials and full environment dumps must never enter logs, reports, or MCP responses.

## Observability

Every operation should include an operation ID and a concise outcome. Logs are local, structured, bounded, and redact token-like values. User-facing reports explain what was inspected or changed, which commit SHA was involved, and where a full diagnostic is stored.

## Related documents

- [Technical Design Document and TDD strategy](TDD.md)
- [Agent exchange contract](AGENT_EXCHANGE.md)
- [Roadmap](ROADMAP.md)
- [Architecture decisions](DECISIONS.md)
