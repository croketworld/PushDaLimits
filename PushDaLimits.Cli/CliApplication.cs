using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.Git;
using PushDaLimits.Core.Projects;
using PushDaLimits.Infrastructure.Configuration;

namespace PushDaLimits.Cli;

public sealed class CliApplication(
    ProjectRegistry projectRegistry,
    TextReader input,
    TextWriter output,
    TextWriter error,
    CliCommandParser? parser = null,
    GitStatusService? gitStatusService = null,
    IRepositoryDiscovery? repositoryDiscovery = null)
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

    private readonly ProjectRegistry _projectRegistry = projectRegistry;
    private readonly TextReader _input = input;
    private readonly TextWriter _output = output;
    private readonly TextWriter _error = error;
    private readonly CliCommandParser _parser = parser ?? new CliCommandParser();
    private readonly GitStatusService? _gitStatusService = gitStatusService;
    private readonly IRepositoryDiscovery? _repositoryDiscovery = repositoryDiscovery;

    public async Task<int> RunAsync(
        IReadOnlyList<string> arguments,
        bool inputIsRedirected,
        CancellationToken cancellationToken = default)
    {
        var parseResult = _parser.Parse(arguments);
        if (!parseResult.IsSuccess)
        {
            await _error.WriteLineAsync(parseResult.Error, cancellationToken);
            await _error.WriteLineAsync(cancellationToken);
            await _output.WriteLineAsync(HelpText, cancellationToken);
            return 2;
        }

        var command = parseResult.Command!;
        int returnResponse = 0;
        ConfigurationResult? configurationResult = null;
        switch (command.Kind)
        {
            case CliCommandKind.ConfigurationInitialize:
            case CliCommandKind.ProjectAdd:
            case CliCommandKind.ProjectDiscover:
            case CliCommandKind.ProjectList:
            case CliCommandKind.ProjectRemove:
            case CliCommandKind.ProjectShow:
            case CliCommandKind.ProjectStatus:
                break;
            case CliCommandKind.Help:
                await _output.WriteLineAsync(HelpText, cancellationToken);
                returnResponse = 0;
                break;
            case CliCommandKind.Menu:
                try
                {
                    await _error.WriteLineAsync("No command was supplied and standard input is redirected. Run with --help or provide a command.", cancellationToken);
                    returnResponse = await RunMenuAsync(cancellationToken);
                }

                catch (ConfigurationStoreException ex)
                {
                    configurationResult = new ConfigurationResult("configuration.store", "Configuration store error.", ex);
                    returnResponse = 2;
                }
                catch (ConfigurationValidationException ex)
                {
                    configurationResult = new ConfigurationResult("configuration.invalid", "Configuration validation failed.", ex);
                    returnResponse = 1;
                }
                catch (ArgumentException ex) when (command.Kind == CliCommandKind.ProjectDiscover)
                {
                    configurationResult = new ConfigurationResult("project.discovery.invalid", "Project discovery failed.", ex);
                    returnResponse = 2;
                }
                catch (GitOperationException ex)
                {
                    configurationResult = new ConfigurationResult($"git.{ToErrorToken(ex.Kind)}", "Git operation failed.", ex);
                    returnResponse = 4;
                }
                catch (OperationCanceledException ex)
                {
                    configurationResult = new ConfigurationResult("operation.cancelled", "Operation cancelled.", ex);
                    returnResponse = 130;
                }
                catch (Exception ex)
                {
                    configurationResult = new ConfigurationResult("application.error", "An unexpected error occurred.", ex);
                    returnResponse = 1;
                }
                    
                break;
            default:
                try
                {
                    await _error.WriteLineAsync($"Unknown command kind: {command.Kind}", cancellationToken);
                    returnResponse = 2;
                }
                catch (Exception ex)
                {
                    configurationResult = new ConfigurationResult("configuration.invalid", "Configuration validation failed.", ex);
                    returnResponse = 1;
                }
                break;
        }
        if(configurationResult != null && !configurationResult.IsValid)
        {
            if (command.Json)
            {
                await WriteJsonErrorAsync(configurationResult);
            }
            else
            {
                await WriteIssuesAsync(configurationResult.Issues);
            }
        }
        return returnResponse;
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
        if(string.IsNullOrWhiteSpace(command.Id)
            || string.IsNullOrWhiteSpace(command.Name)
            || string.IsNullOrWhiteSpace(command.RepositoryPath)
            || string.IsNullOrWhiteSpace(command.ExchangeDirectory))
        {
            await _error.WriteLineAsync("Project ID, name, repository path, and exchange directory are required.");
            return 2;
        }
        var project = new ProjectRegistration(
            command.Id!,
            command.Name!,
            command.RepositoryPath,
            command.ExchangeDirectory)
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

        await _output.WriteLineAsync($"Project: {EscapeConsoleText(project.Id)} ({EscapeConsoleText(project.Name)})");
        await _output.WriteLineAsync($"Repository: {EscapeConsoleText(snapshot.RepositoryRoot)}");
        await _output.WriteLineAsync($"Branch: {EscapeConsoleText(snapshot.IsDetachedHead ? "(detached HEAD)" : snapshot.Branch ?? "(unknown)")}");
        await _output.WriteLineAsync($"HEAD: {snapshot.HeadSha ?? "(no commits)"}");
        if (!snapshot.IsDirty)
        {
            await _output.WriteLineAsync("Working tree: clean");
        }
        else if (snapshot.TotalChangeCount is int totalChanges)
        {
            await _output.WriteLineAsync(
                $"Working tree: dirty ({totalChanges} changes, staged {FormatCount(snapshot.TotalStagedCount)}, unstaged {FormatCount(snapshot.TotalUnstagedCount)}, untracked {FormatCount(snapshot.TotalUntrackedCount)}, conflicts {FormatCount(snapshot.TotalConflictCount)})");
        }
        else
        {
            await _output.WriteLineAsync($"Working tree: dirty (at least {snapshot.Changes.Count} paths shown; aggregate counts unavailable)");
        }

        await _output.WriteLineAsync($"Remote: {EscapeConsoleText(snapshot.SelectedRemote ?? "(not selected)")}");
        await _output.WriteLineAsync($"Upstream: {EscapeConsoleText(snapshot.Upstream ?? "(none)")} [{snapshot.UpstreamState}]");
        if (snapshot.Ahead.HasValue && snapshot.Behind.HasValue)
        {
            await _output.WriteLineAsync($"Commits: ahead {snapshot.Ahead}, behind {snapshot.Behind}");
        }

        foreach (var change in snapshot.Changes)
        {
            await _output.WriteLineAsync($"  {change.IndexStatus}{change.WorktreeStatus} {EscapeConsoleText(change.Path)}");
        }

        foreach (var warning in snapshot.Warnings)
        {
            await _output.WriteLineAsync($"Warning: {EscapeConsoleText(warning)}");
        }

        return 0;
    }

    private async Task<int> DiscoverRepositoriesAsync(CliCommand command, CancellationToken cancellationToken)
    {
        var discovery = _repositoryDiscovery
            ?? throw new InvalidOperationException("Repository discovery is not configured in the CLI host.");
        var root = Path.GetFullPath(command.RepositoryPath!);
        var result = await discovery.FindRepositoriesAsync(root, command.MaxDepth, cancellationToken);
        if (command.Json)
        {
            await _output.WriteLineAsync(JsonSerializer.Serialize(result, JsonOptions));
            return 0;
        }

        if (result.Repositories.Count == 0)
        {
            await _output.WriteLineAsync($"No Git repositories found under '{EscapeConsoleText(root)}'.");
        }
        else
        {
            await _output.WriteLineAsync("PATH\tKIND\tDEPTH");
            foreach (var repository in result.Repositories)
            {
                await _output.WriteLineAsync($"{EscapeConsoleText(repository.Path)}\t{(repository.IsWorktree ? "worktree" : "repository")}\t{repository.Depth}");
            }
        }

        await _output.WriteLineAsync(
            $"Scanned {result.DirectoriesVisited} directories (maximum depth {result.RequestedMaxDepth}); complete: {result.IsComplete}, truncated: {result.IsTruncated}.");
        foreach (var warning in result.Warnings)
        {
            await _output.WriteLineAsync($"Warning: {EscapeConsoleText(warning)}");
        }

        return 0;
    }
    private async Task<int> RunMenuAsync(CancellationToken cancellationToken)
    {
        StringBuilder menuHeader = new();
        menuHeader.AppendLine();
        menuHeader.AppendLine("PushDaLimits — local Git/GitHub workflow coordination for AI coding agents");
        menuHeader
            .AppendLine("1. List projects")
            .AppendLine("2. Add project")
            .AppendLine("3. Show project")
            .AppendLine("4. Remove project")
            .AppendLine("5. Show Git status")
            .AppendLine("6. Discover repositories")
            .AppendLine("0. Exit")
            .AppendLine("select an option by entering the number and pressing Enter.");

        while (true)
        {
            await _output.WriteAsync(menuHeader.ToString(), cancellationToken);

            var selection = await _input.ReadLineAsync(cancellationToken);
            if (selection is null || selection == "0")
            {
                return 0;
            }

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
    }
    static bool IsnullOrEmpty(string? value) => string.IsNullOrWhiteSpace(value);
    private async Task AddProjectFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ", cancellationToken);
        var id = await _input.ReadLineAsync(cancellationToken);     
        
        await _output.WriteAsync("Display name: ", cancellationToken);
        var name = await _input.ReadLineAsync(cancellationToken);

        await _output.WriteAsync("Repository directory: ", cancellationToken);
        var repositoryPath = await _input.ReadLineAsync(cancellationToken);

        await _output.WriteAsync("Agent exchange directory: ", cancellationToken);
        var exchangeDirectory = await _input.ReadLineAsync(cancellationToken);
        bool nullOrWhitespace = IsnullOrEmpty(id) || IsnullOrEmpty(name) || IsnullOrEmpty(repositoryPath) || IsnullOrEmpty(exchangeDirectory);

        if (nullOrWhitespace)
        {
            return;
        }
#pragma warning disable CS8604 // Posible argumento de referencia nulo anulada advertencia porque se está comprobando IsnullOrEmpty antes de usar las variables
        string fullRepositoryPath = Path.GetFullPath(repositoryPath);
        string fullExchangePath = Path.GetFullPath(exchangeDirectory);
#pragma warning restore CS8604 // Posible argumento de referencia nulo
        var command = new CliCommand(
            CliCommandKind.ProjectAdd,
            id,
            name,
            fullRepositoryPath,
            fullExchangePath);
        await AddProjectAsync(command, cancellationToken);
    }

    private async Task ShowProjectFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ", cancellationToken);
        var id = await _input.ReadLineAsync(cancellationToken);
        if (IsnullOrEmpty(id))
        {
            return;
        }

