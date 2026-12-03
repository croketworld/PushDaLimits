# PushDaLimits — project index

> **Start here.** This page is the entry point for contributors, maintainers, and AI agents joining the project.

**Project:** PushDaLimits<br>
**Purpose:** Local Git/GitHub workflow coordination for AI coding agents<br>
**License:** MIT<br>
**Status:** Phase 2 audited and complete; Phase 3 — Agent exchange and Markdown state is next<br>
**Last reviewed:** 2026-12-03

## Current state at a glance

- The Visual Studio solution contains the CLI, Core, Infrastructure, and xUnit test projects, all targeting .NET 11.
- Phase 1 implements user-level versioned JSON configuration and project registration: init, add, list, show, and remove.
- Phase 2 adds local Git status snapshots, ahead/behind comparison against cached tracking refs, and bounded repository discovery.
- A deep Phase 2 audit fixed CLI dispatch/output regressions, a discovery-budget bug, and all 442 `latest-all` analyzer warnings; see [Phase 2 audit](PHASE2_AUDIT.md).
- The interactive menu and scripted CLI use the same registry, with human or JSON status/discovery output.
- Git status does not fetch. GitHub integration, agent request processing, MCP server, and Agent Skills installer are still planned.
- Phase 0, Phase 1, and Phase 2 are committed locally on dev. This agent creates local commits only and does not push.

Current functionality includes project configuration and read-only local Git inspection. Do not describe later roadmap capabilities as available.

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
| 6 | CONFIGURATION.md | Version 1 user configuration shape and CLI operations. |
| 7 | AGENT_EXCHANGE.md | Future Markdown request/report contract and safety rules. |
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
- [Configuration contract](CONFIGURATION.md) — implemented JSON schema, path validation, and CLI examples.
- [Agent exchange contract](AGENT_EXCHANGE.md) — future Markdown request lifecycle and safety rules.
- [Architecture decisions](DECISIONS.md) — accepted choices and consequences.

At repository root:

- README.md is the English public introduction and quick start.
- AGENTS.md gives coding agents the required project workflow.
- CONTRIBUTING.md explains local development and phase completion.
- PushDaLimits.sln is the Visual Studio solution.
- PushDaLimits.Cli is the console host and menu.
- PushDaLimits.Core contains models, validation, and application services.
- PushDaLimits.Infrastructure contains local configuration storage and platform paths.
- PushDaLimits.UnitTests contains xUnit v3/VSTest unit and CLI contract tests.
- `project status <id> [--json]` reports local Git state; `project discover` lists bounded repository candidates without registering them.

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
