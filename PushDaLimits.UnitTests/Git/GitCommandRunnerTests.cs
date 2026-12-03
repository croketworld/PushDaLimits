using PushDaLimits.Core.Git;
using PushDaLimits.Infrastructure.Git;
using PushDaLimits.UnitTests.Helpers;

namespace PushDaLimits.UnitTests.Git;

public sealed class GitCommandRunnerTests
{
    [Fact]
    public async Task TerminatesCommandWhenConfiguredTimeoutExpires()
    {
        using var temp = new TemporaryDirectory();
        var runner = new GitCommandRunner(TimeSpan.FromTicks(1));

        var exception = await Assert.ThrowsAsync<GitOperationException>(() =>
            runner.RunAsync(temp.Path, ["--version"], TestContext.Current.CancellationToken));

        Assert.Equal(GitFailureKind.Timeout, exception.Kind);
    }

    [Fact]
    public async Task BoundsAndReportsStandardOutputTruncation()
    {
        using var temp = new TemporaryDirectory();
        var runner = new GitCommandRunner(maximumStandardOutputCharacters: 4);

        var result = await runner.RunAsync(
            temp.Path,
            ["--version"],
            TestContext.Current.CancellationToken);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(4, result.StandardOutput.Length);
        Assert.True(result.StandardOutputTruncated);
    }

    [Fact]
    public async Task BoundsAndReportsStandardErrorTruncation()
    {
        using var temp = new TemporaryDirectory();
        var runner = new GitCommandRunner(maximumStandardErrorCharacters: 4);

        var result = await runner.RunAsync(
            temp.Path,
            ["command-that-does-not-exist"],
            TestContext.Current.CancellationToken);

        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal(4, result.StandardError.Length);
        Assert.True(result.StandardErrorTruncated);
    }
}
