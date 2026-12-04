# PushDaLimits — Git workflows for AI coding agents

<p align="center">
  <strong>Keep agents focused on code. Handle repository state and delivery locally.</strong>
</p>

<p align="center">
  <a href="LICENSE"><img alt="MIT License" src="https://img.shields.io/badge/license-MIT-blue.svg"></a>
  <a href="https://dotnet.microsoft.com/"><img alt=".NET 11" src="https://img.shields.io/badge/.NET-11.0-512BD4"></a>
</p>

> **Early development:** Phases 1–4 are complete. PushDaLimits can inspect registered local Git repositories, publish compact Markdown/JSON state, run configured test profiles against a clean commit, and process allowlisted state-refresh and test requests. GitHub integration and the MCP server are still planned.

## What is PushDaLimits?

PushDaLimits is a local-first .NET console application for coordinating Git and GitHub work across AI coding agents. It is designed to inspect local repository state, run configured checks, and give agents concise, commit-specific Markdown reports so they can spend their context on the requested code change.

Agents will create commits in the local repository. PushDaLimits will detect those commits and coordinate approved follow-up operations; it will not create or rewrite commits.

## Available today

- Initialize a versioned JSON configuration in the current user's configuration directory.
- Register, list, show, and unregister local project directories and their agent-exchange directories.
- Use the same project registry from an interactive console menu or non-interactive CLI commands.
- Validate project IDs, directory paths, duplicate registrations, and configuration versions.
- Request JSON output and structured errors for project list, show, status, and discovery commands.
- Inspect branch, exact HEAD SHA, staged/unstaged/untracked changes, upstream, and ahead/behind commits with `project status`.
- Discover Git repositories and linked worktrees under a bounded directory depth without registering them automatically.
- Select a preferred project remote with `--remote` when registering a project.
- Publish an atomic local state snapshot as Markdown and JSON with `project sync`.
- Process strict, versioned Markdown request files with `project process-requests`, and inspect durable receipts with `project request-status`.
- Configure named test profiles with separate executable/arguments, a project-relative working directory, timeout, output cap, and inherited-environment allowlist.
- Run profiles from the CLI or menu. Store Markdown/JSON results under the profile ID and exact tested commit SHA; mark runs stale if the repository changes during execution.
- Process request schema v1 `refresh-state` and schema v2 `run-test-profile` requests. Agents select only a configured profile; they cannot provide executable paths or arguments.
- Explicitly allow agent actions per project; projects default to no agent actions.

Unregistering a project removes only its registration. It leaves repository and exchange files untouched.
Status is read-only and compares against the last locally cached upstream ref. It never fetches, so the remote's current freshness is unknown. A missing tracking ref is reported explicitly.

The `refresh-state` action only reads local Git state and writes exchange reports. `run-test-profile` runs a locally configured process without a shell, only when the working tree is clean, and ties the outcome to the verified HEAD. Both actions are scoped to a registered project and explicit allowlist. Request Markdown is untrusted input; context text is never executed. Test profiles can run repository code under the user's trust boundary. See the [agent exchange contract](docs/AGENT_EXCHANGE.md) and [configuration guide](docs/CONFIGURATION.md).

## Planned capabilities

- Read pull request, review, and CI status from GitHub.
- Push existing commits and manage pull requests when project policy allows.
- Provide the same operations through a local MCP server after the core CLI and menu are operational.
- Distribute portable Agent Skills with setup support for compatible agent clients.

For the phase gates and the exact implementation status, start with the [project index](docs/INDEX.md) and [roadmap](docs/ROADMAP.md).

## Prerequisites

- .NET 11 SDK.
- Visual Studio with .NET 11 support, or any editor with the .NET CLI.
- Git must be installed and available on `PATH` for repository status and discovery. Configuration and project registration do not invoke Git.

## Build and test

From the repository root:

~~~bash
dotnet restore PushDaLimits.sln
dotnet build PushDaLimits.sln
dotnet test PushDaLimits.sln
dotnet run --project PushDaLimits.Cli -- --help
~~~

