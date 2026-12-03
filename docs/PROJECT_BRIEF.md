# Project brief

**Product:** PushDaLimits<br>
**Owner:** CroketWorld<br>
**Status:** Bootstrap; product behavior is not implemented yet<br>
**Updated:** 2026-12-03

## Mission

Give local AI coding agents a compact, trustworthy view of Git and GitHub project state, and let a user-controlled local application handle repeatable repository and delivery operations.

The agent should spend its context on the requested code change. PushDaLimits should provide the current branch, commit and test facts, and perform only the repository actions allowed by the project policy.

## Users

- A developer coordinating one or more local Git repositories with AI coding agents.
- An AI agent that can read and write files in a configured exchange directory, call the CLI, or connect through a supported MCP client.
- A maintainer who reviews the state, configures projects, and chooses how much automation to enable.

## Problem

Agents often repeat routine Git and GitHub inspection, interpret large command outputs, and reconstruct project state from several sources. That work consumes model context and calls while making it easier to act on stale information.

PushDaLimits will centralize this work locally, retain an auditable state history, and provide compact, targeted results.

## Product goals

1. Keep the local developer in control of repositories and credentials.
2. Detect working-tree changes and local commits that are not on the configured upstream.
3. Produce short Markdown state and test reports that agents can read from the project exchange directory.
4. Accept agent requests through a strict, versioned contract and validate them before any operation.
5. Offer the same application operations through an interactive menu, non-interactive CLI, and eventually MCP.
6. Make the solution buildable and debuggable in Visual Studio.
7. Keep the public GitHub repository self-contained, documented, and MIT licensed.
8. Add MCP and portable Agent Skills only after the core CLI and menu are operational.

## Non-goals for the first release

- Creating commits for agents.
- Replacing Git, GitHub, CI, or a code-review model.
- Running arbitrary shell commands copied from Markdown.
- Automatically merging pull requests or deleting branches.
- Uploading repositories, prompts, diffs, tokens, or test output to a hosted AI service.
- Depending on a single AI vendor’s proprietary skill format.

## Operating commitments

- Agents may commit locally; PushDaLimits does not create commits.
- Detecting a local commit and publishing it are separate operations.
- All remote writes are explicit, configured, logged, and idempotent where possible.
- Markdown is the human-readable interface; request metadata is validated against a versioned schema.
- The application reads only registered projects and configured exchange paths by default.
- An empty or invalid request is reported without modifying the repository.
- No push to origin is made by the project agent during development; the owner handles publication.

## Success measures

These are targets for the first operational release and will be refined with real usage:

- A project status query returns branch, dirty state, upstream divergence, recent commit, and configured GitHub status without requiring an agent to run separate discovery commands.
- The agent-facing status is concise, stable, timestamped, and identifies the commit SHA it describes.
- Every run records its operation ID, project, branch, starting commit, action, result, duration, and any relevant report path.
- Re-running the same request does not create duplicate pushes or pull requests.
- A failed or stale request is visible and does not silently disappear.
- Unit and integration tests cover the safety invariants and the primary user flows.
- A fresh clone can be opened and built through the Visual Studio solution.

## Constraints and assumptions

- The initial target framework is .NET 11.
- Git is invoked through the installed Git executable so existing Git configuration, hooks, and credential helpers continue to apply.
- GitHub authentication should reuse a supported user credential flow; secrets must not be written into project Markdown or committed configuration.
- The requested local documentation directory is maintained alongside a synchronized copy in the public repository under docs/.
- The precise set of agent clients supported by the skill installer is an implementation decision for the MCP/skills phases, based on their documented current integration points.

## Vocabulary

- **Working-tree change:** staged, unstaged, or untracked file state not represented by the current commit.
- **Pending local commit:** commit reachable from the local branch and not from its configured upstream.
- **Exchange directory:** configured directory where the application writes state and reads agent requests.
- **Agent request:** versioned metadata plus optional Markdown context that asks the application to perform an allowed action.
- **Skill:** portable agent instructions packaged as a SKILL.md and optional references, scripts, or assets.
- **MCP server:** protocol endpoint that exposes typed tools and optionally resources to compatible clients.
