using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.Git;
using PushDaLimits.Infrastructure.Git;
using PushDaLimits.UnitTests.Helpers;

namespace PushDaLimits.UnitTests.Git;

public sealed class GitRepositoryInspectorTests
{
    private readonly GitRepositoryInspector _inspector = new(new GitCommandRunner());

    [Fact]
    public async Task ReportsRepositoryRootBranchAndExactHead()
    {
        using var repository = new GitTestRepository();
        repository.CreateFile("readme.txt", "hello");
        var expectedHead = repository.Commit("initial");

        var snapshot = await InspectAsync(repository);

        Assert.Equal(repository.Root, snapshot.RepositoryRoot, StringComparer.OrdinalIgnoreCase);
        Assert.Equal("main", snapshot.Branch);
        Assert.False(snapshot.IsDetachedHead);
        Assert.Equal(expectedHead, snapshot.HeadSha);
        Assert.True(snapshot.HasCommit);
        Assert.False(snapshot.IsDirty);
        Assert.Equal(UpstreamComparisonState.NoUpstream, snapshot.UpstreamState);
    }

    [Fact]
    public async Task ClassifiesStagedUnstagedUntrackedAndUnicodePaths()
    {
        using var repository = new GitTestRepository();
        repository.CreateFile("tracked.txt", "original");
        repository.CreateFile("both.txt", "original");
        repository.Commit("initial");

        repository.CreateFile("staged file.txt", "staged");
        GitTestRepository.RunAt(repository.Root, "add", "--", "staged file.txt");
        repository.CreateFile("tracked.txt", "modified");
        repository.CreateFile("both.txt", "staged change");
        GitTestRepository.RunAt(repository.Root, "add", "--", "both.txt");
        repository.CreateFile("both.txt", "changed after staging");
        repository.CreateFile("untracked ünicode [file].txt", "new");

        var snapshot = await InspectAsync(repository);

        Assert.Contains(snapshot.Changes, change => change.Path == "staged file.txt" && change.IsStaged);
        Assert.Contains(snapshot.Changes, change => change.Path == "tracked.txt" && change.IsUnstaged);
        Assert.Contains(snapshot.Changes, change =>
            change.Path == "both.txt" && change.IsStaged && change.IsUnstaged);
        Assert.Contains(snapshot.Changes, change =>
            change.Path == "untracked ünicode [file].txt" && change.IsUntracked);
        Assert.True(snapshot.IsDirty);
    }

    [Fact]
    public async Task ClassifiesMergeConflictPaths()
    {
        using var repository = new GitTestRepository();
        repository.CreateFile("conflict.txt", "base");
        repository.Commit("initial");
        GitTestRepository.RunAt(repository.Root, "switch", "-c", "conflict-side");
        repository.CreateFile("conflict.txt", "side change");
        repository.Commit("side change");
        GitTestRepository.RunAt(repository.Root, "switch", "main");
        repository.CreateFile("conflict.txt", "main change");
        repository.Commit("main change");

        var mergeFailure = Assert.Throws<InvalidOperationException>(
            () => GitTestRepository.RunAt(repository.Root, "merge", "conflict-side"));
        Assert.Contains("CONFLICT", mergeFailure.Message, StringComparison.OrdinalIgnoreCase);

        var snapshot = await InspectAsync(repository);

        var conflictedPath = Assert.Single(snapshot.Changes);
        Assert.Equal("conflict.txt", conflictedPath.Path);
        Assert.True(conflictedPath.IsConflicted);
    }

    [Fact]
    public async Task BoundsReportedWorkingTreePathsAndKeepsTotalCounts()
    {
        using var repository = new GitTestRepository();
        repository.CreateFile("tracked.txt", "base");
        repository.Commit("initial");

        for (var index = 0; index < GitRepositoryInspector.MaximumReportedWorkingTreePaths + 5; index++)
        {
            await File.WriteAllTextAsync(
                System.IO.Path.Combine(repository.Root, $"untracked-{index:D3}.txt"),
                "new",
                TestContext.Current.CancellationToken).ConfigureAwait(true);
        }

        var snapshot = await InspectAsync(repository);

        Assert.Equal(GitRepositoryInspector.MaximumReportedWorkingTreePaths, snapshot.Changes.Count);
        Assert.Equal(GitRepositoryInspector.MaximumReportedWorkingTreePaths + 5, snapshot.TotalChangeCount);
        Assert.True(snapshot.ChangesTruncated);
        Assert.True(snapshot.IsDirty);
    }

