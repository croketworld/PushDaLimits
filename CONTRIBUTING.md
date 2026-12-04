# Contributing to PushDaLimits

Thank you for helping improve PushDaLimits. The repository is public and MIT licensed. The current implementation covers project configuration, local Git inspection, agent exchange requests, and configured test profiles; GitHub integration, MCP, and Agent Skills remain planned. Check the roadmap before assuming later features are available.

## Start here

Read [docs/INDEX.md](docs/INDEX.md), then [docs/STATUS.md](docs/STATUS.md). Work only on the active phase in [docs/ROADMAP.md](docs/ROADMAP.md) unless the owner asks for another scope.

## Development setup

- Install the .NET 11 SDK.
- Open PushDaLimits.sln in Visual Studio, or use the .NET CLI.
- Install Git for local Git adapter development.
- Use a disposable repository and mock GitHub responses for tests. Do not run normal tests against personal repositories or credentials.

Build the complete solution with:

<pre><code>dotnet build PushDaLimits.sln</code></pre>

For a full analyzer gate, force a Release rebuild so incremental compilation cannot hide diagnostics:

<pre><code>dotnet build PushDaLimits.sln -t:Rebuild -c Release
dotnet test PushDaLimits.sln -c Release
dotnet format whitespace PushDaLimits.sln --verify-no-changes</code></pre>

For Visual Studio debugging, set PushDaLimits.Cli as the startup project.

## Development workflow

- Follow the test-first cycle in docs/TDD.md.
- Keep Core independent of CLI, Git process, GitHub SDK, and MCP transport details.
- Use typed arguments and structured results. Never build shell commands from agent-provided content.
- Add an ADR when changing an accepted architecture decision.
- In the original checkout, find the local documentation workspace with git config --local --get pdl.docsPath and synchronize changed Markdown into docs/. In a fresh clone without that setting, edit docs/ directly.
- Keep README claims aligned with functionality that actually exists.

## Phase completion

A phase is complete only after its ROADMAP.md acceptance gate passes, required checks and skips are recorded, STATUS.md and INDEX.md are updated, and the documentation copies agree. Create a local Git commit at every phase boundary where code changed.

Use a concise conventional commit subject, for example:

<pre><code>feat: inspect local git state
docs: record GitHub read-only integration
fix: reject stale agent requests</code></pre>

The repository owner handles publication and release. Development agents create local commits only and do not push to origin.

## Reporting problems

Include the failing command, expected behavior, actual output, and a minimal reproduction. Remove secrets and private repository data from public issues.