#pragma warning disable CS8604 // Posible argumento de referencia nulo porque se está comprobando IsnullOrEmpty antes de usar la variable
        await ShowProjectAsync(id, json: false, cancellationToken);
#pragma warning restore CS8604 // Posible argumento de referencia nulo
    }

    private async Task RemoveProjectFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ", cancellationToken);
        var id = await _input.ReadLineAsync(cancellationToken);
        if (IsnullOrEmpty(id))
        {
            return;
        }
#pragma warning disable CS8604 // Posible argumento de referencia nulo porque se está comprobando IsnullOrEmpty antes de usar la variable
        await RemoveProjectAsync(id, cancellationToken);
#pragma warning restore CS8604 // Posible argumento de referencia nulo
    }

    private async Task ShowProjectStatusFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ", cancellationToken);
        var id = await _input.ReadLineAsync(cancellationToken);
        if (IsnullOrEmpty(id))
        {
            return;
        }

#pragma warning disable CS8604 // Posible argumento de referencia nulo porque se está comprobando IsnullOrEmpty antes de usar la variable
        await ShowStatusAsync(id, json: false, cancellationToken);
#pragma warning restore CS8604 // Posible argumento de referencia nulo
    }

    private async Task DiscoverRepositoriesFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Search root: ", cancellationToken);
        var root = await _input.ReadLineAsync(cancellationToken);
        if (IsnullOrEmpty(root))
        {
            return;
        }

        await _output.WriteAsync("Maximum depth (0-20, default 3): ", cancellationToken );
        var depthValue = await _input.ReadLineAsync(cancellationToken);
        var depth = 3;
        bool noOk = !IsnullOrEmpty(depthValue) || IsnullOrEmpty(root) || !int.TryParse(depthValue, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out depth) || depth is < 0 or > 20;
        if (noOk) { 
            await _error.WriteLineAsync("Maximum depth must be a whole number between 0 and 20.", cancellationToken);
            return;
        }
        await DiscoverRepositoriesAsync(
            new CliCommand(CliCommandKind.ProjectDiscover, RepositoryPath: root, MaxDepth: depth),
            cancellationToken);
    }

    private async Task WriteJsonErrorAsync(IConfigurationResult configurationResult)
    {
        ArgumentNullException.ThrowIfNull(configurationResult);
        var payload = new
        {
            error = new
            {
                issues = configurationResult.Issues?.Select(issue => new { code = issue.Code, message = issue.Message })
            }
        };

        await _output.WriteLineAsync(JsonSerializer.Serialize(payload, JsonOptions));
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
    private async Task WriteIssuesAsync(IList<ConfigurationIssue> issues)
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

    private static string FormatCount(int? count) => count?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unknown";

    private static string EscapeConsoleText(string value)
    {
        var builder = new System.Text.StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (character == '\r')
            {
                builder.Append("\\r");
            }
            else if (character == '\n')
            {
                builder.Append("\\n");
            }
            else if (character == '\t')
            {
                builder.Append("\\t");
            }
            else if (char.IsControl(character))
            {
                builder.Append($"\\u{(int)character:X4}");
            }
            else
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }
}
