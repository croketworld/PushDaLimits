# PushDaLimits

<p align="center">
  <strong>Keep agents focused on code. Let PushDaLimits handle the Git workflow.</strong>
</p>

<p align="center">
  A local-first .NET console application for coordinating Git and GitHub work across AI coding agents.
</p>

> **Project status: bootstrap / early development.** The repository contains the Visual Studio solution, project charter, technical design, and phased roadmap. Git and GitHub automation is not implemented yet.

## Why PushDaLimits?

AI coding agents are good at changing code, but they can spend time and context checking branches, commits, test results, and pull requests. PushDaLimits is being designed to handle that repeatable workflow locally and give agents a compact, current project summary.

Agents remain responsible for making local commits. PushDaLimits will inspect those commits and, according to configured policy and explicit requests, coordinate tests and GitHub operations.

## Planned capabilities

- Register local projects and their agent-exchange directories.
- Inspect working-tree changes, branches, upstream divergence, and local commits waiting to be pushed.
- Publish concise Markdown state and test reports for agents to read.
- Process validated, structured requests written by agents in Markdown files.
- Run named, project-configured test profiles and record results against a commit SHA.
- Read GitHub pull request, review, and CI status; later, perform explicitly enabled push and pull request actions.
- Provide both an interactive console menu and scriptable, non-interactive commands with JSON output.
- After the core application is operational, expose its existing use cases through a local MCP server and distribute portable Agent Skills with client-specific setup support.

See the [project index](docs/INDEX.md) for the current state and the full plan.

## Quick start

### Requirements

- .NET 11 SDK.
- Visual Studio with .NET 11 support, or the .NET CLI.
- Git for Windows (or Git on your platform) for the planned repository operations.

### Build the current scaffold

From the repository root:

<pre><code>dotnet build PushDaLimits.sln
dotnet run --project PushDaLimits.Cli</code></pre>

The current executable prints a bootstrap message. Git/GitHub features will be added in the roadmap phases.

### Debug in Visual Studio

Open <strong>PushDaLimits.sln</strong>, select <strong>PushDaLimits.Cli</strong> as the startup project, and press F5. The solution uses the standard Visual Studio solution format and keeps the command-line project separate from the application core planned for later phases.

## Agent integration

The planned integration has two complementary parts:

1. A local MCP server will expose narrow, typed project and Git workflow tools, using the same application services as the CLI.
2. Portable Agent Skills will teach agents when and how to use those tools. A small adapter or documented setup may be needed for each agent because MCP standardizes tool access, while skill discovery and installation remain client-specific.

The first release will favor local stdio transport and least-privilege operations. See [TDD: Agent integration](docs/TDD.md#13-mcp-and-agent-skills-integration) for the design and [Roadmap](docs/ROADMAP.md) for its planned position after the core is operational.

## Documentation

- [Start here: project index](docs/INDEX.md)
- [Project brief](docs/PROJECT_BRIEF.md)
- [Technical Design Document and TDD strategy](docs/TDD.md)
- [Phased roadmap and acceptance gates](docs/ROADMAP.md)
- [Current development status](docs/STATUS.md)
- [Architecture overview](docs/ARCHITECTURE.md)
- [Agent exchange contract](docs/AGENT_EXCHANGE.md)
- [Architecture decisions](docs/DECISIONS.md)
- [Contribution and development guide](CONTRIBUTING.md)

## Documentation location

A local working copy of the documentation is maintained outside the repository. A synchronized copy lives under <strong>docs/</strong> so the public GitHub project remains self-contained and links work for every contributor. Update both copies at each phase boundary; only the repository copy is committed.

## License

PushDaLimits is released under the [MIT License](LICENSE).