Open <strong>PushDaLimits.sln</strong> in Visual Studio, set <strong>PushDaLimits.Cli</strong> as the startup project, and press F5 to debug. The xUnit test project is discoverable by both <code>dotnet test</code> and Visual Studio Test Explorer.

## Quick start

Create the local configuration, then register an existing project directory and exchange directory:

~~~powershell
dotnet run --project PushDaLimits.Cli -- config init
dotnet run --project PushDaLimits.Cli -- project add --id my-app --name "My App" --repo "C:/src/my-app" --exchange-dir "C:/agent-exchange/my-app"
dotnet run --project PushDaLimits.Cli -- project list --json
dotnet run --project PushDaLimits.Cli -- project show my-app
dotnet run --project PushDaLimits.Cli -- project status my-app
dotnet run --project PushDaLimits.Cli -- project status my-app --json
dotnet run --project PushDaLimits.Cli -- project sync my-app
dotnet run --project PushDaLimits.Cli -- project profile add my-app --id unit-tests --executable dotnet --working-directory . --timeout-seconds 900 --max-output-chars 65536 --arg test --arg MyApp.sln --arg --configuration --arg Release --env PATH --env DOTNET_ROOT --allow-request
dotnet run --project PushDaLimits.Cli -- project profile list my-app
dotnet run --project PushDaLimits.Cli -- project test my-app unit-tests --json
dotnet run --project PushDaLimits.Cli -- project discover --root "C:/src" --max-depth 3 --json
dotnet run --project PushDaLimits.Cli -- project remove my-app
~~~

Both directories must already exist. Status and `project sync` inspect the registered directory and resolve the actual repository root, including linked worktrees. Discovery reports candidates only; register a chosen repository explicitly with `project add`. The exchange directory may be inside the repository if you choose; generated exchange files will then appear in Git status unless ignored.

To let an agent request a state refresh, add the explicit action permission when registering a project. For a test profile, use `project profile add ... --allow-request`; this adds only the `run-test-profile` permission. Both permissions can be granted independently.

~~~powershell
dotnet run --project PushDaLimits.Cli -- project add --id my-app --name "My App" --repo "C:/src/my-app" --exchange-dir "C:/agent-exchange/my-app" --allow-agent-action refresh-state
dotnet run --project PushDaLimits.Cli -- project process-requests my-app --json
dotnet run --project PushDaLimits.Cli -- project request-status my-app refresh-main-001 --json
~~~

Requests are UTF-8 Markdown files in `inbox/` with a strict versioned JSON comment at the top. Schema v1 supports `refresh-state`; schema v2 adds `run-test-profile` with a configured `profile` ID. Each request's branch and expected commit SHA must match the current checkout. Test profiles also require a clean working tree. Test reports are saved under `outbox/tests/<profile>/<sha>/`; the exchange directory also contains concise state and operation receipts. See the [request example and full contract](docs/AGENT_EXCHANGE.md).

On Windows the default configuration file is under <code>%LOCALAPPDATA%/PushDaLimits/config.json</code>. On other platforms PushDaLimits uses <code>$XDG_CONFIG_HOME/pushdalimits/config.json</code>, or <code>~/.config/pushdalimits/config.json</code> when XDG_CONFIG_HOME is unset. Set <code>PUSHDALIMITS_CONFIG_PATH</code> to use a different file, such as a temporary config in a script or test.

Run <code>dotnet run --project PushDaLimits.Cli</code> in a terminal to open the interactive menu. When standard input is redirected, supply a command; the CLI returns a usage error instead of waiting for input.

## Project layout

~~~text
PushDaLimits.sln
PushDaLimits.Cli/            Console menu, command parser, output, and exit codes
PushDaLimits.Core/           Project registration, configuration model, validation, and use cases
PushDaLimits.Infrastructure/ Atomic JSON configuration, platform paths, Git, and exchange file adapters
PushDaLimits.UnitTests/      xUnit v3 unit and CLI contract tests
PushDaLimits.TestProcess/    Harmless process fixture used by the automated tests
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
- [Configuration contract](docs/CONFIGURATION.md)
- [Agent exchange contract](docs/AGENT_EXCHANGE.md)
- [Contributing guide](CONTRIBUTING.md)

## License

PushDaLimits is released under the [MIT License](LICENSE).
