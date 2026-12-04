using PushDaLimits.Core.AgentExchange;
using PushDaLimits.Core.Git;
using PushDaLimits.Core.Projects;

namespace PushDaLimits.Core.TestProfiles;

public sealed class TestProfileService(
    ProjectRegistry projectRegistry,
    GitStatusService gitStatusService,
    ITestProfileRunner runner,
    ITestRunStore runStore,
    IAgentExchangeStore exchangeStore)
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    private readonly ProjectRegistry _projectRegistry = projectRegistry ?? throw new ArgumentNullException(nameof(projectRegistry));
    private readonly GitStatusService _gitStatusService = gitStatusService ?? throw new ArgumentNullException(nameof(gitStatusService));
    private readonly ITestProfileRunner _runner = runner ?? throw new ArgumentNullException(nameof(runner));
    private readonly ITestRunStore _runStore = runStore ?? throw new ArgumentNullException(nameof(runStore));
    private readonly IAgentExchangeStore _exchangeStore = exchangeStore ?? throw new ArgumentNullException(nameof(exchangeStore));

    public async Task<TestRunRecord?> RunAsync(
        string projectId,
        string profileId,
        string? expectedBranch = null,
        string? expectedHeadSha = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectId);
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        var project = await _projectRegistry.FindAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (project is null)
        {
            return null;
        }

        using var projectLock = _exchangeStore.AcquireProjectLock(project.ExchangeDirectory, cancellationToken);
        return await RunCoreAsync(project, profileId, expectedBranch, expectedHeadSha, Guid.NewGuid().ToString("N"), cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task<TestRunRecord> RunForRequestAsync(
        PushDaLimits.Core.Configuration.ProjectRegistration project,
        string profileId,
        string expectedBranch,
        string expectedHeadSha,
        string operationId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        return await RunCoreAsync(project, profileId, expectedBranch, expectedHeadSha, operationId, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<TestRunRecord> RunCoreAsync(
        PushDaLimits.Core.Configuration.ProjectRegistration project,
        string profileId,
        string? expectedBranch,
        string? expectedHeadSha,
        string runId,
        CancellationToken cancellationToken)
    {
        var profile = project.TestProfiles?.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, profileId, StringComparison.OrdinalIgnoreCase));
        if (profile is null)
        {
            throw new TestProfileOperationException(
                "test.profile.not_found",
                $"Test profile '{profileId}' is not configured for project '{project.Id}'.");
        }

        var before = await _gitStatusService.InspectAsync(project.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new GitOperationException(GitFailureKind.RepositoryMissing, "The registered project could not be inspected.");
        var testedHeadSha = before.Snapshot.HeadSha;
        if (testedHeadSha is null)
        {
            throw new TestProfileOperationException("test.head.unavailable", "A test profile requires a committed HEAD.");
        }

        var currentBranch = before.Snapshot.IsDetachedHead ? "HEAD" : before.Snapshot.Branch;
        if (expectedBranch is not null && !string.Equals(expectedBranch, currentBranch, StringComparison.Ordinal))
        {
            throw new TestProfileOperationException("test.branch.stale", "The request branch no longer matches the current local checkout.");
        }

        if (expectedHeadSha is not null && !string.Equals(expectedHeadSha, testedHeadSha, StringComparison.OrdinalIgnoreCase))
        {
            throw new TestProfileOperationException("test.head.stale", "The request expected HEAD no longer matches the current local commit.");
        }

        if (before.Snapshot.IsDirty)
        {
            throw new TestProfileOperationException(
                "test.repository.dirty",
                "Test profiles require a clean working tree so the result can be tied to the exact HEAD commit.");
        }

        var workingDirectory = ResolveWorkingDirectory(project.RepositoryPath, profile.WorkingDirectory);
        var execution = await _runner.RunAsync(profile, workingDirectory, cancellationToken).ConfigureAwait(false);
        var after = await InspectAfterRunAsync(project.Id).ConfigureAwait(false);
        var currentHeadSha = after?.Snapshot.HeadSha;
        var stale = !string.Equals(testedHeadSha, currentHeadSha, StringComparison.OrdinalIgnoreCase)
            || after?.Snapshot.IsDirty != false;
        var record = new TestRunRecord(
            TestProfileContract.ResultSchemaVersion,
            runId,
            project.Id,
            profile.Id,
            testedHeadSha,
            currentHeadSha,
            stale,
            execution.StartedAtUtc,
            execution.CompletedAtUtc,
            execution.DurationMilliseconds,
            execution.ExitCode,
            execution.Outcome,
            execution.StandardOutput,
            execution.StandardError,
            execution.OutputTruncated,
            after is null && execution.ErrorCode is null ? "test.post_run_inspection_failed" : execution.ErrorCode,
            after is null && execution.ErrorCode is null
                ? "The process ended, but the repository state could not be verified afterward."
                : execution.ErrorMessage,
            null,
            null);
        var storeToken = execution.Outcome == TestProfileOutcome.Cancelled || cancellationToken.IsCancellationRequested
            ? CancellationToken.None
            : cancellationToken;
        var paths = await _runStore.WriteAsync(project.ExchangeDirectory, record, storeToken).ConfigureAwait(false);
        return record with { MarkdownPath = paths.MarkdownPath, JsonPath = paths.JsonPath };
    }

    private static string ResolveWorkingDirectory(string repositoryPath, string relativePath)
    {
        try
        {
            var repository = Path.GetFullPath(repositoryPath);
            var workingDirectory = Path.GetFullPath(relativePath, repository);
            var normalizedRoot = Path.TrimEndingDirectorySeparator(repository);
            var normalizedDirectory = Path.TrimEndingDirectorySeparator(workingDirectory);
            var prefix = normalizedRoot + Path.DirectorySeparatorChar;
            if (!string.Equals(normalizedRoot, normalizedDirectory, PathComparison)
                && !normalizedDirectory.StartsWith(prefix, PathComparison))
            {
                throw InvalidWorkingDirectory();
            }

            if (!Directory.Exists(normalizedDirectory) || HasReparsePointInPath(normalizedRoot, normalizedDirectory))
            {
                throw InvalidWorkingDirectory();
            }

            return normalizedDirectory;
        }
        catch (TestProfileOperationException)
        {
            throw;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw InvalidWorkingDirectory();
        }
    }

    private static bool HasReparsePointInPath(string root, string path)
    {
        var current = path;
        while (true)
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            {
                return true;
            }

            if (string.Equals(current, root, PathComparison))
            {
                return false;
            }

            current = Directory.GetParent(current)?.FullName ?? throw InvalidWorkingDirectory();
        }
    }

    private async Task<ProjectGitStatus?> InspectAfterRunAsync(string projectId)
    {
        try
        {
            return await _gitStatusService.InspectAsync(projectId, CancellationToken.None).ConfigureAwait(false);
        }
        catch (GitOperationException)
        {
            return null;
        }
    }

    private static TestProfileOperationException InvalidWorkingDirectory() =>
        new("test.working-directory.invalid", "The configured test working directory is no longer a safe directory inside the registered project.");
}
