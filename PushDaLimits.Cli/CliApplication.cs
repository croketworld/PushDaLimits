using System.Text.Json;
using System.Text.Json.Serialization;
using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.Git;
using PushDaLimits.Core.Projects;
using PushDaLimits.Infrastructure.Configuration;

namespace PushDaLimits.Cli;

public sealed class CliApplication
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    static CliApplication()
    {
        JsonOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    }

    private readonly ProjectRegistry _projectRegistry;
    private readonly TextReader _input;
    private readonly TextWriter _output;
    private readonly TextWriter _error;
    private readonly CliCommandParser _parser;
    private readonly GitStatusService? _gitStatusService;
    private readonly IRepositoryDiscovery? _repositoryDiscovery;

    public CliApplication(
        ProjectRegistry projectRegistry,
        TextReader input,
        TextWriter output,
        TextWriter error,
        CliCommandParser? parser = null,
        GitStatusService? gitStatusService = null,
        IRepositoryDiscovery? repositoryDiscovery = null)
    {
        _projectRegistry = projectRegistry;
        _input = input;
        _output = output;
        _error = error;
        _parser = parser ?? new CliCommandParser();
        _gitStatusService = gitStatusService;
        _repositoryDiscovery = repositoryDiscovery;
    }

    public async Task<int> RunAsync(
        IReadOnlyList<string> arguments,
        bool inputIsRedirected,
        CancellationToken cancellationToken = default)
    {
        var parseResult = _parser.Parse(arguments);
        if (!parseResult.IsSuccess)
        {
            await _error.WriteLineAsync(parseResult.Error);
            await _error.WriteLineAsync();
            await _output.WriteLineAsync(HelpText);
            return 2;
        }

        var command = parseResult.Command!;
        if (command.Kind == CliCommandKind.Help)
        {
            await _output.WriteLineAsync(HelpText);
            return 0;
        }

        if (command.Kind == CliCommandKind.Menu && inputIsRedirected)
        {
            await _error.WriteLineAsync("No command was supplied and standard input is redirected. Run with --help or provide a command.");
            return 2;
        }

        try
        {
            if (command.Kind == CliCommandKind.Menu)
            {
                return await RunMenuAsync(cancellationToken);
            }

            return await ExecuteAsync(command, cancellationToken);
        }
        catch (ConfigurationValidationException exception)
        {
            if (command.Json)
            {
                await WriteJsonErrorAsync("configuration.invalid", "Configuration validation failed.", exception.Issues);
            }
            else
            {
                await WriteIssuesAsync(exception.Issues);
            }

            return 2;
        }
        catch (ConfigurationStoreException exception)
        {
            if (command.Json)
            {
                await WriteJsonErrorAsync("configuration.store", exception.Message);
            }
            else
            {
                await _error.WriteLineAsync(exception.Message);
            }

            return 2;
        }
        catch (GitOperationException exception)
        {
            if (command.Json)
            {
                await WriteJsonErrorAsync($"git.{ToErrorToken(exception.Kind)}", exception.Message);
            }
            else
            {
                await _error.WriteLineAsync(exception.Message);
            }

            return 4;
        }
        catch (ArgumentException exception) when (command.Kind == CliCommandKind.ProjectDiscover)
        {
            if (command.Json)
            {
                await WriteJsonErrorAsync("project.discovery.invalid", exception.Message);
            }
            else
            {
                await _error.WriteLineAsync(exception.Message);
            }

            return 2;
        }
        catch (OperationCanceledException)
        {
            if (command.Json)
            {
                await WriteJsonErrorAsync("operation.cancelled", "Operation cancelled.");
            }
            else
            {
                await _error.WriteLineAsync("Operation cancelled.");
            }

            return 130;
        }
        catch (Exception exception)
        {
            if (command.Json)
            {
                await WriteJsonErrorAsync("application.error", exception.Message);
            }
            else
            {
                await _error.WriteLineAsync($"Unexpected error: {exception.Message}");
            }

            return 1;
        }
    }

    private async Task<int> ExecuteAsync(CliCommand command, CancellationToken cancellationToken)
    {
        switch (command.Kind)
        {
            case CliCommandKind.ConfigurationInitialize:
                await _projectRegistry.InitializeAsync(cancellationToken);
                await _output.WriteLineAsync("PushDaLimits configuration is ready.");
                return 0;

            case CliCommandKind.ProjectList:
                return await ListProjectsAsync(command.Json, cancellationToken);

            case CliCommandKind.ProjectShow:
                return await ShowProjectAsync(command.Id!, command.Json, cancellationToken);

            case CliCommandKind.ProjectAdd:
                return await AddProjectAsync(command, cancellationToken);

            case CliCommandKind.ProjectRemove:
                return await RemoveProjectAsync(command.Id!, cancellationToken);

            case CliCommandKind.ProjectStatus:
                return await ShowStatusAsync(command.Id!, command.Json, cancellationToken);

            case CliCommandKind.ProjectDiscover:
                return await DiscoverRepositoriesAsync(command, cancellationToken);

            default:
                await _error.WriteLineAsync("This command is not available in scripted mode.");
                return 2;
        }
    }

    private async Task<int> ListProjectsAsync(bool json, CancellationToken cancellationToken)
    {
        var projects = await _projectRegistry.ListAsync(cancellationToken);
        if (json)
        {
            await _output.WriteLineAsync(JsonSerializer.Serialize(projects, JsonOptions));
            return 0;
        }

        if (projects.Count == 0)
        {
            await _output.WriteLineAsync("No projects are registered. Use project add to register one.");
            return 0;
        }

        await _output.WriteLineAsync("ID	NAME	REPOSITORY");
        foreach (var project in projects)
        {
            await _output.WriteLineAsync($"{project.Id}	{project.Name}	{project.RepositoryPath}");
        }

        return 0;
    }

    private async Task<int> ShowProjectAsync(string id, bool json, CancellationToken cancellationToken)
    {
        var project = await _projectRegistry.FindAsync(id, cancellationToken);
        if (project is null)
        {
            if (json)
            {
                await WriteJsonErrorAsync("project.not_found", $"Project '{id}' is not registered.");
            }
            else
            {
                await _error.WriteLineAsync($"Project '{id}' is not registered.");
            }

            return 2;
        }

        if (json)
        {
            await _output.WriteLineAsync(JsonSerializer.Serialize(project, JsonOptions));
            return 0;
        }

        await _output.WriteLineAsync($"ID: {project.Id}");
        await _output.WriteLineAsync($"Name: {project.Name}");
        await _output.WriteLineAsync($"Repository: {project.RepositoryPath}");
        await _output.WriteLineAsync($"Agent exchange: {project.ExchangeDirectory}");
        await _output.WriteLineAsync($"Selected remote: {project.RemoteName ?? "(automatic)"}");
        return 0;
    }

    private async Task<int> AddProjectAsync(CliCommand command, CancellationToken cancellationToken)
    {
        string repositoryPath;
        string exchangeDirectory;
        try
        {
            repositoryPath = Path.GetFullPath(command.RepositoryPath!);
            exchangeDirectory = Path.GetFullPath(command.ExchangeDirectory!);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            await _error.WriteLineAsync($"Invalid project path: {exception.Message}");
            return 2;
        }

        var project = new ProjectRegistration(
            command.Id!,
            command.Name!,
            repositoryPath,
            exchangeDirectory)
        {
            RemoteName = command.RemoteName
        };
        await _projectRegistry.AddAsync(project, cancellationToken);
        await _output.WriteLineAsync($"Registered project '{project.Id}'.");
        return 0;
    }

    private async Task<int> RemoveProjectAsync(string id, CancellationToken cancellationToken)
    {
        var removed = await _projectRegistry.RemoveAsync(id, cancellationToken);
        if (!removed)
        {
            await _error.WriteLineAsync($"Project '{id}' is not registered.");
            return 2;
        }

        await _output.WriteLineAsync($"Unregistered project '{id}'. The repository and exchange files were left untouched.");
        return 0;
    }

    private async Task<int> ShowStatusAsync(string id, bool json, CancellationToken cancellationToken)
    {
        var status = await (_gitStatusService
            ?? throw new InvalidOperationException("Git inspection is not configured in the CLI host."))
            .InspectAsync(id, cancellationToken);
        if (status is null)
        {
            if (json)
            {
                await WriteJsonErrorAsync("project.not_found", $"Project '{id}' is not registered.");
            }
            else
            {
                await _error.WriteLineAsync($"Project '{id}' is not registered.");
            }

            return 2;
        }

        var project = status.Project;
        var snapshot = status.Snapshot;
        if (json)
        {
            await _output.WriteLineAsync(JsonSerializer.Serialize(snapshot, JsonOptions));
            return 0;
        }

        await _output.WriteLineAsync($"Project: {project.Id} ({project.Name})");
        await _output.WriteLineAsync($"Repository: {snapshot.RepositoryRoot}");
        await _output.WriteLineAsync($"Branch: {(snapshot.IsDetachedHead ? "(detached HEAD)" : snapshot.Branch)}");
        await _output.WriteLineAsync($"HEAD: {snapshot.HeadSha ?? "(no commits)"}");
        await _output.WriteLineAsync(snapshot.IsDirty
            ? $"Working tree: dirty (staged {snapshot.StagedCount}, unstaged {snapshot.UnstagedCount}, untracked {snapshot.UntrackedCount}, conflicts {snapshot.ConflictCount})"
            : "Working tree: clean");
        await _output.WriteLineAsync($"Remote: {snapshot.SelectedRemote ?? "(not selected)"}");
        await _output.WriteLineAsync($"Upstream: {snapshot.Upstream ?? "(none)"} [{snapshot.UpstreamState}]");
        if (snapshot.Ahead.HasValue && snapshot.Behind.HasValue)
        {
            await _output.WriteLineAsync($"Commits: ahead {snapshot.Ahead}, behind {snapshot.Behind}");
        }

        foreach (var change in snapshot.Changes)
        {
            await _output.WriteLineAsync($"  {change.IndexStatus}{change.WorktreeStatus} {change.Path}");
        }

        foreach (var warning in snapshot.Warnings)
        {
            await _output.WriteLineAsync($"Warning: {warning}");
        }

        return 0;
    }

    private async Task<int> DiscoverRepositoriesAsync(CliCommand command, CancellationToken cancellationToken)
    {
        var discovery = _repositoryDiscovery
            ?? throw new InvalidOperationException("Repository discovery is not configured in the CLI host.");
        var root = Path.GetFullPath(command.RepositoryPath!);
        var repositories = await discovery.FindRepositoriesAsync(root, command.MaxDepth, cancellationToken);
        if (command.Json)
        {
            await _output.WriteLineAsync(JsonSerializer.Serialize(repositories, JsonOptions));
            return 0;
        }

        if (repositories.Count == 0)
        {
            await _output.WriteLineAsync($"No Git repositories found under '{root}' (maximum depth {command.MaxDepth}).");
            return 0;
        }

        await _output.WriteLineAsync("PATH\tKIND\tDEPTH");
        foreach (var repository in repositories)
        {
            await _output.WriteLineAsync($"{repository.Path}\t{(repository.IsWorktree ? "worktree" : "repository")}\t{repository.Depth}");
        }

        return 0;
    }
    private async Task<int> RunMenuAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            await _output.WriteLineAsync();
            await _output.WriteLineAsync("PushDaLimits");
            await _output.WriteLineAsync("1. List projects");
            await _output.WriteLineAsync("2. Add project");
            await _output.WriteLineAsync("3. Show project");
            await _output.WriteLineAsync("4. Remove project");
            await _output.WriteLineAsync("5. Show Git status");
            await _output.WriteLineAsync("6. Discover repositories");
            await _output.WriteLineAsync("0. Exit");
            await _output.WriteAsync("Select an option: ");

            var selection = await _input.ReadLineAsync(cancellationToken);
            if (selection is null || selection == "0")
            {
                return 0;
            }

            try
            {
                switch (selection)
                {
                    case "1":
                        await ListProjectsAsync(json: false, cancellationToken);
                        break;
                    case "2":
                        await AddProjectFromMenuAsync(cancellationToken);
                        break;
                    case "3":
                        await ShowProjectFromMenuAsync(cancellationToken);
                        break;
                    case "4":
                        await RemoveProjectFromMenuAsync(cancellationToken);
                        break;
                    case "5":
                        await ShowProjectStatusFromMenuAsync(cancellationToken);
                        break;
                    case "6":
                        await DiscoverRepositoriesFromMenuAsync(cancellationToken);
                        break;
                    default:
                        await _error.WriteLineAsync("Choose a menu option from 0 to 6.");
                        break;
                }
            }
            catch (ConfigurationValidationException exception)
            {
                await WriteIssuesAsync(exception.Issues);
            }
            catch (ConfigurationStoreException exception)
            {
                await _error.WriteLineAsync(exception.Message);
            }
            catch (GitOperationException exception)
            {
                await _error.WriteLineAsync(exception.Message);
            }
            catch (ArgumentException exception)
            {
                await _error.WriteLineAsync(exception.Message);
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
            {
                await _error.WriteLineAsync($"Invalid input: {exception.Message}");
            }
        }
    }

    private async Task AddProjectFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ");
        var id = await _input.ReadLineAsync(cancellationToken);
        await _output.WriteAsync("Display name: ");
        var name = await _input.ReadLineAsync(cancellationToken);
        await _output.WriteAsync("Repository directory: ");
        var repositoryPath = await _input.ReadLineAsync(cancellationToken);
        await _output.WriteAsync("Agent exchange directory: ");
        var exchangeDirectory = await _input.ReadLineAsync(cancellationToken);

        if (id is null || name is null || repositoryPath is null || exchangeDirectory is null)
        {
            return;
        }

        var command = new CliCommand(
            CliCommandKind.ProjectAdd,
            id,
            name,
            Path.GetFullPath(repositoryPath),
            Path.GetFullPath(exchangeDirectory));
        await AddProjectAsync(command, cancellationToken);
    }

    private async Task ShowProjectFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ");
        var id = await _input.ReadLineAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        await ShowProjectAsync(id, json: false, cancellationToken);
    }

    private async Task RemoveProjectFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ");
        var id = await _input.ReadLineAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        await RemoveProjectAsync(id, cancellationToken);
    }

    private async Task ShowProjectStatusFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ");
        var id = await _input.ReadLineAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        await ShowStatusAsync(id, json: false, cancellationToken);
    }

    private async Task DiscoverRepositoriesFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Search root: ");
        var root = await _input.ReadLineAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(root))
        {
            return;
        }

        await _output.WriteAsync("Maximum depth (0-20, default 3): ");
        var depthValue = await _input.ReadLineAsync(cancellationToken);
        var depth = 3;
        if (!string.IsNullOrWhiteSpace(depthValue)
            && !int.TryParse(depthValue, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out depth))
        {
            await _error.WriteLineAsync("Maximum depth must be a whole number between 0 and 20.");
            return;
        }

        if (depth is < 0 or > 20)
        {
            await _error.WriteLineAsync("Maximum depth must be a whole number between 0 and 20.");
            return;
        }

        await DiscoverRepositoriesAsync(
            new CliCommand(CliCommandKind.ProjectDiscover, RepositoryPath: root, MaxDepth: depth),
            cancellationToken);
    }

    private async Task WriteJsonErrorAsync(
        string code,
        string message,
        IReadOnlyList<ConfigurationIssue>? issues = null)
    {
        var payload = new
        {
            error = new
            {
                code,
                message,
                issues = issues?.Select(issue => new { code = issue.Code, message = issue.Message })
            }
        };

        await _output.WriteLineAsync(JsonSerializer.Serialize(payload, JsonOptions));
    }
    private async Task WriteIssuesAsync(IReadOnlyList<ConfigurationIssue> issues)
    {
        foreach (var issue in issues)
        {
            await _error.WriteLineAsync($"{issue.Code}: {issue.Message}");
        }
    }

    private const string HelpText = """
        PushDaLimits — local Git/GitHub workflow coordination for AI coding agents

        Usage:
          PushDaLimits [--help]
          PushDaLimits menu
          PushDaLimits config init
          PushDaLimits project add --id <id> --name <name> --repo <path> --exchange-dir <path> [--remote <name>]
          PushDaLimits project status <id> [--json]
          PushDaLimits project discover --root <path> [--max-depth <0-20>] [--json]
          PushDaLimits project list [--json]
          PushDaLimits project show <id> [--json]
          PushDaLimits project remove <id>

        Git status is read-only and compares with local tracking refs without fetching.
        Project discovery is bounded and never registers repositories automatically.
        """;

    private static string ToErrorToken(GitFailureKind kind)
    {
        return kind switch
        {
            GitFailureKind.GitNotInstalled => "not_installed",
            GitFailureKind.RepositoryMissing => "repository_missing",
            GitFailureKind.NotRepository => "not_repository",
            GitFailureKind.CommandFailed => "command_failed",
            GitFailureKind.Timeout => "timeout",
            _ => "failure"
        };
    }
}
