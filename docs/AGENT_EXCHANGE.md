# Agent exchange contract

**Status:** Request schema v1/v2 and `refresh-state`/`run-test-profile` implemented in Phases 3–4<br>
**Updated:** 2026-12-04

## Purpose and trust boundary

The configured exchange directory is a local file handoff between an agent and PushDaLimits. Agents write a request file; the app validates it and writes compact state and receipt documents. The exchange may live outside the repository or inside it. If it is inside the working tree, exclude its runtime folders from Git (for example with an appropriate `.gitignore` entry).

Markdown is untrusted input. Only the JSON envelope below controls behavior. Text after the envelope is retained with the source request but is not interpreted, included in reports, or executed. There is no shell-command field.

## On-disk layout

The store creates and manages these directories beneath the configured exchange path:

| Path | Purpose |
|---|---|
| `inbox/` | Agent-authored `.md` files waiting to be processed. |
| `processing/` | Files claimed atomically by the app. A later invocation resumes an interrupted claim. |
| `done/` | Successfully completed request files. |
| `failed/` | Rejected or failed request files. |
| `outbox/state/<project-id>.md` | Concise, deterministic state report. |
| `outbox/state/<project-id>.json` | Same snapshot as structured JSON. |
| `outbox/operations/<digest>.json` | Durable request receipt and idempotency lookup index. |
| `outbox/operations/<digest>.md` | Human- and agent-readable receipt projection. |
| `outbox/tests/<profile-id>/<head-sha>/<run-id>.md` | Bounded Markdown test result for the exact tested commit. |
| `outbox/tests/<profile-id>/<head-sha>/<run-id>.json` | Structured result with outcome, timings, exit code, staleness, and bounded output. |
| `.pushdalimits.lock` | Exclusive cross-process project exchange lock. |

Receipt filenames are SHA-256 digests of request IDs, so request IDs never become paths. Queue scans are bounded to 1,000 Markdown files per queue directory; one processing invocation handles at most 100 requests. A batch reports when more work remains. The application rejects reparse-point roots and managed directories, uses contained paths and same-directory temporary files, and atomically replaces each output file.

## Request schema v1

A request is a UTF-8 Markdown file, optionally with a UTF-8 BOM, no larger than 65,536 bytes. It must start with exactly this marker, followed by a line break and one JSON object. The HTML comment must close on its own line. The marker may not occur again in the trailing context.

~~~markdown
<!-- pushdalimits-request:v1
{
  "schemaVersion": 1,
  "requestId": "refresh-main-001",
  "projectId": "my-app",
  "action": "refresh-state",
  "branch": "main",
  "expectedHeadSha": "0123456789abcdef0123456789abcdef01234567",
  "createdAtUtc": "2026-12-04T10:00:00Z"
}
-->

Optional human context. It has no effect on the action.
~~~

All seven JSON properties are required. Duplicate JSON properties and unknown properties are rejected. `schemaVersion` must be integer `1`. The remaining rules are:

| Field | Rule |
|---|---|
| `requestId` | 1–64 ASCII letters, digits, `.`, `_`, or `-`; `.` and `..` are forbidden. |
| `projectId` | 1–63 lowercase ASCII letters, digits, and hyphens; begins with a letter or digit. |
| `action` | Up to 64 lowercase ASCII letters and hyphens. |
| `branch` | Non-empty, at most 255 characters, no control characters. |
| `expectedHeadSha` | Exactly 40 or 64 hexadecimal characters. |
| `createdAtUtc` | ISO timestamp ending in `Z`, with seconds and optional 1–7 fractional digits. Offsets are rejected. |

Malformed UTF-8/JSON, incomplete or duplicate markers, wrong JSON types, missing fields, unsupported versions, and invalid field values are rejected with a bounded receipt. Parsing is strict and does not deserialize unknown fields.

## Request schema v2

Schema v2 supports the configured `run-test-profile` action. It adds one required `profile` string to the v1 fields; unknown and duplicate fields remain rejected. No executable, argument list, environment value, or working directory can be supplied by the agent.

~~~markdown
<!-- pushdalimits-request:v2
{
  "schemaVersion": 2,
  "requestId": "test-main-001",
  "projectId": "my-app",
  "action": "run-test-profile",
  "profile": "unit-tests",
  "branch": "main",
  "expectedHeadSha": "0123456789abcdef0123456789abcdef01234567",
  "createdAtUtc": "2026-12-04T10:00:00Z"
}
-->

Optional context remains inert.
~~~

All v1 fields and rules still apply. The header marker and integer `schemaVersion` must both say `2`. V1 remains supported for `refresh-state`; v1 rejects `run-test-profile`, and v2 currently accepts only `run-test-profile`.

## Implemented action and policy

