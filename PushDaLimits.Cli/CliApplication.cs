using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PushDaLimits.Core.AgentExchange;
using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.Git;
using PushDaLimits.Core.Projects;
using PushDaLimits.Core.TestProfiles;
using PushDaLimits.Infrastructure.Configuration;

namespace PushDaLimits.Cli;

internal sealed class CliApplication(
    ProjectRegistry projectRegistry,
    TextReader input,
    TextWriter output,
    TextWriter error,
    GitStatusService? gitStatusService = null,
    IRepositoryDiscovery? repositoryDiscovery = null,
    AgentExchangeService? agentExchangeService = null,
    TestProfileService? testProfileService = null)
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
    private readonly GitStatusService? _gitStatusService = gitStatusService;
    private readonly IRepositoryDiscovery? _repositoryDiscovery = repositoryDiscovery;
    private readonly AgentExchangeService? _agentExchangeService = agentExchangeService;
    private readonly TestProfileService? _testProfileService = testProfileService;

    public async Task<int> RunAsync(
        IList<string> arguments,
        bool inputIsRedirected,
        CancellationToken cancellationToken = default)
    {
        var parseResult = CliCommandParser.Parse(arguments);
        if (!parseResult.IsSuccess)
        {
            var message = parseResult.Error ?? "Invalid command.";
            if (arguments.Any(argument => string.Equals(argument, "--json", StringComparison.OrdinalIgnoreCase)))
            {
                await WriteJsonErrorAsync("usage.invalid", message, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _error.WriteLineAsync(EscapeConsoleText(message), cancellationToken).ConfigureAwait(false);
                await _error.WriteLineAsync(cancellationToken).ConfigureAwait(false);
                await _output.WriteLineAsync(HelpText, cancellationToken).ConfigureAwait(false);
            }

            return 2;
        }

        var command = parseResult.Command!;
        if (command.Kind == CliCommandKind.Help)
        {
            await _output.WriteLineAsync(HelpText, cancellationToken).ConfigureAwait(false);
            return 0;
        }

        if (command.Kind == CliCommandKind.Menu && inputIsRedirected)
        {
            await _error.WriteLineAsync(
                "No command was supplied and standard input is redirected. Run with --help or provide a command.",
                cancellationToken).ConfigureAwait(false);
            return 2;
        }

        try
        {
            return command.Kind == CliCommandKind.Menu
                ? await RunMenuAsync(cancellationToken).ConfigureAwait(false)
                : await ExecuteAsync(command, cancellationToken).ConfigureAwait(false);
        }
        catch (ConfigurationValidationException exception)
        {
            await WriteConfigurationFailureAsync(
                "configuration.invalid",
                "Configuration validation failed.",
                exception.Issues,
                command.Json,
                cancellationToken).ConfigureAwait(false);
            return 2;
        }
        catch (ConfigurationStoreException exception)
        {
            await WriteFailureAsync(
                "configuration.store",
                exception.Message,
                command.Json,
                cancellationToken).ConfigureAwait(false);
            return 2;
        }
        catch (AgentExchangeStorageException exception)
        {
            await WriteFailureAsync(
                "agent_exchange.storage",
                exception.Message,
                command.Json,
                cancellationToken).ConfigureAwait(false);
            return 5;
        }
        catch (TestProfileOperationException exception)
        {
            await WriteFailureAsync(exception.Code, exception.Message, command.Json, cancellationToken).ConfigureAwait(false);
            return exception.Code == "test.profile.not_found" ? 2 : 3;
        }
        catch (ArgumentException exception) when (command.Kind == CliCommandKind.ProjectDiscover)
        {
            await WriteFailureAsync(
                "project.discovery.invalid",
                exception.Message,
                command.Json,
                cancellationToken).ConfigureAwait(false);
            return 2;
        }
        catch (GitOperationException exception)
        {
            await WriteFailureAsync(
                $"git.{ToErrorToken(exception.Kind)}",
                exception.Message,
                command.Json,
                cancellationToken).ConfigureAwait(false);
            return 4;
        }
        catch (OperationCanceledException)
        {
            await WriteFailureAsync(
                "operation.cancelled",
                "Operation cancelled.",
                command.Json,
                CancellationToken.None).ConfigureAwait(false);
            return 130;
        }
    }

    private async Task<int> ExecuteAsync(CliCommand command, CancellationToken cancellationToken)
    {
        switch (command.Kind)
        {
            case CliCommandKind.ConfigurationInitialize:
                await _projectRegistry.InitializeAsync(cancellationToken).ConfigureAwait(false);
                await _output.WriteLineAsync("PushDaLimits configuration is ready.", cancellationToken).ConfigureAwait(false);
                return 0;

            case CliCommandKind.ProjectList:
                return await ListProjectsAsync(command.Json, cancellationToken).ConfigureAwait(false);

            case CliCommandKind.ProjectShow:
                return await ShowProjectAsync(command.Id!, command.Json, cancellationToken).ConfigureAwait(false);

            case CliCommandKind.ProjectAdd:
                return await AddProjectAsync(command, cancellationToken).ConfigureAwait(false);

            case CliCommandKind.ProjectRemove:
                return await RemoveProjectAsync(command.Id!, cancellationToken).ConfigureAwait(false);

            case CliCommandKind.ProjectStatus:
                return await ShowStatusAsync(command.Id!, command.Json, cancellationToken).ConfigureAwait(false);

            case CliCommandKind.ProjectDiscover:
                return await DiscoverRepositoriesAsync(command, cancellationToken).ConfigureAwait(false);

            case CliCommandKind.ProjectSync:
                return await SyncProjectStateAsync(command.Id!, command.Json, cancellationToken).ConfigureAwait(false);

            case CliCommandKind.ProjectProcessRequests:
                return await ProcessAgentRequestsAsync(command.Id!, command.Json, cancellationToken).ConfigureAwait(false);

            case CliCommandKind.ProjectRequestStatus:
                return await ShowRequestStatusAsync(command.Id!, command.RequestId!, command.Json, cancellationToken).ConfigureAwait(false);

            case CliCommandKind.ProjectProfileList:
                return await ListTestProfilesAsync(command.Id!, command.Json, cancellationToken).ConfigureAwait(false);

            case CliCommandKind.ProjectProfileAdd:
                return await AddTestProfileAsync(command, cancellationToken).ConfigureAwait(false);

            case CliCommandKind.ProjectProfileRemove:
                return await RemoveTestProfileAsync(command.Id!, command.ProfileId!, command.Json, cancellationToken).ConfigureAwait(false);

            case CliCommandKind.ProjectTest:
                return await RunTestProfileAsync(command.Id!, command.ProfileId!, command.Json, cancellationToken).ConfigureAwait(false);

            default:
                await _error.WriteLineAsync("This command is not available in scripted mode.", cancellationToken).ConfigureAwait(false);
                return 2;
        }
    }

    private async Task<int> ListProjectsAsync(bool json, CancellationToken cancellationToken)
    {
        var projects = await _projectRegistry.ListAsync(cancellationToken).ConfigureAwait(false);
        if (json)
        {
            await _output.WriteLineAsync(JsonSerializer.Serialize(projects, JsonOptions), cancellationToken).ConfigureAwait(false);
            return 0;
        }

        if (projects.Count == 0)
        {
            await _output.WriteLineAsync("No projects are registered. Use project add to register one.", cancellationToken).ConfigureAwait(false);
            return 0;
        }

        await _output.WriteLineAsync("ID	NAME	REPOSITORY", cancellationToken).ConfigureAwait(false);
        foreach (var project in projects)
        {
            await _output.WriteLineAsync($"{EscapeConsoleText(project.Id)}\t{EscapeConsoleText(project.Name)}\t{EscapeConsoleText(project.RepositoryPath)}", cancellationToken).ConfigureAwait(false);
        }

        return 0;
    }

    private async Task<int> ShowProjectAsync(string id, bool json, CancellationToken cancellationToken)
    {
        var project = await _projectRegistry.FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (project is null)
        {
            if (json)
            {
                await WriteJsonErrorAsync("project.not_found", $"Project '{id}' is not registered.", cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _error.WriteLineAsync($"Project '{EscapeConsoleText(id)}' is not registered.", cancellationToken).ConfigureAwait(false);
            }

            return 2;
        }

        if (json)
        {
            await _output.WriteLineAsync(JsonSerializer.Serialize(project, JsonOptions), cancellationToken).ConfigureAwait(false);
            return 0;
        }

        await _output.WriteLineAsync($"ID: {EscapeConsoleText(project.Id)}", cancellationToken).ConfigureAwait(false);
        await _output.WriteLineAsync($"Name: {EscapeConsoleText(project.Name)}", cancellationToken).ConfigureAwait(false);
        await _output.WriteLineAsync($"Repository: {EscapeConsoleText(project.RepositoryPath)}", cancellationToken).ConfigureAwait(false);
        await _output.WriteLineAsync($"Agent exchange: {EscapeConsoleText(project.ExchangeDirectory)}", cancellationToken).ConfigureAwait(false);
        await _output.WriteLineAsync($"Selected remote: {EscapeConsoleText(project.RemoteName ?? "(automatic)")}", cancellationToken).ConfigureAwait(false);
        var allowedActions = project.AllowedAgentActions is { Count: > 0 } actions
            ? string.Join(", ", actions.Select(EscapeConsoleText))
            : "(none)";
        await _output.WriteLineAsync($"Allowed agent actions: {allowedActions}", cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private async Task<int> AddProjectAsync(CliCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Id)
            || string.IsNullOrWhiteSpace(command.Name)
            || string.IsNullOrWhiteSpace(command.RepositoryPath)
            || string.IsNullOrWhiteSpace(command.ExchangeDirectory))
        {
            await _error.WriteLineAsync("Project ID, name, repository path, and exchange directory are required.", cancellationToken).ConfigureAwait(false);
            return 2;
        }
        var project = new ProjectRegistration(
            command.Id!,
            command.Name!,
            command.RepositoryPath,
            command.ExchangeDirectory)
        {
            RemoteName = command.RemoteName,
            AllowedAgentActions = command.AllowedAgentAction is null ? [] : [command.AllowedAgentAction]
        };
        await _projectRegistry.AddAsync(project, cancellationToken).ConfigureAwait(false);
        await _output.WriteLineAsync($"Registered project '{EscapeConsoleText(project.Id)}'.", cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private async Task<int> RemoveProjectAsync(string id, CancellationToken cancellationToken)
    {
        var removed = await _projectRegistry.RemoveAsync(id, cancellationToken).ConfigureAwait(false);
        if (!removed)
        {
            await _error.WriteLineAsync($"Project '{EscapeConsoleText(id)}' is not registered.", cancellationToken).ConfigureAwait(false);
            return 2;
        }

        await _output.WriteLineAsync($"Unregistered project '{EscapeConsoleText(id)}'. The repository and exchange files were left untouched.", cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private async Task<int> ShowStatusAsync(string id, bool json, CancellationToken cancellationToken)
    {
        var status = await (_gitStatusService
            ?? throw new InvalidOperationException("Git inspection is not configured in the CLI host."))
            .InspectAsync(id, cancellationToken).ConfigureAwait(false);
        if (status is null)
        {
            if (json)
            {
                await WriteJsonErrorAsync("project.not_found", $"Project '{id}' is not registered.", cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _error.WriteLineAsync($"Project '{EscapeConsoleText(id)}' is not registered.", cancellationToken).ConfigureAwait(false);
            }

            return 2;
        }

        var project = status.Project;
        var snapshot = status.Snapshot;
        if (json)
        {
            await _output.WriteLineAsync(JsonSerializer.Serialize(snapshot, JsonOptions), cancellationToken).ConfigureAwait(false);
            return 0;
        }

        await _output.WriteLineAsync($"Project: {EscapeConsoleText(project.Id)} ({EscapeConsoleText(project.Name)})", cancellationToken).ConfigureAwait(false);
        await _output.WriteLineAsync($"Repository: {EscapeConsoleText(snapshot.RepositoryRoot)}", cancellationToken).ConfigureAwait(false);
        await _output.WriteLineAsync($"Branch: {EscapeConsoleText(snapshot.IsDetachedHead ? "(detached HEAD)" : snapshot.Branch ?? "(unknown)")}", cancellationToken).ConfigureAwait(false);
        await _output.WriteLineAsync($"HEAD: {snapshot.HeadSha ?? "(no commits)"}", cancellationToken).ConfigureAwait(false);
        if (!snapshot.IsDirty)
        {
            await _output.WriteLineAsync("Working tree: clean", cancellationToken).ConfigureAwait(false);
        }
        else if (snapshot.TotalChangeCount is int totalChanges)
        {
            await _output.WriteLineAsync(
                $"Working tree: dirty ({totalChanges} changes, staged {FormatCount(snapshot.TotalStagedCount)}, unstaged {FormatCount(snapshot.TotalUnstagedCount)}, untracked {FormatCount(snapshot.TotalUntrackedCount)}, conflicts {FormatCount(snapshot.TotalConflictCount)})", cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await _output.WriteLineAsync($"Working tree: dirty (at least {snapshot.Changes.Count} paths shown; aggregate counts unavailable)", cancellationToken).ConfigureAwait(false);
        }

        await _output.WriteLineAsync($"Remote: {EscapeConsoleText(snapshot.SelectedRemote ?? "(not selected)")}", cancellationToken).ConfigureAwait(false);
        await _output.WriteLineAsync($"Upstream: {EscapeConsoleText(snapshot.Upstream ?? "(none)")} [{snapshot.UpstreamState}]", cancellationToken).ConfigureAwait(false);
        if (snapshot.Ahead.HasValue && snapshot.Behind.HasValue)
        {
            await _output.WriteLineAsync($"Commits: ahead {snapshot.Ahead}, behind {snapshot.Behind}", cancellationToken).ConfigureAwait(false);
        }

        foreach (var change in snapshot.Changes)
        {
            await _output.WriteLineAsync($"  {change.IndexStatus}{change.WorktreeStatus} {EscapeConsoleText(change.Path)}", cancellationToken).ConfigureAwait(false);
        }

        foreach (var warning in snapshot.Warnings)
        {
            await _output.WriteLineAsync($"Warning: {EscapeConsoleText(warning)}", cancellationToken).ConfigureAwait(false);
        }

        return 0;
    }

    private async Task<int> DiscoverRepositoriesAsync(CliCommand command, CancellationToken cancellationToken)
    {
        var discovery = _repositoryDiscovery
            ?? throw new InvalidOperationException("Repository discovery is not configured in the CLI host.");
        var root = Path.GetFullPath(command.RepositoryPath!);
        var result = await discovery.FindRepositoriesAsync(root, command.MaxDepth, cancellationToken).ConfigureAwait(false);
        if (command.Json)
        {
            await _output.WriteLineAsync(JsonSerializer.Serialize(result, JsonOptions), cancellationToken).ConfigureAwait(false);
            return 0;
        }

        if (result.Repositories.Count == 0)
        {
            await _output.WriteLineAsync($"No Git repositories found under '{EscapeConsoleText(root)}'.", cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await _output.WriteLineAsync("PATH\tKIND\tDEPTH", cancellationToken).ConfigureAwait(false);
            foreach (var repository in result.Repositories)
            {
                await _output.WriteLineAsync($"{EscapeConsoleText(repository.Path)}\t{(repository.IsWorktree ? "worktree" : "repository")}\t{repository.Depth}", cancellationToken).ConfigureAwait(false);
            }
        }

        await _output.WriteLineAsync(
            $"Scanned {result.DirectoriesVisited} directories (maximum depth {result.RequestedMaxDepth}); complete: {result.IsComplete}, truncated: {result.IsTruncated}.", cancellationToken).ConfigureAwait(false);
        foreach (var warning in result.Warnings)
        {
            await _output.WriteLineAsync($"Warning: {EscapeConsoleText(warning)}", cancellationToken).ConfigureAwait(false);
        }

        return 0;
    }

    private async Task<int> SyncProjectStateAsync(string projectId, bool json, CancellationToken cancellationToken)
    {
        var exchange = _agentExchangeService
            ?? throw new InvalidOperationException("Agent exchange is not configured in the CLI host.");
        var result = await exchange.SyncStateAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (result is null)
        {
            return await WriteProjectNotFoundAsync(projectId, json, cancellationToken).ConfigureAwait(false);
        }

        if (json)
        {
            await _output.WriteLineAsync(JsonSerializer.Serialize(result.Report, JsonOptions), cancellationToken).ConfigureAwait(false);
            return 0;
        }

        await _output.WriteLineAsync($"State report updated for '{EscapeConsoleText(projectId)}' at HEAD {result.Report.HeadSha ?? "(no commits)"}.", cancellationToken).ConfigureAwait(false);
        await _output.WriteLineAsync($"Markdown: {EscapeConsoleText(result.MarkdownPath)}", cancellationToken).ConfigureAwait(false);
        await _output.WriteLineAsync($"JSON: {EscapeConsoleText(result.JsonPath)}", cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private async Task<int> ProcessAgentRequestsAsync(string projectId, bool json, CancellationToken cancellationToken)
    {
        var exchange = _agentExchangeService
            ?? throw new InvalidOperationException("Agent exchange is not configured in the CLI host.");
        var result = await exchange.ProcessRequestsAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (result is null)
        {
            return await WriteProjectNotFoundAsync(projectId, json, cancellationToken).ConfigureAwait(false);
        }

        if (json)
        {
            await _output.WriteLineAsync(JsonSerializer.Serialize(result, JsonOptions), cancellationToken).ConfigureAwait(false);
            return 0;
        }

        if (result.Items.Count == 0)
        {
            await _output.WriteLineAsync("No pending agent requests.", cancellationToken).ConfigureAwait(false);
        }

        foreach (var item in result.Items)
        {
            var duplicate = item.IsDuplicate ? " (duplicate; original receipt returned)" : string.Empty;
            await _output.WriteLineAsync(
                $"{item.Receipt.Outcome}: {EscapeConsoleText(item.Receipt.RequestId ?? "(unidentified request)")} — {EscapeConsoleText(item.Receipt.Code)}: {EscapeConsoleText(item.Receipt.Message)}{duplicate}",
                cancellationToken).ConfigureAwait(false);
        }

        if (result.MorePending)
        {
            await _output.WriteLineAsync("The per-run request limit was reached; run process-requests again for the remaining items.", cancellationToken).ConfigureAwait(false);
        }

        return 0;
    }

    private async Task<int> ShowRequestStatusAsync(
        string projectId,
        string requestId,
        bool json,
        CancellationToken cancellationToken)
    {
        var exchange = _agentExchangeService
            ?? throw new InvalidOperationException("Agent exchange is not configured in the CLI host.");
        var receipt = await exchange.GetRequestStatusAsync(projectId, requestId, cancellationToken).ConfigureAwait(false);
        if (receipt is null)
        {
            if (json)
            {
                await WriteJsonErrorAsync(
                    "agent_request.not_found",
                    "No receipt was found for this request ID.",
                    cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _error.WriteLineAsync("No receipt was found for this request ID.", cancellationToken).ConfigureAwait(false);
            }

            return 2;
        }

        if (json)
        {
            await _output.WriteLineAsync(JsonSerializer.Serialize(receipt, JsonOptions), cancellationToken).ConfigureAwait(false);
            return 0;
        }

        await _output.WriteLineAsync(
            $"{receipt.Outcome}: {EscapeConsoleText(receipt.RequestId ?? requestId)} — {EscapeConsoleText(receipt.Code)}: {EscapeConsoleText(receipt.Message)}",
            cancellationToken).ConfigureAwait(false);
        await _output.WriteLineAsync($"Operation: {EscapeConsoleText(receipt.OperationId)}", cancellationToken).ConfigureAwait(false);
        if (receipt.StateMarkdownPath is not null)
        {
            await _output.WriteLineAsync($"State report: {EscapeConsoleText(receipt.StateMarkdownPath)}", cancellationToken).ConfigureAwait(false);
        }

        return 0;
    }

    private async Task<int> ListTestProfilesAsync(string projectId, bool json, CancellationToken cancellationToken)
    {
        var project = await _projectRegistry.FindAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (project is null)
        {
            return await WriteProjectNotFoundAsync(projectId, json, cancellationToken).ConfigureAwait(false);
        }

        var profiles = project.TestProfiles ?? [];
        if (json)
        {
            await _output.WriteLineAsync(JsonSerializer.Serialize(profiles, JsonOptions), cancellationToken).ConfigureAwait(false);
            return 0;
        }

        if (profiles.Count == 0)
        {
            await _output.WriteLineAsync("No test profiles are configured.", cancellationToken).ConfigureAwait(false);
            return 0;
        }

        await _output.WriteLineAsync("ID\tEXECUTABLE\tWORKING DIRECTORY\tTIMEOUT (s)", cancellationToken).ConfigureAwait(false);
        foreach (var profile in profiles)
        {
            await _output.WriteLineAsync(
                $"{EscapeConsoleText(profile.Id)}\t{EscapeConsoleText(profile.Executable)}\t{EscapeConsoleText(profile.WorkingDirectory)}\t{profile.TimeoutSeconds}",
                cancellationToken).ConfigureAwait(false);
        }

        return 0;
    }

    private async Task<int> AddTestProfileAsync(CliCommand command, CancellationToken cancellationToken)
    {
        var profile = new TestProfileRegistration(
            command.ProfileId!,
            command.Executable!,
            command.ProfileArguments ?? [],
            command.WorkingDirectory!,
            command.TimeoutSeconds,
            command.AllowedEnvironmentVariables ?? [])
        {
            MaximumOutputCharacters = command.MaximumOutputCharacters
        };
        var saved = await _projectRegistry.UpsertTestProfileAsync(
            command.Id!,
            profile,
            command.AllowAgentRequest,
            cancellationToken).ConfigureAwait(false);
        if (!saved)
        {
            return await WriteProjectNotFoundAsync(command.Id!, command.Json, cancellationToken).ConfigureAwait(false);
        }

        if (command.Json)
        {
            await _output.WriteLineAsync(JsonSerializer.Serialize(profile, JsonOptions), cancellationToken).ConfigureAwait(false);
            return 0;
        }

        var requestPermission = command.AllowAgentRequest ? "Agent requests are enabled." : "Agent requests remain disabled.";
        await _output.WriteLineAsync(
            $"Saved test profile '{EscapeConsoleText(profile.Id)}' for '{EscapeConsoleText(command.Id!)}'. {requestPermission}",
            cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private async Task<int> RemoveTestProfileAsync(
        string projectId,
        string profileId,
        bool json,
        CancellationToken cancellationToken)
    {
        if (await _projectRegistry.RemoveTestProfileAsync(projectId, profileId, cancellationToken).ConfigureAwait(false))
        {
            if (json)
            {
                await _output.WriteLineAsync(JsonSerializer.Serialize(new { projectId, profileId, removed = true }, JsonOptions), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _output.WriteLineAsync($"Removed test profile '{EscapeConsoleText(profileId)}' from '{EscapeConsoleText(projectId)}'.", cancellationToken).ConfigureAwait(false);
            }

            return 0;
        }

        var project = await _projectRegistry.FindAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (project is null)
        {
            return await WriteProjectNotFoundAsync(projectId, json, cancellationToken).ConfigureAwait(false);
        }

        await WriteFailureAsync(
            "test.profile.not_found",
            $"Test profile '{profileId}' is not configured for project '{projectId}'.",
            json,
            cancellationToken).ConfigureAwait(false);
        return 2;
    }

    private async Task<int> RunTestProfileAsync(
        string projectId,
        string profileId,
        bool json,
        CancellationToken cancellationToken)
    {
        var service = _testProfileService
            ?? throw new InvalidOperationException("Test profile execution is not configured in the CLI host.");
        var result = await service.RunAsync(projectId, profileId, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (result is null)
        {
            return await WriteProjectNotFoundAsync(projectId, json, cancellationToken).ConfigureAwait(false);
        }

        var writeToken = result.Outcome == TestProfileOutcome.Cancelled ? CancellationToken.None : cancellationToken;
        if (json)
        {
            await _output.WriteLineAsync(JsonSerializer.Serialize(result, JsonOptions), writeToken).ConfigureAwait(false);
        }
        else
        {
            await _output.WriteLineAsync(
                $"{result.Outcome}: {EscapeConsoleText(result.ProjectId)}/{EscapeConsoleText(result.ProfileId)} on {result.TestedHeadSha}",
                writeToken).ConfigureAwait(false);
            await _output.WriteLineAsync(
                $"Duration: {result.DurationMilliseconds} ms; stale: {result.IsStale}; exit code: {result.ExitCode?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "(none)"}",
                writeToken).ConfigureAwait(false);
            await _output.WriteLineAsync($"Markdown: {EscapeConsoleText(result.MarkdownPath!)}", writeToken).ConfigureAwait(false);
            await _output.WriteLineAsync($"JSON: {EscapeConsoleText(result.JsonPath!)}", writeToken).ConfigureAwait(false);
        }

        return result.Outcome switch
        {
            TestProfileOutcome.Passed when !result.IsStale => 0,
            TestProfileOutcome.Cancelled => 130,
            _ => 3
        };
    }

    private async Task<int> WriteProjectNotFoundAsync(string projectId, bool json, CancellationToken cancellationToken)
    {
        if (json)
        {
            await WriteJsonErrorAsync(
                "project.not_found",
                $"Project '{projectId}' is not registered.",
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await _error.WriteLineAsync($"Project '{EscapeConsoleText(projectId)}' is not registered.", cancellationToken).ConfigureAwait(false);
        }

        return 2;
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
            .AppendLine("7. Refresh agent state report")
            .AppendLine("8. Process agent requests")
            .AppendLine("9. Show request status")
            .AppendLine("10. Run configured test profile")
            .AppendLine("0. Exit")
            .AppendLine("select an option by entering the number and pressing Enter.");

        while (true)
        {
            await _output.WriteAsync(menuHeader.ToString(), cancellationToken).ConfigureAwait(false);

            var selection = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (selection is null || selection == "0")
            {
                return 0;
            }

            switch (selection)
            {
                case "1":
                    await ListProjectsAsync(json: false, cancellationToken).ConfigureAwait(false);
                    break;
                case "2":
                    await AddProjectFromMenuAsync(cancellationToken).ConfigureAwait(false);
                    break;
                case "3":
                    await ShowProjectFromMenuAsync(cancellationToken).ConfigureAwait(false);
                    break;
                case "4":
                    await RemoveProjectFromMenuAsync(cancellationToken).ConfigureAwait(false);
                    break;
                case "5":
                    await ShowProjectStatusFromMenuAsync(cancellationToken).ConfigureAwait(false);
                    break;
                case "6":
                    await DiscoverRepositoriesFromMenuAsync(cancellationToken).ConfigureAwait(false);
                    break;
                case "7":
                    await SyncProjectStateFromMenuAsync(cancellationToken).ConfigureAwait(false);
                    break;
                case "8":
                    await ProcessAgentRequestsFromMenuAsync(cancellationToken).ConfigureAwait(false);
                    break;
                case "9":
                    await ShowRequestStatusFromMenuAsync(cancellationToken).ConfigureAwait(false);
                    break;
                case "10":
                    await RunTestProfileFromMenuAsync(cancellationToken).ConfigureAwait(false);
                    break;
                default:
                    await _error.WriteLineAsync("Choose a menu option from 0 to 10.", cancellationToken).ConfigureAwait(false);
                    break;
            }
        }
    }
    private async Task AddProjectFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ", cancellationToken).ConfigureAwait(false);
        var id = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);

        await _output.WriteAsync("Display name: ", cancellationToken).ConfigureAwait(false);
        var name = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);

        await _output.WriteAsync("Repository directory: ", cancellationToken).ConfigureAwait(false);
        var repositoryPath = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);

        await _output.WriteAsync("Agent exchange directory: ", cancellationToken).ConfigureAwait(false);
        var exchangeDirectory = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        await _output.WriteAsync("Allow agent action (refresh-state, blank for none): ", cancellationToken).ConfigureAwait(false);
        var allowedAgentAction = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(id)
            || string.IsNullOrWhiteSpace(name)
            || string.IsNullOrWhiteSpace(repositoryPath)
            || string.IsNullOrWhiteSpace(exchangeDirectory))
        {
            return;
        }

        string fullRepositoryPath = Path.GetFullPath(repositoryPath);
        string fullExchangePath = Path.GetFullPath(exchangeDirectory);
        var command = new CliCommand(
            CliCommandKind.ProjectAdd,
            id,
            name,
            fullRepositoryPath,
            fullExchangePath,
            AllowedAgentAction: string.IsNullOrWhiteSpace(allowedAgentAction) ? null : allowedAgentAction);
        await AddProjectAsync(command, cancellationToken).ConfigureAwait(false);
    }

    private async Task ShowProjectFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ", cancellationToken).ConfigureAwait(false);
        var id = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        await ShowProjectAsync(id, json: false, cancellationToken).ConfigureAwait(false);
    }

    private async Task RemoveProjectFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ", cancellationToken).ConfigureAwait(false);
        var id = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }
        await RemoveProjectAsync(id, cancellationToken).ConfigureAwait(false);
    }

    private async Task ShowProjectStatusFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ", cancellationToken).ConfigureAwait(false);
        var id = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        await ShowStatusAsync(id, json: false, cancellationToken).ConfigureAwait(false);
    }

    private async Task DiscoverRepositoriesFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Search root: ", cancellationToken).ConfigureAwait(false);
        var root = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(root))
        {
            return;
        }

        await _output.WriteAsync("Maximum depth (0-20, default 3): ", cancellationToken).ConfigureAwait(false);
        var depthValue = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (!TryParseDepth(depthValue, out var depth))
        {
            await _error.WriteLineAsync("Maximum depth must be a whole number between 0 and 20.", cancellationToken).ConfigureAwait(false);
            return;
        }
        await DiscoverRepositoriesAsync(
            new CliCommand(CliCommandKind.ProjectDiscover, RepositoryPath: root, MaxDepth: depth),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task SyncProjectStateFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ", cancellationToken).ConfigureAwait(false);
        var id = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(id))
        {
            await SyncProjectStateAsync(id, json: false, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ProcessAgentRequestsFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ", cancellationToken).ConfigureAwait(false);
        var id = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(id))
        {
            await ProcessAgentRequestsAsync(id, json: false, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ShowRequestStatusFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ", cancellationToken).ConfigureAwait(false);
        var projectId = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        await _output.WriteAsync("Request ID: ", cancellationToken).ConfigureAwait(false);
        var requestId = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(projectId) && !string.IsNullOrWhiteSpace(requestId))
        {
            await ShowRequestStatusAsync(projectId, requestId, json: false, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task RunTestProfileFromMenuAsync(CancellationToken cancellationToken)
    {
        await _output.WriteAsync("Project ID: ", cancellationToken).ConfigureAwait(false);
        var projectId = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(projectId))
        {
            return;
        }

        var project = await _projectRegistry.FindAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (project is null)
        {
            await WriteProjectNotFoundAsync(projectId, json: false, cancellationToken).ConfigureAwait(false);
            return;
        }

        var profiles = project.TestProfiles ?? [];
        if (profiles.Count == 0)
        {
            await _output.WriteLineAsync("No test profiles are configured for this project.", cancellationToken).ConfigureAwait(false);
            return;
        }

        await _output.WriteLineAsync(
            $"Available profiles: {string.Join(", ", profiles.Select(profile => EscapeConsoleText(profile.Id)))}",
            cancellationToken).ConfigureAwait(false);
        await _output.WriteAsync("Profile ID: ", cancellationToken).ConfigureAwait(false);
        var profileId = await _input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(profileId))
        {
            await RunTestProfileAsync(projectId, profileId, json: false, cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool TryParseDepth(string? value, out int depth)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            depth = 3;
            return true;
        }

        return int.TryParse(
                value,
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out depth)
            && depth is >= 0 and <= 20;
    }

    private async Task WriteJsonErrorAsync(
        string code,
        string message,
        IList<ConfigurationIssue>? issues = null,
        CancellationToken cancellationToken = default)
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

        await _output.WriteLineAsync(JsonSerializer.Serialize(payload, JsonOptions), cancellationToken).ConfigureAwait(false);
    }

    private async Task WriteConfigurationFailureAsync(
        string code,
        string message,
        IList<ConfigurationIssue> issues,
        bool json,
        CancellationToken cancellationToken)
    {
        if (json)
        {
            await WriteJsonErrorAsync(code, message, issues, cancellationToken).ConfigureAwait(false);
            return;
        }

        foreach (var issue in issues)
        {
            await _error.WriteLineAsync(
                $"{issue.Code}: {EscapeConsoleText(issue.Message)}",
                cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task WriteFailureAsync(
        string code,
        string message,
        bool json,
        CancellationToken cancellationToken)
    {
        if (json)
        {
            await WriteJsonErrorAsync(code, message, cancellationToken: cancellationToken).ConfigureAwait(false);
            return;
        }

        await _error.WriteLineAsync(EscapeConsoleText(message), cancellationToken).ConfigureAwait(false);
    }

    private const string HelpText = """
        PushDaLimits — local Git/GitHub workflow coordination for AI coding agents

        Usage:
          PushDaLimits [--help]
          PushDaLimits menu
          PushDaLimits config init
          PushDaLimits project add --id <id> --name <name> --repo <path> --exchange-dir <path> [--remote <name>] [--allow-agent-action <action>]
          PushDaLimits project status <id> [--json]
          PushDaLimits project discover --root <path> [--max-depth <0-20>] [--json]
          PushDaLimits project sync <id> [--json]
          PushDaLimits project process-requests <id> [--json]
          PushDaLimits project request-status <id> <request-id> [--json]
          PushDaLimits project profile list <project-id> [--json]
          PushDaLimits project profile add <project-id> --id <profile-id> --executable <path-or-name> --working-directory <relative-path> --timeout-seconds <1-21600> [--max-output-chars <1024-1048576>] [--arg <value>] [--env <name>] [--allow-request] [--json]
          PushDaLimits project profile remove <project-id> <profile-id> [--json]
          PushDaLimits project test <project-id> <profile-id> [--json]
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
                builder.Append(System.Globalization.CultureInfo.InvariantCulture, $"\\u{(int)character:X4}");
            }
            else
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }
}
