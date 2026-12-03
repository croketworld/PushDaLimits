using System.Text.Json;
using System.Text.Json.Serialization;
using PushDaLimits.Core.Configuration;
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

    private readonly ProjectRegistry _projectRegistry;
    private readonly TextReader _input;
    private readonly TextWriter _output;
    private readonly TextWriter _error;
    private readonly CliCommandParser _parser;

    public CliApplication(
        ProjectRegistry projectRegistry,
        TextReader input,
        TextWriter output,
        TextWriter error,
        CliCommandParser? parser = null)
    {
        _projectRegistry = projectRegistry;
        _input = input;
        _output = output;
        _error = error;
        _parser = parser ?? new CliCommandParser();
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
            exchangeDirectory);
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
                    default:
                        await _error.WriteLineAsync("Choose 0, 1, 2, 3, or 4.");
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
          PushDaLimits project add --id <id> --name <name> --repo <path> --exchange-dir <path>
          PushDaLimits project list [--json]
          PushDaLimits project show <id> [--json]
          PushDaLimits project remove <id>

        Project registration stores paths only. It does not modify repository or exchange files.
        Git and GitHub operations will be added in later roadmap phases.
        """;
}
