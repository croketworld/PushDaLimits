# Technical Design Document (TDD) and test strategy

**Product:** PushDaLimits<br>
**Version:** 0.1 design baseline<br>
**Status:** Approved direction; implementation decisions may be refined by ADR<br>
**Updated:** 2026-12-04

## 1. Purpose

This document defines the first technical shape of PushDaLimits and the test-driven development rules for implementing it. TDD here means the Technical Design Document; implementation work also follows test-driven development.

The product is a local .NET console application for project registration, Git state inspection, controlled GitHub workflow, test reporting, and agent coordination through Markdown, CLI, and eventually MCP.

## 2. Goals and invariants

### Goals

- Provide compact, commit-specific project state to agents.
- Detect local commits awaiting publication and distinguish them from working-tree changes.
- Reduce repeated Git/GitHub inspection and summarization.
- Accept scripted actions without requiring an interactive terminal.
- Preserve Visual Studio debugging and ordinary Git workflows.
- Expose the same core operations to CLI, menu, and eventual MCP tools.

### Invariants

1. An agent may create a local commit. PushDaLimits never creates or rewrites commits.
2. Working-tree changes, local commits ahead of upstream, and GitHub pull request state are separate facts.
3. No request from Markdown can choose an executable or supply arbitrary shell syntax.
4. Every mutating action is authorized by registered project policy and checked against the expected branch and SHA.
5. The app does not claim a test result belongs to a commit unless that exact SHA was tested.
6. Secret values never enter committed configuration, reports, operation logs, or MCP outputs.
7. MCP and agent skills are distribution/integration layers over working application behavior, not a second application implementation.
8. The user owns remote publication of this development repository. The development agent may create local commits but must not push.

## 3. Target environment

- Target framework: net11.0.
- Host: .NET console application, Windows-first development, with cross-platform behavior retained where practical.
- IDE: current Visual Studio with .NET 11 support; a standard .sln solution is used.
- External executable: Git, discovered and version-checked at runtime.
- GitHub authentication: explicitly selected supported credential flow. Avoid storing tokens in project config.
- Network: optional for local status; required for GitHub API calls and remote Git operations.

## 4. Proposed solution structure

| Path | Role | Introduced |
|---|---|---|
| PushDaLimits.sln | Visual Studio solution | Bootstrap |
| PushDaLimits.Cli | Console entry point, menu, CLI parser, output adapters | Bootstrap |
| PushDaLimits.Core | Use cases, policy, models, validation, port interfaces | Foundation |
| PushDaLimits.Infrastructure | Git process, GitHub client, configuration, exchange files, test runner | By feature |
| PushDaLimits.Mcp | Local MCP host and protocol adapters | After operational core |
| PushDaLimits.UnitTests | Fast deterministic unit tests with xUnit v3 and the VSTest adapter | Foundation |
| tests/PushDaLimits.IntegrationTests | Temp Git repositories, file exchange, mock HTTP | By feature |
| skills/pushdalimits-git/SKILL.md | Portable workflow instructions | Agent integration |

The projects can be introduced as phases need them. Keep composition in the host or a dedicated bootstrap project; do not make Core depend on the CLI or transport SDK.

## 5. Domain model

Initial model names are design vocabulary; final APIs should be reviewed before release.

- **ProjectRegistration:** stable project ID, display name, repository path, exchange directory, selected remote, default branch, configured test profiles, and policy.
- **RepositorySnapshot:** root, branch or detached state, HEAD SHA, working-tree changes, upstream, ahead/behind counts, snapshot time, and warnings.
- **GitHubSnapshot:** host, owner/repository, branch association, pull request summary, review summary, checks summary, freshness, and query warnings.
- **TestProfile:** registered profile ID, executable, argument list, working directory, timeout, allowed environment variables, and output limits.
- **TestRun:** operation ID, profile, exact tested SHA, start/end time, exit code, outcome, and bounded report reference.
- **AgentRequest:** schema version, request ID, project, action, branch, expected SHA, optional profile/base branch, timestamp, and Markdown context.
- **OperationRecord:** operation ID, idempotency key, actor/interface, inputs safe to record, start/end, result, and report links.

