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
}
