using PushDaLimits.Core.Git;
using PushDaLimits.Infrastructure.Git;
using PushDaLimits.UnitTests.Helpers;

namespace PushDaLimits.UnitTests.Git;

public sealed class GitRepositoryDiscoveryTests
{
    private readonly GitRepositoryDiscovery _discovery = new();

    [Fact]
    public async Task FindsRepositoriesOnlyWithinRequestedDepth()
    {
        using var temp = new TemporaryDirectory();
        var first = InitializeRepository(System.IO.Path.Combine(temp.Path, "first"));
        var tooDeep = InitializeRepository(System.IO.Path.Combine(temp.Path, "nested", "second"));

        var results = await _discovery.FindRepositoriesAsync(
            temp.Path,
            maxDepth: 0,
            TestContext.Current.CancellationToken);

        Assert.Contains(results.Repositories, result => result.Path == first);
        Assert.DoesNotContain(results.Repositories, result => result.Path == tooDeep);
        Assert.All(results.Repositories, result => Assert.Equal(0, result.Depth));
    }

    [Fact]
    public async Task FindsLinkedWorktreesAndMarksGitFileRoots()
    {
        using var repository = new GitTestRepository();
        repository.CreateFile("base.txt", "base");
        repository.Commit("initial");
        var worktree = System.IO.Path.Combine(repository.WorkspaceRoot, "linked-worktree");
        GitTestRepository.RunAt(repository.Root, "worktree", "add", "-b", "worker", worktree);

        var results = await _discovery.FindRepositoriesAsync(
            repository.WorkspaceRoot,
            maxDepth: 2,
            TestContext.Current.CancellationToken);

        Assert.Contains(results.Repositories, result => result.Path == repository.Root && !result.IsWorktree);
        Assert.Contains(results.Repositories, result => result.Path == worktree && result.IsWorktree);
    }

    [Fact]
    public async Task SkipsExcludedDirectoriesAndDoesNotFollowReparsePoints()
    {
        using var temp = new TemporaryDirectory();
        var excludedRepository = InitializeRepository(System.IO.Path.Combine(temp.Path, "node_modules", "nested"));
        var normalRepository = InitializeRepository(System.IO.Path.Combine(temp.Path, "projects", "normal"));

        var results = await _discovery.FindRepositoriesAsync(
            temp.Path,
            maxDepth: 5,
            TestContext.Current.CancellationToken);

        Assert.Contains(results.Repositories, result => result.Path == normalRepository);
        Assert.DoesNotContain(results.Repositories, result => result.Path == excludedRepository);
    }

    [Fact]
    public async Task RejectsMissingSearchRootAndUnboundedDepth()
    {
        using var temp = new TemporaryDirectory();

        await Assert.ThrowsAsync<ArgumentException>(() => _discovery.FindRepositoriesAsync(
            System.IO.Path.Combine(temp.Path, "missing"),
            maxDepth: 2,
            TestContext.Current.CancellationToken));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _discovery.FindRepositoriesAsync(
            temp.Path,
            maxDepth: 100,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReportsWhenTheDirectoryBudgetTruncatesTheScan()
    {
        using var temp = new TemporaryDirectory();
        for (var index = 0; index < 5; index++)
        {
            temp.CreateDirectory($"container-{index}");
        }

        var discovery = new GitRepositoryDiscovery(maximumVisitedDirectories: 3);
        var result = await discovery.FindRepositoriesAsync(
            temp.Path,
            maxDepth: 4,
            TestContext.Current.CancellationToken);

        Assert.Equal(3, result.DirectoriesVisited);
        Assert.False(result.IsComplete);
        Assert.True(result.IsTruncated);
        Assert.Contains(result.Warnings, warning => warning.Contains("budget", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task IgnoresInvalidGitMarkersInsteadOfReportingFalseRepositories()
    {
        using var temp = new TemporaryDirectory();
        var falseCandidate = temp.CreateDirectory("not-a-repository");
        File.WriteAllText(System.IO.Path.Combine(falseCandidate, ".git"), "not a git directory");

        var result = await _discovery.FindRepositoriesAsync(
            temp.Path,
            maxDepth: 0,
            TestContext.Current.CancellationToken);

        Assert.Empty(result.Repositories);
        Assert.Contains(result.Warnings, warning => warning.Contains("invalid", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task DoesNotTraverseDirectoryReparsePointsWhenThePlatformAllowsCreatingOne()
    {
        using var temp = new TemporaryDirectory();
        using var external = new TemporaryDirectory();
        var externalRepository = InitializeRepository(System.IO.Path.Combine(external.Path, "outside-repository"));
        var link = System.IO.Path.Combine(temp.Path, "linked-outside");
        try
        {
            Directory.CreateSymbolicLink(link, externalRepository);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return;
        }

        var result = await _discovery.FindRepositoriesAsync(
            temp.Path,
            maxDepth: 2,
            TestContext.Current.CancellationToken);

        Assert.DoesNotContain(result.Repositories, repository =>
            string.Equals(repository.Path, externalRepository, StringComparison.OrdinalIgnoreCase));
    }

    private static string InitializeRepository(string path)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        GitTestRepository.RunAt(System.IO.Path.GetDirectoryName(path)!, "init", "--initial-branch=main", path);
        return path;
    }
}
