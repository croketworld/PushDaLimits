# PushDaLimits — project index

> **Start here.** This page is the entry point for contributors, maintainers, and AI agents joining the project.

**Project:** PushDaLimits<br>
**Purpose:** Local Git/GitHub workflow coordination for AI coding agents<br>
**License:** MIT<br>
**Status:** Phase 1 — Application foundation in progress<br>
**Last reviewed:** 2026-12-03

## Current state at a glance

- A Visual Studio solution and .NET 11 console shell exist.
- The CLI still prints a bootstrap notice; an xUnit v3 test project is now part of the solution.
- No Git inspection, GitHub integration, agent request processing, MCP server, or skills installer exists yet. The xUnit runner is wired, but product behavior tests are being added with the Phase 1 core.
- Phase 0 has been committed locally. The initial commit is visible in the local Git log.
- Development continues on the local dev branch. This agent creates local commits only and does not push.
- Phase 1 is active. The next implementation step is the Core configuration and project-registration model with validation tests.

Treat the current code as a scaffold. Do not describe planned behavior as available functionality.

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
| 6 | AGENT_EXCHANGE.md | Request/report contract for agents and the app. |
| 7 | DECISIONS.md | Decisions that should not be silently reversed. |
| 8 | PROJECT_BRIEF.md | Product goals, scope, non-goals, and success measures. |

## Documentation map

- [README template](README_TEMPLATE.md) — reusable public README structure adapted for CroketWorld tools.
- [Project brief](PROJECT_BRIEF.md) — audience, goals, constraints, and product scope.
- [Technical Design Document and TDD strategy](TDD.md) — architecture, contracts, test plan, and MCP/skills integration rules.
- [Development roadmap](ROADMAP.md) — twelve detailed phases and acceptance gates.
- [Current development status](STATUS.md) — live project handoff state.
- [Architecture overview](ARCHITECTURE.md) — components, data, failures, and trust boundaries.
- [Agent exchange contract](AGENT_EXCHANGE.md) — Markdown request lifecycle and safety rules.
- [Architecture decisions](DECISIONS.md) — accepted choices and consequences.

At repository root:

- README.md is the English public introduction and quick start.
- AGENTS.md gives coding agents the required project workflow.
- CONTRIBUTING.md explains local development and phase completion.
- PushDaLimits.sln is the Visual Studio solution.
- PushDaLimits.Cli is the current console scaffold.
- PushDaLimits.UnitTests contains the xUnit v3/VSTest test project.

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