Represent missing facts explicitly. For example, “no upstream configured” is not equivalent to “zero commits ahead.”

## 6. Configuration and local storage

Use a user-level configuration directory appropriate to the operating system. On Windows this is normally under LocalAppData; on other platforms follow the platform configuration convention. Project paths and agent exchange directories remain explicit.

Configuration contains no access token. Project-relative paths are resolved and validated at load time. Test profiles store executable and arguments as separate values; do not parse a shell command string.

Initial persistence can use versioned JSON configuration and append-only operation records. Introduce a database only if queue atomicity, cross-process locking, or query needs justify it; record that choice in an ADR.

The exchange directory is described in [Agent exchange contract](AGENT_EXCHANGE.md). It can be a path inside the project if the owner chooses, but generated state must not be accidentally committed.

## 7. Git behavior

- Resolve repository root and repository state using Git commands with an explicit working directory, `ProcessStartInfo.ArgumentList`, cancellation, and a finite timeout.
- Use `git status --porcelain=v1 -z --untracked-files=all --no-renames`; parse NUL-delimited entries so spaces, Unicode, and newline characters do not split paths.
- Report staged, unstaged, untracked, and conflicted changes separately. Uncommitted changes never count as commits ahead.
- Resolve current branch, detached HEAD, selected project remote, upstream, and upstream availability explicitly. Resolve worktree roots through Git and support `.git` files.
- Compare `HEAD` with the local upstream ref using `git rev-list --left-right --count`; report ahead, behind, diverged, or equal.
- A branch without an upstream is reported as `noUpstream`, not as “zero pending.” A configured but absent local tracking ref is `trackingReferenceMissing`.
- Status does not fetch or contact a remote. The local tracking ref may be stale; report freshness as unknown. Do not infer “offline” from a missing ref, because that requires a network attempt.
- Bounded discovery is candidate-only, skips common generated directories, and does not follow directory reparse points. Project registration remains authoritative.
- Before a push, re-read branch and HEAD and compare them to the request's expected SHA.
- Never run git commit, commit --amend, reset --hard, clean, rebase, or force push as part of the initial product.

Git output is data. Sanitize values before writing Markdown or returning them to an agent.

## 8. GitHub behavior

### Read phase

Query the configured host and repository for branch/pull request association, pull request state, review state, and commit status/check runs. Support pagination and rate-limit errors. Record the commit SHA GitHub reports.

### Write phase

Push existing local commits through Git using the configured remote and credential helper. Create or update a pull request only when policy allows and a request names the expected head SHA and base branch. Detect an existing PR before creating one.

Do not merge, delete branches, force-push, or modify branch protection in the first release. If publishing a Check Run becomes a requirement, investigate GitHub App authentication separately; reading checks and creating checks have different permission requirements.

The concrete GitHub .NET library, API version, and auth strategy are intentionally an ADR gate immediately before implementation of the read-only adapter.

## 9. CLI and menu contract

### Implemented in Phases 1–4

- config init
- project add, list, show, and remove
- --help and an interactive menu
- Human output for people and JSON output for project list/show, including structured JSON errors
- `project status <id> [--json]` for local branch, HEAD, worktree, upstream, and local ahead/behind state
- `project discover --root <path> [--max-depth 0-20] [--json]` for bounded candidate discovery
- Optional `--remote <name>` project preference for status display
- `project sync <id> [--json]` for local Markdown/JSON state projections
- `project process-requests <id> [--json]` and `project request-status <id> <request-id> [--json]` for the bounded version 1 exchange lifecycle
- `project add --allow-agent-action refresh-state` to opt one project into the implemented read-only action; existing configurations default to an empty allowlist
- `project profile add/list/remove` and `project test` for configured test profiles; menu option 10 can run an existing profile
- Schema v2 `run-test-profile` requests that select a configured profile ID; v1 `refresh-state` requests remain supported

