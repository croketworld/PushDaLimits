# PushDaLimits — project index

> **Start here.** This page is the entry point for contributors, maintainers, and AI agents joining the project.

**Project:** PushDaLimits<br>
**Purpose:** Local Git/GitHub workflow coordination for AI coding agents<br>
**License:** MIT<br>
**Status:** Phases 1–4 complete; Phase 5 — GitHub read-only integration is next<br>
**Last reviewed:** 2026-12-04

## Current state at a glance

- The Visual Studio solution contains the CLI, Core, Infrastructure, and xUnit test projects, all targeting .NET 11.
- Phase 1 implements user-level versioned JSON configuration and project registration: init, add, list, show, and remove.
- Phase 2 adds local Git status snapshots, ahead/behind comparison against cached tracking refs, and bounded repository discovery.
- A deep Phase 2 audit fixed CLI dispatch/output regressions, a discovery-budget bug, and all 442 `latest-all` analyzer warnings; see [Phase 2 audit](PHASE2_AUDIT.md).
- Phase 3 adds a strict Markdown/JSON request envelope, explicit per-project `refresh-state` allowlisting, atomic state projections, recoverable/idempotent request processing, durable receipts, CLI commands, and menu actions.
- Phase 4 adds project-owned test profiles, bounded process execution without a shell, SHA-scoped Markdown/JSON results, and schema v2 `run-test-profile` requests while preserving v1 `refresh-state`.
- The interactive menu and scripted CLI share application services. The CLI manages profiles; both CLI and menu can run them. `project sync`, `project process-requests`, and `project request-status` remain available.
- Test profiles require a clean checkout, receive only allowlisted inherited environment variables, and mark results stale if repository state changes. Git status still does not fetch.
- GitHub integration is next. MCP and Agent Skills remain planned after core operational functionality. All phases through 4 are committed locally on `dev`; this agent creates local commits only and does not push.

Current functionality includes project configuration, read-only local Git inspection, compact Markdown/JSON state reports, validated v1/v2 agent requests, and named test profiles. GitHub operations, MCP tools, and Agent Skills are not implemented yet.

## Handoff instructions for any contributor or agent

1. Read [Current development status](STATUS.md) and this index before changing files.
2. Check the current local Git status and recent commits. The status document may lag a local change.
3. Read the active phase in [Roadmap](ROADMAP.md), then the relevant design sections in [TDD](TDD.md), [Architecture](ARCHITECTURE.md), and [Agent exchange contract](AGENT_EXCHANGE.md).
4. Work only on the current phase unless the owner explicitly redirects the scope. Follow test-first development and the phase acceptance gate.
5. Update the necessary documentation in the local working copy and synchronize the tracked repository docs/ copy.
6. Update STATUS.md and this index after a phase. Create a local commit at the phase boundary when code changes.
7. Do not push this repository to origin. The owner performs the push.
8. Preserve the invariants in [Architecture decisions](DECISIONS.md): agents create local commits; PushDaLimits does not create or rewrite commits; no arbitrary commands from agent Markdown.

## Read in this order

| Order | Document | Why it matters |
|---|---|---|
| 1 | INDEX.md | Project purpose, real status, handoff process, and links. |
| 2 | STATUS.md | Current phase, completed work, checks, open issues, and exact next task. |
| 3 | ROADMAP.md | Phase boundaries, dependencies, acceptance gates, and expected commits. |
| 4 | TDD.md | Technical structure, behavior contracts, security, and test-first rules. |
| 5 | ARCHITECTURE.md | System components and dependency boundaries. |
| 6 | CONFIGURATION.md | Version 1 user configuration shape, test profiles, and CLI operations. |
| 7 | AGENT_EXCHANGE.md | Implemented v1/v2 Markdown request/report contract and safety rules. |
| 8 | DECISIONS.md | Decisions that should not be silently reversed. |
| 9 | PROJECT_BRIEF.md | Product goals, scope, non-goals, and success measures. |

## Documentation map

- [Public README template](README_TEMPLATE.md) — reusable public README structure adapted for CroketWorld tools.
- [Project brief](PROJECT_BRIEF.md) — audience, goals, constraints, and product scope.
- [Technical Design Document and TDD strategy](TDD.md) — architecture, contracts, test plan, and MCP/skills integration rules.
- [Development roadmap](ROADMAP.md) — twelve detailed phases and acceptance gates.
- [Current development status](STATUS.md) — live project handoff state.
- [Phase 2 deep audit](PHASE2_AUDIT.md) — defects found, fixes, analyzer cleanup, tests, and audit handoff.
- [Architecture overview](ARCHITECTURE.md) — components, data, failures, and trust boundaries.
- [Configuration contract](CONFIGURATION.md) — implemented JSON schema, profile validation, and CLI examples.
- [Agent exchange contract](AGENT_EXCHANGE.md) — implemented v1/v2 Markdown request lifecycle and safety rules.
- [Architecture decisions](DECISIONS.md) — accepted choices and consequences.

At repository root:

- README.md is the English public introduction and quick start.
- AGENTS.md gives coding agents the required project workflow.
- CONTRIBUTING.md explains local development and phase completion.
- PushDaLimits.sln is the Visual Studio solution.
- PushDaLimits.Cli is the console host and menu.
- PushDaLimits.Core contains models, validation, and application services.
- PushDaLimits.Infrastructure contains local configuration, Git process, and agent-exchange file adapters.
- PushDaLimits.UnitTests contains xUnit v3/VSTest unit and CLI contract tests.
- PushDaLimits.TestProcess is a harmless child-process fixture for timeout, cancellation, argument, and output tests.
- `project status <id> [--json]` reports local Git state; `project sync`, `project process-requests`, and `project request-status` use the configured agent exchange; `project discover` lists bounded repository candidates without registering them.

## Project principles

- **Local-first:** source repositories and credentials stay under the user's control.
- **Small context:** default agent-facing snapshots are concise and tied to a commit SHA.
- **Explicit actions:** project policy and a request allowlist control remote writes.
- **Shared application core:** CLI, menu, and eventual MCP tools use the same validated services.
- **No generated commits:** agents own local code commits; the app coordinates existing commits.
- **Portable integration:** MCP tools and Agent Skills remain complementary and vendor-neutral where possible.
- **Public and understandable:** all project docs needed by a fresh contributor are tracked in the repository.

## Local documentation mirror

On the original working copy, the external documentation directory is stored in the repository-local Git setting pdl.docsPath. Retrieve it with git config --local --get pdl.docsPath. A fresh clone does not need this setting because the complete public documentation lives under docs/. Do not add machine-specific absolute paths to tracked project files.

## Phase closure checklist

Before marking a phase complete:

- All phase deliverables exist and are reviewed.
- Required build, test, format, and smoke checks are recorded, including skips or failures.
- Acceptance criteria in ROADMAP.md are met.
- README and affected design/contract docs reflect actual behavior.
- The local documentation copy and repository docs/ copy agree.
- STATUS.md and INDEX.md identify the next phase and exact next task.
- A local commit exists for the phase if code changed.
- No push to origin was performed.
