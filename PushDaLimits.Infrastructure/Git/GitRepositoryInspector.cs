using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.Git;
using System.Globalization;
using System.Text;

namespace PushDaLimits.Infrastructure.Git;

public sealed class GitRepositoryInspector : IGitRepositoryInspector
{
    public const int MaximumReportedWorkingTreePaths = 100;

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

        var rootResult = await _runner.RunAsync(project.RepositoryPath, ["rev-parse", "--show-toplevel"], cancellationToken).ConfigureAwait(false);
        if (rootResult.ExitCode != 0)
        {
            throw new GitOperationException(
                GitFailureKind.NotRepository,
                $"The registered directory is not a Git working repository: {project.RepositoryPath}");
        }

        if (rootResult.StandardOutputTruncated)
        {
            throw new GitOperationException(GitFailureKind.CommandFailed, "Git repository root output exceeded its safety limit.");
        }

        var repositoryRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(TrimLineEnding(rootResult.StandardOutput)));
        var branchResult = await _runner.RunAsync(
            repositoryRoot,
            ["symbolic-ref", "--quiet", "--short", "HEAD"],
            cancellationToken).ConfigureAwait(false);
        string? branch;
        if (branchResult.ExitCode == 0 && !branchResult.StandardOutputTruncated)
        {
            branch = TrimLineEnding(branchResult.StandardOutput);
        }
        else if (branchResult.ExitCode == 1)
        {
            branch = null;
        }
        else
        {
            throw CommandFailure("Unable to resolve the current Git branch", branchResult);
        }

        var detached = branch is null;

        var headResult = await _runner.RunAsync(
            repositoryRoot,
            ["rev-parse", "--verify", "--quiet", "HEAD"],
            cancellationToken).ConfigureAwait(false);
        var hasCommit = headResult.ExitCode == 0;
        if (headResult.ExitCode is not (0 or 1) || (hasCommit && headResult.StandardOutputTruncated))
        {
            throw CommandFailure("Unable to resolve Git HEAD", headResult);
        }

        var headSha = hasCommit ? TrimLineEnding(headResult.StandardOutput) : null;

        var statusResult = await _runner.RunAsync(
            repositoryRoot,
            ["status", "--porcelain=v1", "-z", "--untracked-files=all", "--no-renames"],
            cancellationToken).ConfigureAwait(false);
        if (statusResult.ExitCode != 0)
        {
            throw new GitOperationException(
                GitFailureKind.CommandFailed,
                $"Unable to read Git working-tree status: {Bound(statusResult.StandardError)}");
        }

        var status = ParsePorcelain(statusResult.StandardOutput, statusResult.StandardOutputTruncated);
        var warnings = new List<string>();
        if (status.ChangesTruncated)
        {
            warnings.Add(statusResult.StandardOutputTruncated
                ? "Git status exceeded its output safety limit. Only complete leading paths are shown; aggregate change counts are unavailable."
                : $"Git status found {status.TotalChangeCount} paths; only the first {MaximumReportedWorkingTreePaths} are included in this snapshot.");
        }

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
            cancellationToken).ConfigureAwait(false);

        return new RepositorySnapshot(
            project.Id,
            repositoryRoot,
            branch,
            detached,
            headSha,
            hasCommit,
            status.Changes,
            upstreamInfo.SelectedRemote,
            upstreamInfo.Upstream,
            upstreamInfo.State,
            upstreamInfo.Ahead,
            upstreamInfo.Behind,
            DateTimeOffset.UtcNow,
            warnings)
        {
            TotalChangeCount = status.TotalChangeCount,
            TotalStagedCount = status.TotalStagedCount,
            TotalUnstagedCount = status.TotalUnstagedCount,
            TotalUntrackedCount = status.TotalUntrackedCount,
            TotalConflictCount = status.TotalConflictCount,
            ChangesTruncated = status.ChangesTruncated
        };
    }

    private async Task<UpstreamInfo> ResolveUpstreamAsync(
        string repositoryRoot,
        string? branch,
        string? projectRemote,
        bool hasCommit,
        List<string> warnings,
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
            cancellationToken).ConfigureAwait(false);
        var mergeRef = await ReadConfigAsync(
            repositoryRoot,
            $"branch.{branch}.merge",
            cancellationToken).ConfigureAwait(false);
        configuredRemote = string.IsNullOrWhiteSpace(configuredRemote) ? null : configuredRemote;
        mergeRef = string.IsNullOrWhiteSpace(mergeRef) ? null : mergeRef;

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
            ["rev-parse", "--verify", "--quiet", "--symbolic-full-name", "--end-of-options", "@{upstream}"],
            cancellationToken).ConfigureAwait(false);
        string upstreamRef;
        if (resolved.ExitCode == 0 && !resolved.StandardOutputTruncated)
        {
            upstreamRef = TrimLineEnding(resolved.StandardOutput);
        }
        else if (resolved.ExitCode == 1)
        {
            upstreamRef = BuildExpectedUpstreamRef(configuredRemote, mergeRef);
        }
        else
        {
            warnings.Add($"Unable to resolve the configured upstream: {Bound(resolved.StandardError)}");
            return new UpstreamInfo(selectedRemote, DisplayUpstream(configuredRemote, mergeRef), UpstreamComparisonState.Unavailable, null, null);
        }

        var displayUpstream = DisplayRef(upstreamRef, configuredRemote, mergeRef);
        selectedRemote ??= configuredRemote == "." ? null : configuredRemote;

        var exists = await _runner.RunAsync(
            repositoryRoot,
            ["rev-parse", "--verify", "--quiet", "--end-of-options", upstreamRef],
            cancellationToken).ConfigureAwait(false);
        if (exists.ExitCode == 1)
        {
            warnings.Add($"The local tracking reference for '{displayUpstream}' is missing. Fetch explicitly to refresh it; no fetch was performed.");
            return new UpstreamInfo(
                selectedRemote,
                displayUpstream,
                UpstreamComparisonState.TrackingReferenceMissing,
                null,
                null);
        }

        if (exists.ExitCode != 0)
        {
            warnings.Add($"Unable to verify upstream reference '{displayUpstream}': {Bound(exists.StandardError)}");
            return new UpstreamInfo(selectedRemote, displayUpstream, UpstreamComparisonState.Unavailable, null, null);
        }

        warnings.Add(NoFetchWarning);
        var countResult = await _runner.RunAsync(
            repositoryRoot,
            ["rev-list", "--left-right", "--count", $"HEAD...{upstreamRef}"],
            cancellationToken).ConfigureAwait(false);
        if (countResult.ExitCode != 0 || countResult.StandardOutputTruncated)
        {
            var reason = countResult.StandardOutputTruncated
                ? "Git returned a truncated upstream comparison result."
                : $"Unable to compare HEAD with '{displayUpstream}': {Bound(countResult.StandardError)}";
            warnings.Add(reason);
            return new UpstreamInfo(selectedRemote, displayUpstream, UpstreamComparisonState.Unavailable, null, null);
        }

        var counts = countResult.StandardOutput.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (counts.Length != 2
            || !int.TryParse(counts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ahead)
            || !int.TryParse(counts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var behind))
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
        var result = await _runner.RunAsync(repositoryRoot, ["config", "--get", key], cancellationToken).ConfigureAwait(false);
        if (result.ExitCode == 0 && !result.StandardOutputTruncated)
        {
            return TrimLineEnding(result.StandardOutput);
        }

        if (result.ExitCode == 1)
        {
            return null;
        }

        throw CommandFailure($"Unable to read Git configuration key '{key}'", result);
    }

    private static WorkingTreeStatus ParsePorcelain(string output, bool outputTruncated)
    {
        var changes = new List<WorkingTreePath>();
        var totalChangeCount = 0;
        var totalStagedCount = 0;
        var totalUnstagedCount = 0;
        var totalUntrackedCount = 0;
        var totalConflictCount = 0;
        var start = 0;

        for (var index = 0; index < output.Length; index++)
        {
            if (output[index] != '\0')
            {
                continue;
            }

            var length = index - start;
            if (length == 0)
            {
                start = index + 1;
                continue;
            }

            if (length < 4 || output[start + 2] != ' ')
            {
                throw new GitOperationException(
                    GitFailureKind.CommandFailed,
                    "Git returned malformed porcelain status data.");
            }

            var change = new WorkingTreePath(output[(start + 3)..(start + length)], output[start], output[start + 1]);
            totalChangeCount++;
            totalStagedCount += change.IsStaged ? 1 : 0;
            totalUnstagedCount += change.IsUnstaged ? 1 : 0;
            totalUntrackedCount += change.IsUntracked ? 1 : 0;
            totalConflictCount += change.IsConflicted ? 1 : 0;
            if (changes.Count < MaximumReportedWorkingTreePaths)
            {
                changes.Add(change);
            }

            start = index + 1;
        }

        if (start < output.Length && !outputTruncated)
        {
            throw new GitOperationException(
                GitFailureKind.CommandFailed,
                "Git returned an unterminated porcelain status record.");
        }

        return new WorkingTreeStatus(
            changes,
            outputTruncated ? null : totalChangeCount,
            outputTruncated ? null : totalStagedCount,
            outputTruncated ? null : totalUnstagedCount,
            outputTruncated ? null : totalUntrackedCount,
            outputTruncated ? null : totalConflictCount,
            outputTruncated || totalChangeCount > MaximumReportedWorkingTreePaths);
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
        var normalized = EscapeControls(value).Trim();
        return normalized.Length <= 800 ? normalized : normalized[..800] + "…";
    }

    private static string TrimLineEnding(string value)
    {
        if (value.EndsWith("\r\n", StringComparison.Ordinal))
        {
            return value[..^2];
        }

        return value.EndsWith('\r', StringComparison.Ordinal)
            || value.EndsWith('\n', StringComparison.Ordinal)
            ? value[..^1]
            : value;
    }

    private static GitOperationException CommandFailure(string operation, GitCommandResult result)
    {
        var diagnostic = Bound(result.StandardError);
        var truncationNote = result.StandardErrorTruncated ? " (diagnostic truncated)" : string.Empty;
        var detail = string.IsNullOrEmpty(diagnostic) ? string.Empty : $": {diagnostic}{truncationNote}";
        return new GitOperationException(GitFailureKind.CommandFailed, $"{operation} failed{detail}");
    }

    private static string EscapeControls(string value)
    {
        var builder = new StringBuilder(value.Length);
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

    private sealed record WorkingTreeStatus(
        IList<WorkingTreePath> Changes,
        int? TotalChangeCount,
        int? TotalStagedCount,
        int? TotalUnstagedCount,
        int? TotalUntrackedCount,
        int? TotalConflictCount,
        bool ChangesTruncated);

    private sealed record UpstreamInfo(
        string? SelectedRemote,
        string? Upstream,
        UpstreamComparisonState State,
        int? Ahead,
        int? Behind);
}