Project registration validates IDs, existing absolute directories, duplicate paths, configured profile bounds, and configuration schema version. Removing an entry never deletes the project or exchange directory. Status is read-only and never fetches. Discovery never registers candidates. When standard input is redirected, launching without a command returns a usage error without prompting.

### Planned in later phases

- additional request actions beyond v1 `refresh-state` and v2 `run-test-profile`
- GitHub pull request status, ensure, and checks
- watch for new exchange requests
- MCP serve, added only in the MCP phase

Interactive mode may ask configuration questions. Script mode must never wait for stdin. Provide JSON output for agents and automation, stable exit codes, cancellation, timeout, and a concise human-readable error on stderr.

Implemented exit categories include 0 for command success, 1 for an unexpected application failure, 2 for usage/configuration/not-found errors, 3 for a failed, stale, or unstartable test run, 4 for Git dependency/repository failures, 5 for agent-exchange storage/lock failures, and 130 for cancellation. Per-request rejection and failure outcomes are durable receipts returned within a successful batch command; they do not represent a failure to run the CLI operation. Freeze the complete mapping with CLI contract tests before public release.
## 10. Agent exchange

Requests are UTF-8 Markdown files with a strict JSON metadata comment and inert freeform context. Schema v1 supports `refresh-state`; schema v2 adds `run-test-profile` and a configured profile ID. Both versions validate the envelope, fields, project, explicit action allowlist, branch, expected SHA, and idempotency. V2 cannot carry an executable, process argument, environment value, or working directory. Reports, test results, and receipts are bounded Markdown/JSON projections. See [Agent exchange contract](AGENT_EXCHANGE.md) for the exact field and storage rules.

Reports include the HEAD SHA, timestamps, data freshness, and explicit unavailable states. Test profiles require a clean checkout before launch and verify repository state afterward. Bound both output streams, redact values inherited from allowlisted environment variables, and mark a result stale if HEAD or working-tree state changed. Keep default responses small. Do not copy entire diffs, unbounded logs, environment variables, or secrets into agent context. See [Agent exchange contract](AGENT_EXCHANGE.md).

## 11. Test-driven development policy

### Red / green / refactor cycle

1. Write a failing test that describes one observable requirement or safety rule.
2. Add the smallest production change that makes it pass.
3. Refactor while keeping the test suite green.
4. Add or revise documentation and examples when behavior or contracts change.
5. Run the required phase checks and record results in STATUS.md.
6. Commit locally at the phase boundary. Do not push this repository to origin.

### Test layers

- **Unit:** state comparisons, config validation, request parsing, policy decisions, idempotency, Markdown rendering, exit mapping, filesystem queue and receipt behavior, test profile lifecycle and process outcomes.
- **Contract:** versioned request schemas, CLI JSON output, GitHub typed responses, MCP tool and resource schemas, skill package metadata.
- **Integration:** temporary working/bare Git repositories, real Git process invocation, test-profile process execution, filesystem watcher behavior, mocked GitHub HTTP.
- **End-to-end:** CLI/menu flow from project registration to state report; eventually MCP client request through the same use case.
- **Manual Visual Studio:** open the solution, set PushDaLimits.Cli as startup project, set breakpoints, and run under the debugger.

Automated tests must not require personal GitHub credentials or mutate a real repository. Live GitHub checks are opt-in smoke tests and never part of ordinary test runs.

### Test fixtures

Use generated temporary repositories and fixed commit graphs for ahead/behind scenarios. Use fixture requests for every supported schema version. The harmless `PushDaLimits.TestProcess` helper covers real child process behavior without running repository-provided commands. Mock clocks, GitHub responses, and process outcomes where deterministic assertions are required.

### Phase gate commands

The foundation test project is PushDaLimits.UnitTests. The intended phase gate is restore, Release build, full test suite, formatting/analyzer check, and a manual CLI smoke run. Do not mark a phase complete when a required command failed; record a justified skip rather than silently omitting it.