    [Fact]
    public async Task PreservesTrailingNewlineInRepositoryDirectoryName()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var temp = new TemporaryDirectory();
        var root = System.IO.Path.Combine(temp.Path, "repository\n");
        Directory.CreateDirectory(root);
        GitTestRepository.RunAt(temp.Path, "init", "--initial-branch=main", root);

        var snapshot = await _inspector.InspectAsync(
            CreateProject("newline-path", root, temp.Path),
            TestContext.Current.CancellationToken).ConfigureAwait(true);

        Assert.Equal(root, snapshot.RepositoryRoot);
        Assert.Equal("main", snapshot.Branch);
    }

    [Fact]
    public async Task DetectsDetachedHeadAndKeepsHeadSha()
    {
        using var repository = new GitTestRepository();
        repository.CreateFile("first.txt", "one");
        var expectedHead = repository.Commit("initial");
        GitTestRepository.RunAt(repository.Root, "checkout", "--detach", expectedHead);

        var snapshot = await InspectAsync(repository);

        Assert.True(snapshot.IsDetachedHead);
        Assert.Null(snapshot.Branch);
        Assert.Equal(expectedHead, snapshot.HeadSha);
        Assert.Equal(UpstreamComparisonState.NoUpstream, snapshot.UpstreamState);
    }

    [Fact]
    public async Task ReportsRenamedCurrentBranch()
    {
        using var repository = new GitTestRepository();
        repository.CreateFile("first.txt", "one");
        repository.Commit("initial");
        GitTestRepository.RunAt(repository.Root, "branch", "-m", "feature/renamed");

        var snapshot = await InspectAsync(repository);

        Assert.Equal("feature/renamed", snapshot.Branch);
        Assert.False(snapshot.IsDetachedHead);
    }

    [Fact]
    public async Task DistinguishesConfiguredUpstreamWithMissingTrackingReference()
    {
        using var repository = new GitTestRepository();
        repository.CreateFile("first.txt", "one");
        repository.Commit("initial");
        repository.CreateBareRemote();
        GitTestRepository.RunAt(repository.Root, "config", "branch.main.remote", "origin");
        GitTestRepository.RunAt(repository.Root, "config", "branch.main.merge", "refs/heads/main");

        var snapshot = await InspectAsync(repository);

        Assert.Equal(UpstreamComparisonState.TrackingReferenceMissing, snapshot.UpstreamState);
        Assert.Equal("origin/main", snapshot.Upstream);
        Assert.Contains(snapshot.Warnings, warning => warning.Contains("tracking reference", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ComparesAheadBehindAndDivergedAgainstLocalTrackingReference()
    {
        using var repository = new GitTestRepository();
        repository.CreateFile("base.txt", "base");
        var baseSha = repository.Commit("initial");
        repository.ConfigureUpstream(baseSha);

        repository.CreateFile("local.txt", "local");
        repository.Commit("local change");
        var ahead = await InspectAsync(repository);
        Assert.Equal(UpstreamComparisonState.Ahead, ahead.UpstreamState);
        Assert.Equal(1, ahead.Ahead);
        Assert.Equal(0, ahead.Behind);

        GitTestRepository.RunAt(repository.Root, "switch", "-c", "upstream-sim", baseSha);
        repository.CreateFile("remote.txt", "remote");
        var remoteSha = repository.Commit("remote change");
        GitTestRepository.RunAt(repository.Root, "switch", "main");
        repository.SetTrackingReference(remoteSha);

        var diverged = await InspectAsync(repository);

        Assert.Equal(UpstreamComparisonState.Diverged, diverged.UpstreamState);
        Assert.Equal(1, diverged.Ahead);
        Assert.Equal(1, diverged.Behind);
        Assert.Contains(diverged.Warnings, warning => warning.Contains("fetch", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ReportsBehindStateWhenOnlyTheTrackingReferenceAdvanced()
    {
        using var repository = new GitTestRepository();
        repository.CreateFile("base.txt", "base");
        var baseSha = repository.Commit("initial");
        repository.ConfigureUpstream(baseSha);

        GitTestRepository.RunAt(repository.Root, "switch", "-c", "upstream-sim", baseSha);
        repository.CreateFile("remote.txt", "remote");
        var remoteSha = repository.Commit("remote change");
        GitTestRepository.RunAt(repository.Root, "switch", "main");
        repository.SetTrackingReference(remoteSha);

        var snapshot = await InspectAsync(repository);

        Assert.Equal(UpstreamComparisonState.Behind, snapshot.UpstreamState);
        Assert.Equal(0, snapshot.Ahead);
        Assert.Equal(1, snapshot.Behind);
    }

    [Fact]
    public async Task DoesNotFetchOrClaimFreshRemoteState()
    {
        using var repository = new GitTestRepository();
        repository.CreateFile("base.txt", "base");
        var baseSha = repository.Commit("initial");
        repository.ConfigureUpstream(baseSha);
        GitTestRepository.RunAt(repository.Root, "remote", "add", "origin", "https://127.0.0.1:1/not-used.git");

        var snapshot = await InspectAsync(repository);

        Assert.Equal(UpstreamComparisonState.Equal, snapshot.UpstreamState);
        Assert.Contains(snapshot.Warnings, warning => warning.Contains("no fetch was performed", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ResolvesWorktreeRootWhenGitDirectoryIsAFile()
    {
        using var repository = new GitTestRepository();
        repository.CreateFile("base.txt", "base");
        repository.Commit("initial");
        var worktree = System.IO.Path.Combine(repository.WorkspaceRoot, "linked-worktree");
        GitTestRepository.RunAt(repository.Root, "worktree", "add", "-b", "worker", worktree);

        var project = CreateProject("worktree-project", worktree, repository.WorkspaceRoot);
        var snapshot = await _inspector.InspectAsync(project, TestContext.Current.CancellationToken);

        Assert.Equal(worktree, snapshot.RepositoryRoot, StringComparer.OrdinalIgnoreCase);
        Assert.Equal("worker", snapshot.Branch);
        Assert.True(File.Exists(System.IO.Path.Combine(worktree, ".git")));
    }

    [Fact]
    public async Task RejectsNonGitDirectoryWithTypedFailure()
    {
        using var temp = new TemporaryDirectory();
        var project = CreateProject("plain-folder", temp.Path, temp.Path);

        var exception = await Assert.ThrowsAsync<GitOperationException>(
            () => _inspector.InspectAsync(project, TestContext.Current.CancellationToken));

        Assert.Equal(GitFailureKind.NotRepository, exception.Kind);
    }

    [Fact]
    public async Task ReportsDeletedOrMovedRegisteredDirectory()
    {
        using var temp = new TemporaryDirectory();
        var repositoryPath = temp.CreateDirectory("moved-repository");
        Directory.Delete(repositoryPath);
        var project = CreateProject("moved-project", repositoryPath, temp.Path);

        var exception = await Assert.ThrowsAsync<GitOperationException>(
            () => _inspector.InspectAsync(project, TestContext.Current.CancellationToken));

        Assert.Equal(GitFailureKind.RepositoryMissing, exception.Kind);
    }

    [Fact]
    public async Task ReportsUnbornRepositoryWithoutInventingHeadSha()
    {
        using var repository = new GitTestRepository();

        var snapshot = await InspectAsync(repository);

        Assert.Null(snapshot.HeadSha);
        Assert.False(snapshot.HasCommit);
        Assert.Equal("main", snapshot.Branch);
        Assert.Equal(UpstreamComparisonState.Unavailable, snapshot.UpstreamState);
    }

    private async Task<RepositorySnapshot> InspectAsync(GitTestRepository repository)
    {
        return await _inspector.InspectAsync(
            CreateProject("test-project", repository.Root, repository.WorkspaceRoot),
            TestContext.Current.CancellationToken).ConfigureAwait(false);
    }

    private static ProjectRegistration CreateProject(string id, string repositoryPath, string exchangePath)
    {
        return new ProjectRegistration(id, id, repositoryPath, exchangePath);
    }
}
