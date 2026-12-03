# PushDaLimits — Git workflows for AI coding agents

<p align="center">
  <strong>Keep agents focused on code. Handle repository state and delivery locally.</strong>
</p>

<p align="center">
  <a href="LICENSE"><img alt="MIT License" src="https://img.shields.io/badge/license-MIT-blue.svg"></a>
  <a href="https://dotnet.microsoft.com/"><img alt=".NET 11" src="https://img.shields.io/badge/.NET-11.0-512BD4"></a>
</p>

> **Early development:** PushDaLimits is in Phase 1. This build contains the console scaffold and xUnit test project; project registration and configuration are the next implementation steps. Git and GitHub workflows are planned.

## What is PushDaLimits?

PushDaLimits is a local-first .NET console application for coordinating Git and GitHub work across AI coding agents. It is designed to inspect local repository state, run configured checks, and give agents concise, commit-specific Markdown reports so they can spend their context on the requested code change.

Agents will create commits in the local repository. PushDaLimits will detect those commits and coordinate approved follow-up operations; it will not create or rewrite commits.

## Key features

The roadmap includes:

- Register local projects and their agent-exchange directories.
- Report working-tree changes and commits that are ahead of the configured upstream.
- Publish compact Markdown state and test results for agents to read.
- Process versioned, validated requests written by agents in Markdown.
- Run project-owned test profiles and associate every result with the exact commit SHA.
- Read pull request, review, and CI status from GitHub.
- Push existing commits and manage pull requests when project policy allows.
- Provide the same operations through an interactive menu, non-interactive CLI, and a local MCP server.
- Distribute portable Agent Skills with setup support for compatible agent clients.

These capabilities will be marked as implemented here as they land. For the live phase and acceptance gates, start with the [project index](docs/INDEX.md) and [roadmap](docs/ROADMAP.md).

## Prerequisites

- .NET 11 SDK.
- Visual Studio with .NET 11 support, or any editor with the .NET CLI.
- Git for the planned repository operations.

## Build and run

From the repository root:

~~~bash
dotnet restore PushDaLimits.sln
dotnet build PushDaLimits.sln
dotnet test PushDaLimits.sln
dotnet run --project PushDaLimits.Cli
~~~

Open <strong>PushDaLimits.sln</strong> in Visual Studio, set <strong>PushDaLimits.Cli</strong> as the startup project, and press F5 to debug.

At this stage the console reports that the application is under development. The project-registration and configuration commands are being implemented in Phase 1.

## Project layout

~~~text
PushDaLimits.sln
PushDaLimits.Cli/            Console entry point (current scaffold)
PushDaLimits.UnitTests/      xUnit v3 unit tests (VSTest-compatible)
PushDaLimits.Core/           Application use cases and policy (Phase 1)
PushDaLimits.Infrastructure/ Local configuration and external adapters (introduced by feature)
docs/                        Design, current state, agent contract, and roadmap
~~~

## Agent integration

The intended integration has two layers:

1. A local MCP server will provide typed tools and project-state resources.
2. Portable Agent Skills will explain when and how agents should use those tools.

MCP tool access and skill installation are separate concerns. Setup support will be adapted to each agent client that documents a compatible installation path. See [the technical design](docs/TDD.md#13-mcp-and-agent-skills-integration).

## Documentation

- [Start here: project index](docs/INDEX.md)
- [Technical design and TDD strategy](docs/TDD.md)
- [Phased roadmap](docs/ROADMAP.md)
- [Current development status](docs/STATUS.md)
- [Architecture overview](docs/ARCHITECTURE.md)
- [Agent exchange contract](docs/AGENT_EXCHANGE.md)
- [Contributing guide](CONTRIBUTING.md)

## License

PushDaLimits is released under the [MIT License](LICENSE).
