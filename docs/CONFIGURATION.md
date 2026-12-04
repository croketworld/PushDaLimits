# Local configuration contract

**Schema version:** 1<br>
**Status:** Implemented in Phases 1–4

PushDaLimits stores project registrations in one user-level JSON file. Configuration contains paths and non-secret project preferences only. It never stores GitHub tokens or other credentials.

## File location

The default path is:

- Windows: LocalAppData/PushDaLimits/config.json
- Linux/macOS: XDG_CONFIG_HOME/pushdalimits/config.json when XDG_CONFIG_HOME is set
- Linux/macOS fallback: ~/.config/pushdalimits/config.json

Set PUSHDALIMITS_CONFIG_PATH to select a different configuration file. A relative override is resolved from the current working directory.

## Version 1 shape

A newly initialized file contains:

~~~json
{
  "schemaVersion": 1,
  "projects": []
}
~~~

After registering a project, the document contains an entry like:

~~~json
{
  "schemaVersion": 1,
  "projects": [
    {
      "id": "my-app",
      "name": "My App",
      "repositoryPath": "C:/src/my-app",
      "exchangeDirectory": "C:/agent-exchange/my-app",
      "remoteName": "origin",
      "defaultBranch": null,
      "allowedAgentActions": ["refresh-state", "run-test-profile"],
      "testProfiles": [
        {
          "id": "unit-tests",
          "executable": "dotnet",
          "arguments": ["test", "MyApp.sln", "--configuration", "Release"],
          "workingDirectory": ".",
          "timeoutSeconds": 900,
          "allowedEnvironmentVariables": ["PATH", "DOTNET_ROOT"],
          "maximumOutputCharacters": 65536
        }
      ]
    }
  ]
}
~~~

Property names use camel case. The schema version is required. Unknown properties are rejected so a misspelled field does not silently change behavior.

`allowedAgentActions` is a project-level allowlist. It defaults to an empty list when omitted from an older version 1 file, so existing registrations do not gain new agent capabilities during an update. The implemented actions are `refresh-state` and `run-test-profile`; add each permission explicitly. `testProfiles` defaults to an empty list when omitted, so legacy registrations remain valid without gaining a profile.

Each profile is owned by local project configuration. A project may define up to 100 profiles. Executable and arguments are separate values and are never parsed as a shell command. The working directory must be a relative directory inside the registered repository; parent traversal and reparse points are rejected. Timeouts are limited to 21,600 seconds, output to 1,024–1,048,576 characters per stream, arguments to 256, and allowed environment variables to 64. The child process receives only the configured inherited environment names; captured values are redacted from its output.

## Validation rules

- IDs must be 1–63 characters, start with a lowercase ASCII letter or digit, and contain only lowercase letters, digits, or hyphens.
- Display names cannot be empty.
- Repository and exchange paths must be absolute paths to existing directories.
- A filesystem root cannot be an exchange directory, and the repository root itself cannot be its exchange directory.
- The same repository or exchange path cannot be registered twice. Path comparison follows the host operating system's case rules.
- The exchange directory may be inside the repository if the owner chooses. Generated files there can show up in Git status.
- The configuration must use a supported schema version. The app does not silently upgrade an unknown version.

The application checks that registered paths exist. The optional `remoteName` selects a preferred remote for status output; branch tracking configuration in Git determines upstream comparisons. Project discovery only reports candidates and never adds registrations automatically.

## CLI operations

~~~powershell
dotnet run --project PushDaLimits.Cli -- config init
dotnet run --project PushDaLimits.Cli -- project add --id my-app --name "My App" --repo "C:/src/my-app" --exchange-dir "C:/agent-exchange/my-app" --remote origin
dotnet run --project PushDaLimits.Cli -- project list
dotnet run --project PushDaLimits.Cli -- project list --json
dotnet run --project PushDaLimits.Cli -- project show my-app --json
dotnet run --project PushDaLimits.Cli -- project status my-app --json
dotnet run --project PushDaLimits.Cli -- project sync my-app [--json]
dotnet run --project PushDaLimits.Cli -- project process-requests my-app [--json]
dotnet run --project PushDaLimits.Cli -- project request-status my-app request-id [--json]
dotnet run --project PushDaLimits.Cli -- project profile add my-app --id unit-tests --executable dotnet --working-directory . --timeout-seconds 900 --max-output-chars 65536 --arg test --arg MyApp.sln --arg --configuration --arg Release --env PATH --env DOTNET_ROOT --allow-request
dotnet run --project PushDaLimits.Cli -- project profile list my-app [--json]
dotnet run --project PushDaLimits.Cli -- project profile remove my-app unit-tests [--json]
dotnet run --project PushDaLimits.Cli -- project test my-app unit-tests [--json]
dotnet run --project PushDaLimits.Cli -- project discover --root "C:/src" --max-depth 3 --json
dotnet run --project PushDaLimits.Cli -- project remove my-app
~~~

`project status` is read-only. Ahead/behind counts compare HEAD with the last locally available upstream tracking ref; the command never fetches, so the remote's current freshness is unknown. A missing tracking ref is reported explicitly. `project discover` scans child directories to the requested bounded depth (0–20); depth 0 inspects immediate children of the search root. Discovery never registers a repository. The interactive menu exposes status and discovery as well. Scripted commands do not prompt for stdin. Unregistering a project removes only its JSON entry; it does not delete repository or exchange files.

Profile creation and removal are available as CLI commands. The interactive menu can run an existing profile. `--arg` and `--env` may each be repeated; use one `--arg` per process argument. Add `--allow-request` only when schema v2 agent requests may run that configured profile. A profile run requires a clean working tree and committed HEAD, saves bounded Markdown/JSON output under `outbox/tests/<profile-id>/<head-sha>/<run-id>`, and marks the result stale if the HEAD or working tree changes while the process runs. Exit code 0 means the profile passed against an unchanged SHA; 3 means the run failed, was stale, or could not start; 130 means it was cancelled.

## Persistence behavior

Configuration writes use a temporary file in the same directory and then replace the target file. A process-local gate prevents concurrent mutations through one ProjectRegistry instance. Cross-process locking is reserved for the automation phase.

For supported commands with --json, failures are written to stdout as JSON with error.code and error.message, with an issues array when configuration validation failed. Usage/configuration failures return exit code 2; Git dependency or repository failures return exit code 4; agent-exchange storage/lock failures return exit code 5; unexpected failures return 1. Request-level rejection or execution failure is a receipt inside the process batch result, not a CLI transport failure.

The exchange storage uses a cross-process per-project lock. Exchange report and receipt files use same-directory temporary writes and atomic replacement. See [Agent exchange contract](AGENT_EXCHANGE.md) for the request schema and generated folders. The stable validation issue codes and CLI error categories are defined by Core and exercised by unit tests. Error messages include the field and the action needed to correct common invalid input.
