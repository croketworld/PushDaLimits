# Architecture decisions

This page records decisions that guide implementation. A decision is changed through a documented amendment, not by silently changing the roadmap.

## Decision index

| ID | Decision | Status |
|---|---|---|
| ADR-0001 | One application core with CLI and future MCP adapters | Accepted |
| ADR-0002 | Use the installed Git executable for Git operations | Accepted |
| ADR-0003 | Keep the application local-first and secrets out of project files | Accepted |
| ADR-0004 | Agents create local commits; PushDaLimits never creates commits | Accepted |
| ADR-0005 | Build MCP only after the core CLI and menu are operational | Accepted |
| ADR-0006 | Package Agent Skills separately and add client-specific setup support | Accepted |
| ADR-0007 | Maintain requested external docs plus a public repository copy | Accepted |
| ADR-0008 | Make remote mutations policy-controlled, explicit, and auditable | Accepted |
| ADR-0009 | Use xUnit v3 with the VSTest adapter | Accepted |

## ADR-0001: One application core with multiple adapters

**Context:** The product needs an interactive console, scriptable CLI, file-based agent handoff, and later MCP. Implementing each independently would duplicate authorization and repository rules.

**Decision:** Put use cases and policy in PushDaLimits.Core. The CLI, menu, and eventual MCP server call the same application services. Infrastructure adapters implement Git, GitHub, configuration, exchange storage, and test execution boundaries.

**Consequences:** New interfaces can be added without changing domain rules. The initial solution can start small and add projects as needed. MCP must remain a transport adapter rather than becoming a second application.

## ADR-0002: Use the installed Git executable

**Context:** The app must respect user remotes, hooks, SSH/HTTPS setup, credential helpers, worktrees, and normal Git configuration.

**Decision:** Invoke Git with argument lists and a fixed executable path. Parse stable machine-readable output for state. Do not build shell strings from agent or repository input.

**Consequences:** Git must be installed. The application must handle process timeouts and platform-specific path details. Temporary Git repositories can support integration tests.

## ADR-0003: Local-first configuration and credentials

**Context:** A local workflow tool should not upload source data or leak credentials into project files.

**Decision:** Store non-secret configuration and operation history locally. Reuse an explicitly supported GitHub credential mechanism and never serialize tokens into Markdown, JSON project configuration, logs, or MCP responses.

**Consequences:** Authentication discovery and refresh failures must be visible. Public documentation must explain credential setup before enabling GitHub actions.

## ADR-0004: Agents create commits; PushDaLimits does not

**Context:** The requested workflow gives coding agents responsibility for local commits, while the app detects and coordinates already-created commits.

**Decision:** The app may inspect commits, run configured checks, push existing commits, and manage pull requests when policy allows. It does not create, amend, squash, or rewrite commits.

**Consequences:** The app needs clear state for dirty changes versus committed-but-unpublished work. Push operations must reference an expected branch and SHA.

## ADR-0005: MCP comes after operational CLI and menu

**Context:** MCP is important, but exposing a tool contract before the application can safely perform the underlying use cases would freeze a poor interface.

**Decision:** Finish and verify the core application, CLI, menu, Git/GitHub operations, and automation policy before developing the MCP server.

**Consequences:** The CLI is the first operational interface. MCP reuses existing services and inherits the same policy and tests.

## ADR-0006: Portable skills plus client adapters

**Context:** MCP standardizes discoverable tools and resources. Agent Skills are a separate portable instruction format, and agent clients differ in how they discover MCP servers and install skills.

**Decision:** Ship portable SKILL.md packages that guide agents through the MCP workflows. Provide a small, explicitly supported setup/installer adapter per agent where its documented configuration allows it. MCP itself is not treated as a universal skill installer.

**Consequences:** Maintain a client compatibility matrix, validate skill metadata against the open specification, and make installation idempotent and reversible. A client without a documented skill install path may receive manual setup instructions rather than an unsafe filesystem change.

## ADR-0007: External working documentation and repository mirror

**Context:** The requested authoring directory is outside the Git working tree, while public contributors need the index, design, and status documents inside the GitHub repository.

**Decision:** Maintain the requested the external local working directory as the local working copy and synchronize each committed document into the repository's docs/ directory. The repository copy is the public distributable and the local working copy is updated at each phase boundary.

**Consequences:** Every phase checklist includes updating both locations and checking they match. Only the repository copy is staged and committed.

## ADR-0008: Explicit, policy-controlled remote writes

**Context:** Scriptable automation and MCP tools need to work without prompts, but pushes and pull request changes have remote side effects.

**Decision:** Separate read-only and mutating capabilities. Every mutating action must be enabled by project policy, tied to a registered project and expected SHA, idempotent where possible, and recorded. Dry-run is available. Non-interactive mode does not silently bypass policy.

**Consequences:** The CLI can be automated while still failing closed for disallowed or stale actions. Merge, force push, remote reset, and branch deletion remain outside the initial release.
## ADR-0009: xUnit v3 with the VSTest adapter

**Context:** The project needs deterministic unit tests that run from the .NET CLI and are discoverable in Visual Studio Test Explorer.

**Decision:** Use xUnit v3 with xunit.runner.visualstudio and Microsoft.NET.Test.Sdk. Keep unit tests in PushDaLimits.UnitTests; add a separate integration-test project when filesystem, Git process, or HTTP boundaries need it.

**Consequences:** dotnet test and Visual Studio use the same test suite. Tests must remain isolated from personal credentials, real repositories, and live GitHub state.
