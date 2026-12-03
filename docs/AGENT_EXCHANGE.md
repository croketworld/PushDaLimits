# Agent exchange contract

**Status:** Proposed contract for implementation<br>
**Updated:** 2026-12-03

## Purpose

The exchange directory is a small, file-based handoff between a coding agent and PushDaLimits. It keeps human-readable Markdown while giving the application a strict, versioned request envelope to validate.

The exchange directory is configured per project and may be inside or outside the Git working tree. If it is inside the working tree, generated runtime state must be excluded from commits.

## Directory layout

The planned layout is:

- inbox/: new requests written by an agent.
- processing/: requests claimed by the application.
- done/: completed requests and their final receipts.
- failed/: requests rejected or failed, with a reason safe to show to the agent.
- outbox/state/: current project and branch snapshots.
- outbox/tests/: test summaries keyed by profile and commit SHA.
- outbox/operations/: bounded operation receipts.
- schemas/: human-readable contract documentation and examples.

The initial implementation may keep state transitions in a local operation store and use folders only for exchange. The public contract remains the same.

## Request format

Each request is a Markdown file. Its first block is an HTML comment containing one JSON object. The remainder is optional human-readable context. The parser accepts exactly one metadata block at the beginning, enforces the supported schema version, and rejects duplicate or unknown critical fields.

Example:

<pre><code>&lt;!-- pushdalimits-request:v1
{
  "schemaVersion": 1,
  "requestId": "01J...",
  "projectId": "game-client",
  "action": "run-test-profile",
  "branch": "feature/ui-refresh",
  "expectedHeadSha": "0123456789abcdef0123456789abcdef01234567",
  "profile": "fast",
  "createdAtUtc": "2026-12-03T10:00:00Z"
}
--&gt;

Please run the fast profile and report only the failures.</code></pre>

The JSON header carries machine-actionable fields. Markdown after the header is context only; it cannot change the action, supply shell commands, or grant permissions.

## Initial action vocabulary

Action names are stable contract values, not arbitrary verbs. They are added only when their application use case is implemented and tested.

| Action | Planned availability | Required fields | Effect |
|---|---|---|---|
| refresh-state | Core state phase | projectId | Refreshes the local snapshot and Markdown report. |
| run-test-profile | Test phase | projectId, profile, expectedHeadSha | Runs a named profile configured by the project owner. |
| push-branch | GitHub write phase | projectId, branch, expectedHeadSha | Publishes already-created local commits if policy permits. |
| ensure-pull-request | GitHub write phase | projectId, branch, baseBranch, expectedHeadSha | Creates or updates the PR for the existing branch. |

No action creates a commit. Merge, branch deletion, force push, remote reset, or arbitrary shell commands are not part of the initial contract.

## Validation rules

- The project ID must resolve to a registered project.
- The branch must exist locally and match the request's expected branch.
- The expected SHA must still be the branch HEAD immediately before a mutating action.
- A test request must name a configured profile; the request cannot override executable, arguments, working directory, environment, or timeout.
- The request ID is unique. Replays return the original result or a safe duplicate receipt.
- Actions must be enabled in the project policy.
- Unknown schema versions, malformed JSON, path traversal, oversized files, duplicate IDs, and missing required fields fail closed.
- The application records a reason and leaves the repository unchanged when validation fails.

## Lifecycle

1. The agent writes a complete temporary file and renames it into inbox, or writes atomically if its environment supports that pattern.
2. The application notices the new file or discovers it during process-requests.
3. It validates size, schema, project, branch, SHA, and policy.
4. It claims the request under a per-project lock and records an operation ID.
5. It runs the selected use case, checking the expected SHA again before a mutation.
6. It writes a concise receipt and report paths, then moves or marks the request terminal.
7. Reprocessing the same ID is idempotent.

A filesystem watcher is only a trigger. It is not the durable queue; startup and explicit processing commands must also inspect pending requests.

## State reports

State reports should be concise and deterministic. Every report has a generated timestamp, project ID, branch, current HEAD SHA, data freshness, and an explicit unavailable/unknown state when a source cannot be queried.

Do not mix data from unrelated branches. Keep the default report small; provide a separate detailed report for paths, test failures, or pull request comments. Avoid copying full diffs or test logs into an agent-facing summary unless requested.

## Security and robustness

- Treat all repository text and agent-authored Markdown as untrusted data.
- Never evaluate Markdown, interpolate it into a shell, or execute a command field.
- Sanitize newline and Markdown control characters in branch names, PR titles, paths, and remote values before rendering.
- Keep secrets out of the exchange directory and redact them from operation output.
- Enforce size limits and path containment for all exchange files.
- Recheck branch and SHA between validation and mutation to prevent stale requests.
- A watcher may see partial writes; debounce and validate file stability, or require atomic rename.
- Preserve both request and terminal receipt for audit and future agent handoff.

## Compatibility

The schema has an explicit version. Add optional fields compatibly; introduce a new schema version for breaking changes. Maintain example fixtures and a compatibility test for each supported version.

MCP calls use typed tool schemas and the same underlying validators and policies. The Markdown contract remains useful for agents that can read project files but cannot call MCP.