All solution projects keep `<AnalysisLevel>latest-all</AnalysisLevel>`. The analyzer gate must force a full Release compilation (`dotnet build PushDaLimits.sln -t:Rebuild -c Release`) so incremental builds cannot hide warnings in untouched projects. Fix findings at the source; do not lower the analysis level or add broad suppressions to make the gate pass. Run `dotnet format whitespace PushDaLimits.sln --verify-no-changes` and the complete test suite before the phase commit.

## 12. Security and reliability

- Use ProcessStartInfo.ArgumentList, fixed working directories, timeouts, cancellation, and bounded stdout/stderr.
- Do not use a shell to execute data from configuration or agent files.
- Restrict paths to registered repositories and the configured exchange directory.
- Treat repo content, GitHub titles, branch names, paths, and Markdown as untrusted.
- Use per-project locks for mutating operations and recheck the expected SHA at execution time.
- Use bounded retries only for safe transient failures; reconcile remote state before retrying mutations.
- Store sanitized diagnostics locally and keep agent-facing output concise.
- Expose mutating MCP tools only with typed arguments and policy checks; do not expose a generic execute-command tool.

## 13. MCP and Agent Skills integration

MCP is deliberately a later phase, after the CLI and menu can perform the full core workflow.

### MCP boundary

Start with local stdio transport. The server composes Core and exposes a narrow allowlist, for example:

- Read tools: list registered projects, get project or branch status, list test profiles, get test result, and inspect pull request/check state.
- Mutating tools: run a configured test profile, process a validated request, push committed branch changes, and ensure a pull request.
- Resources: compact project/branch snapshots and bounded operation receipts.
- Prompts are optional; add only if they improve a repeatable user workflow.

Tool names, descriptions, JSON schemas, output schemas, timeout/cancellation behavior, and error mapping are versioned and tested. Keep status outputs compact to reduce model context. Mutations check the same project policy and expected SHA as CLI requests.

MCP tool calls are model-controlled and clients differ in how they present approvals. The application must enforce its own policy even when a client has no confirmation UI. The MCP specification recommends a human-denial path for tool invocations; document which actions are read-only and which have remote effects.

### Skills boundary and installation

A skill is a portable directory containing a SKILL.md with standard metadata and workflow instructions. It teaches an agent when to call MCP tools and in what sequence. MCP provides live data, typed tools, and controlled actions. The portable skill provides task guidance, examples, and expected results.

There is no single MCP operation that installs a skill into every agent product. The integration therefore has two layers:

1. A standards-based skills package in the repository.
2. A small supported client adapter that installs or links that package and registers MCP configuration only through the selected client's documented mechanism.

Installer behavior must be scoped, idempotent, reversible, version-aware, and covered by tests using temporary home/config paths. It must show a preview, back up files it owns, avoid overwriting user-authored files, and offer a doctor/uninstall path. If an agent has no stable documented setup path, provide manual instructions rather than guessing.

Use optional plugin packaging where the target product supports a bundle containing both skills and MCP configuration; do not make that package the only portable distribution. Maintain a client matrix describing skill discovery, MCP transport/config, installation scope, and verification command.

### Skills acceptance

- SKILL.md metadata validates against the open Agent Skills specification.
- The instructions use tool names present in the shipped MCP server and do not invent unsupported behavior.
- A compatible agent can discover the tools, load the skill, and complete one read-only and one policy-approved mutating workflow.
- Installation, upgrade, verification, and removal are documented for every claimed client.
- Tests never modify the developer's actual agent home/config.

## 14. External references

- [MCP tools specification](https://modelcontextprotocol.io/specification/2025-11-25/server/tools)
- [MCP resources specification](https://modelcontextprotocol.io/specification/2025-11-25/server/resources)
- [Agent Skills specification](https://agentskills.io/specification)
- [OpenAI documentation: skills and MCP roles](https://developers.openai.com/plugins/concepts/skills)
- [OpenAI documentation: plugin architecture](https://developers.openai.com/plugins/concepts/plugins)
- [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy)
- [Git status machine-readable format](https://git-scm.com/docs/git-status)