`refresh-state` resolves the registered project, requires explicit permission in `allowedAgentActions`, and checks that the current branch and HEAD match the request. It writes a state report and completed receipt without changing the repository or contacting GitHub.

`run-test-profile` requires the same project/action/branch/SHA checks plus the named profile in local project configuration. The request cannot alter the configured process. The repository must have a committed HEAD and a clean working tree before launch. The runner uses `ProcessStartInfo.ArgumentList` with shell execution disabled, the configured project-relative working directory, timeout, output cap, and inherited-environment allowlist. It stores Markdown and JSON results under the profile ID and tested SHA. The service rechecks HEAD and working-tree state afterward; a changed or unverifiable checkout marks the result stale. Process failures, timeouts, and cancellations are recorded as results. The owner should treat profiles as trusted local code execution because they can run repository scripts with the user's permissions.

Actions are disabled by default. Register the permission explicitly:

~~~powershell
dotnet run --project PushDaLimits.Cli -- project add `
  --id my-app --name "My App" `
  --repo "C:/src/my-app" --exchange-dir "C:/agent-exchange/my-app" `
  --allow-agent-action refresh-state
~~~

Existing version 1 configuration files without `allowedAgentActions` load with an empty allowlist. Add `run-test-profile` permission through `project profile add ... --allow-request`; this permits agents to select an existing profile by ID, not to change its command. Do not enable a request action unless the owner explicitly opts in.

## Lifecycle and idempotency

1. The agent writes a complete temporary file and renames it into `inbox/` when possible.
2. `project process-requests <id>` acquires the per-project lock and atomically claims a file into `processing/`.
3. The app bounds and parses the file, checks project identity, action support and allowlist, branch, expected HEAD, and prior receipt.
4. For `refresh-state`, it writes a state report. For `run-test-profile`, it checks that the checkout is clean, runs the configured profile, verifies repository state again, and writes the result. It then writes Markdown and JSON receipt projections. The JSON receipt is the idempotency lookup index and is published last.
5. The claimed source file moves to `done/` for success or `failed/` for rejection/failure.
6. If processing is interrupted, the next invocation resumes a claimed file. Replaying a request ID returns its original receipt and does not repeat the action.

Malformed files without a usable request ID receive an operation receipt keyed by the generated operation ID; `project request-status` requires a valid request ID and therefore cannot look up those receipts by request ID.

## State report

The state projection records schema version, project ID, snapshot time, branch/detached state, exact HEAD SHA (when available), dirty state, bounded change counts, upstream comparison state, ahead/behind counts, freshness, and generic warnings. It does not expose repository paths, changed file paths, remote URLs, credentials, or arbitrary request context. Remote freshness remains `unknown` because Git status does not fetch.

Markdown and JSON are deterministic projections encoded as UTF-8 without a BOM and written through temporary files in the destination directory. Timestamps are UTC. A report contains the precise SHA observed by the Git snapshot.

## CLI and menu

~~~powershell
dotnet run --project PushDaLimits.Cli -- project sync my-app [--json]
dotnet run --project PushDaLimits.Cli -- project process-requests my-app [--json]
dotnet run --project PushDaLimits.Cli -- project request-status my-app refresh-main-001 [--json]
dotnet run --project PushDaLimits.Cli -- project profile list my-app [--json]
dotnet run --project PushDaLimits.Cli -- project test my-app unit-tests [--json]
~~~

The interactive menu provides the state, request, and test-run operations. `--json` emits structured results for successful commands and structured errors for command/storage failures. Request rejections and failures are individual receipts in the batch result; they do not turn the whole batch command into a transport error. CLI and menu can run configured profiles; profile configuration is currently managed through the CLI.

## Security and compatibility rules

- Never execute Markdown, use request context as a command, or interpolate request fields into a shell.
- Project registration is the local policy authority; action support and explicit allowlisting are both required.
- A stale branch or SHA is rejected before an action starts. Test profiles require a clean checkout and a result is marked stale if repository state cannot be verified unchanged afterward.
- Agent requests can select only a registered test profile by ID; process arguments and environment policy remain local configuration.
- Keep test output bounded and redact values inherited through the allowed environment list.
- Request IDs are validated before lookup and hashed before becoming storage filenames.
- Enforce bounds before allocating or parsing request contents; keep queue scans and batch processing finite.
- Keep report fields compact and sanitized. Do not add private paths or full diffs to agent-facing state by default.
- Breaking request changes require a new schema version. Maintain a fixture and tests for each supported version.
- Schema changes require a new version. Keep fixtures and compatibility tests for both v1 and v2.
- Future mutating actions must check expected branch/SHA immediately before mutation and must not create or rewrite commits.

## Related documents

- [Roadmap](ROADMAP.md)
- [Architecture](ARCHITECTURE.md)
- [Technical design and TDD](TDD.md)
- [Configuration](CONFIGURATION.md)
