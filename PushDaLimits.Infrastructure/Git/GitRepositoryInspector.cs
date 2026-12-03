using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.Git;

namespace PushDaLimits.Infrastructure.Git;

public sealed class GitRepositoryInspector : IGitRepositoryInspector
{
    private const string NoFetchWarning = "Comparison uses local tracking data; no fetch was performed, so remote freshness is unknown.";
    private readonly GitCommandRunner _runner;

    public GitRepositoryInspector(GitCommandRunner runner)
    {
        _runner = runner;
    }

    public async Task<RepositorySnapshot> InspectAsync(
        ProjectRegistration project,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (string.IsNullOrWhiteSpace(project.RepositoryPath) || !Directory.Exists(project.RepositoryPath))
        {
            throw new GitOperationException(
                GitFailureKind.RepositoryMissing,
                $"The registered repository directory is missing: {project.RepositoryPath}");
        }

        var rootResult = await _runner.RunAsync(project.RepositoryPath, ["rev-parse", "--show-toplevel"], cancellationToken);
        if (rootResult.ExitCode != 0)
        {
            throw new GitOperationException(
                GitFailureKind.NotRepository,
                $"The registered directory is not a Git working repository: {project.RepositoryPath}");
        }

        var repositoryRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootResult.StandardOutput.Trim()));
        var branchResult = await _runner.RunAsync(
            repositoryRoot,
            ["symbolic-ref", "--quiet", "--short", "HEAD"],
            cancellationToken);
        var branch = branchResult.ExitCode == 0 ? branchResult.StandardOutput.Trim() : null;
        var detached = branch is null;

        var headResult = await _runner.RunAsync(
            repositoryRoot,
            ["rev-parse", "--verify", "HEAD"],
            cancellationToken);
        var hasCommit = headResult.ExitCode == 0;
        var headSha = hasCommit ? headResult.StandardOutput.Trim() : null;

        var statusResult = await _runner.RunAsync(
            repositoryRoot,
            ["status", "--porcelain=v1", "-z", "--untracked-files=all", "--no-renames"],
            cancellationToken);
        if (statusResult.ExitCode != 0)
        {
            throw new GitOperationException(
                GitFailureKind.CommandFailed,
                $"Unable to read Git working-tree status: {Bound(statusResult.StandardError)}");
        }

        var changes = ParsePorcelain(statusResult.StandardOutput);
        var warnings = new List<string>();
        if (detached)
        {
            warnings.Add("HEAD is detached; no branch-specific upstream comparison is available.");
        }

        var upstreamInfo = await ResolveUpstreamAsync(
            repositoryRoot,
            branch,
            project.RemoteName,
            hasCommit,
            warnings,
            cancellationToken);

        return new RepositorySnapshot(
            project.Id,
            repositoryRoot,
            branch,
            detached,
            headSha,
            hasCommit,
            changes,
            upstreamInfo.SelectedRemote,
            upstreamInfo.Upstream,
            upstreamInfo.State,
            upstreamInfo.Ahead,
            upstreamInfo.Behind,
            DateTimeOffset.UtcNow,
            warnings);
    }

    private async Task<UpstreamInfo> ResolveUpstreamAsync(
        string repositoryRoot,
        string? branch,
        string? projectRemote,
        bool hasCommit,
        ICollection<string> warnings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(branch))
        {
            return new UpstreamInfo(projectRemote, null, UpstreamComparisonState.NoUpstream, null, null);
        }

        if (!hasCommit)
        {
            warnings.Add("The repository has no commit yet; upstream comparison is unavailable.");
            return new UpstreamInfo(projectRemote, null, UpstreamComparisonState.Unavailable, null, null);
        }

        var configuredRemote = await ReadConfigAsync(
            repositoryRoot,
            $"branch.{branch}.remote",
            cancellationToken);
        var mergeRef = await ReadConfigAsync(
            repositoryRoot,
            $"branch.{branch}.merge",
            cancellationToken);

        var selectedRemote = !string.IsNullOrWhiteSpace(projectRemote)
            ? projectRemote
            : configuredRemote is "." ? null : configuredRemote;

        if (configuredRemote is null && mergeRef is null)
        {
            return new UpstreamInfo(selectedRemote, null, UpstreamComparisonState.NoUpstream, null, null);
        }

        if (configuredRemote is null || mergeRef is null)
        {
            warnings.Add("Branch upstream configuration is incomplete; comparison is unavailable.");
            return new UpstreamInfo(selectedRemote, null, UpstreamComparisonState.Unavailable, null, null);
        }

        var resolved = await _runner.RunAsync(
            repositoryRoot,
            ["rev-parse", "--verify", "--symbolic-full-name", "@{upstream}"],
            cancellationToken);
        var upstreamRef = resolved.ExitCode == 0
            ? resolved.StandardOutput.Trim()
            : BuildExpectedUpstreamRef(configuredRemote, mergeRef);
        var displayUpstream = DisplayRef(upstreamRef, configuredRemote, mergeRef);
        selectedRemote ??= configuredRemote == "." ? null : configuredRemote;

        var exists = await _runner.RunAsync(
            repositoryRoot,
            ["rev-parse", "--verify", "--quiet", upstreamRef],
            cancellationToken);
        if (exists.ExitCode != 0)
        {
            warnings.Add($"The local tracking reference for '{displayUpstream}' is missing. Fetch explicitly to refresh it; no fetch was performed.");
            return new UpstreamInfo(
                selectedRemote,
                displayUpstream,
                UpstreamComparisonState.TrackingReferenceMissing,
                null,
                null);
        }

        warnings.Add(NoFetchWarning);
        var countResult = await _runner.RunAsync(
            repositoryRoot,
            ["rev-list", "--left-right", "--count", $"HEAD...{upstreamRef}"],
            cancellationToken);
        if (countResult.ExitCode != 0)
        {
            warnings.Add($"Unable to compare HEAD with '{displayUpstream}': {Bound(countResult.StandardError)}");
            return new UpstreamInfo(selectedRemote, displayUpstream, UpstreamComparisonState.Unavailable, null, null);
        }

        var counts = countResult.StandardOutput.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (counts.Length != 2
            || !int.TryParse(counts[0], out var ahead)
            || !int.TryParse(counts[1], out var behind))
        {
            warnings.Add("Git returned an unrecognized upstream comparison result.");
            return new UpstreamInfo(selectedRemote, displayUpstream, UpstreamComparisonState.Unavailable, null, null);
        }

        var state = (ahead, behind) switch
        {
            (0, 0) => UpstreamComparisonState.Equal,
            ( > 0, 0) => UpstreamComparisonState.Ahead,
            (0, > 0) => UpstreamComparisonState.Behind,
            _ => UpstreamComparisonState.Diverged
        };
        return new UpstreamInfo(selectedRemote, displayUpstream, state, ahead, behind);
    }

    private async Task<string?> ReadConfigAsync(
        string repositoryRoot,
        string key,
        CancellationToken cancellationToken)
    {
        var result = await _runner.RunAsync(repositoryRoot, ["config", "--get", key], cancellationToken);
        return result.ExitCode == 0 ? result.StandardOutput.Trim() : null;
    }

    private static IReadOnlyList<WorkingTreePath> ParsePorcelain(string output)
    {
        var changes = new List<WorkingTreePath>();
        foreach (var entry in output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (entry.Length < 3 || entry[2] != ' ')
            {
                throw new GitOperationException(
                    GitFailureKind.CommandFailed,
                    "Git returned malformed porcelain status data.");
            }

            changes.Add(new WorkingTreePath(entry[3..], entry[0], entry[1]));
        }

        return changes;
    }

    private static string BuildExpectedUpstreamRef(string remote, string mergeRef)
    {
        if (remote == ".")
        {
            return mergeRef;
        }

        var branchPart = mergeRef.StartsWith("refs/heads/", StringComparison.Ordinal)
            ? mergeRef["refs/heads/".Length..]
            : mergeRef;
        return $"refs/remotes/{remote}/{branchPart}";
    }

    private static string DisplayUpstream(string remote, string mergeRef)
    {
        var branch = mergeRef.StartsWith("refs/heads/", StringComparison.Ordinal)
            ? mergeRef["refs/heads/".Length..]
            : mergeRef;
        return remote == "." ? branch : $"{remote}/{branch}";
    }

    private static string DisplayRef(string refName, string remote, string mergeRef)
    {
        if (!refName.StartsWith("refs/", StringComparison.Ordinal))
        {
            return refName;
        }

        if (refName.StartsWith("refs/remotes/", StringComparison.Ordinal))
        {
            return refName["refs/remotes/".Length..];
        }

        if (refName.StartsWith("refs/heads/", StringComparison.Ordinal))
        {
            return remote == "."
                ? refName["refs/heads/".Length..]
                : DisplayUpstream(remote, mergeRef);
        }

        return refName;
    }

    private static string Bound(string value)
    {
        var normalized = value.Trim();
        return normalized.Length <= 800 ? normalized : normalized[..800] + "…";
    }

    private sealed record UpstreamInfo(
        string? SelectedRemote,
        string? Upstream,
        UpstreamComparisonState State,
        int? Ahead,
        int? Behind);
}
