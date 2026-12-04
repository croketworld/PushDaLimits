using System.Text.Json;
using PushDaLimits.Core.TestProfiles;
using PushDaLimits.Infrastructure.TestProfiles;

namespace PushDaLimits.UnitTests.TestProfiles;

public sealed class TestProfileRunnerTests
{
    [Fact]
    public async Task CapturesOutputAndReturnsFailureExitCode()
    {
        var result = await CreateRunner().RunAsync(
            CreateProfile(["--emit-out", "all good", "--emit-err", "one warning", "--exit", "7"]),
            Path.GetTempPath(),
            TestContext.Current.CancellationToken);

        Assert.Equal(TestProfileOutcome.Failed, result.Outcome);
        Assert.Equal(7, result.ExitCode);
        Assert.Equal("all good" + Environment.NewLine, result.StandardOutput);
        Assert.Equal("one warning" + Environment.NewLine, result.StandardError);
        Assert.Null(result.ErrorCode);
    }

    [Fact]
    public async Task PreservesEachConfiguredArgumentWithoutShellSplitting()
    {
        var expectedArguments = new[] { "value with spaces", "quote\" and slash\\", "--literal-flag" };
        var result = await CreateRunner().RunAsync(
            CreateProfile(["--echo-args", .. expectedArguments]),
            Path.GetTempPath(),
            TestContext.Current.CancellationToken);
        var actualArguments = JsonSerializer.Deserialize<string[]>(result.StandardOutput);

        Assert.Equal(TestProfileOutcome.Passed, result.Outcome);
        Assert.Equal(expectedArguments, actualArguments);
    }

    [Fact]
    public async Task TimesOutAndTerminatesTheWholeProcessTree()
    {
        var profile = CreateProfile(["--sleep-ms", "10000"]) with { TimeoutSeconds = 1 };

        var result = await CreateRunner().RunAsync(profile, Path.GetTempPath(), TestContext.Current.CancellationToken);

        Assert.Equal(TestProfileOutcome.TimedOut, result.Outcome);
        Assert.Equal("test.timeout", result.ErrorCode);
        Assert.Null(result.ExitCode);
        Assert.True(result.DurationMilliseconds < 8_000);
    }

    [Fact]
    public async Task CallerCancellationTerminatesProcessAndReturnsCancelledOutcome()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));

        var result = await CreateRunner().RunAsync(
            CreateProfile(["--sleep-ms", "10000"]),
            Path.GetTempPath(),
            cancellation.Token);

        Assert.Equal(TestProfileOutcome.Cancelled, result.Outcome);
        Assert.Equal("operation.cancelled", result.ErrorCode);
        Assert.Null(result.ExitCode);
    }

    [Fact]
    public async Task CapturesLargeOutputWithoutExceedingConfiguredLimit()
    {
        var profile = CreateProfile(["--flood", "500000"]) with { MaximumOutputCharacters = 1_024 };

        var result = await CreateRunner().RunAsync(profile, Path.GetTempPath(), TestContext.Current.CancellationToken);

        Assert.Equal(TestProfileOutcome.Passed, result.Outcome);
        Assert.True(result.OutputTruncated);
        Assert.Equal(1_024, result.StandardOutput.Length);
    }

    [Fact]
    public async Task RedactsAllowedEnvironmentValuesFromBothOutputStreams()
    {
        var variable = "PDL_TEST_SECRET_" + Guid.NewGuid().ToString("N");
        const string secret = "secret-value-that-must-not-be-saved";
        Environment.SetEnvironmentVariable(variable, secret);
        try
        {
            var profile = CreateProfile(["--emit-env", variable]) with
            {
                AllowedEnvironmentVariables = ["PATH", variable]
            };

            var result = await CreateRunner().RunAsync(profile, Path.GetTempPath(), TestContext.Current.CancellationToken);

            Assert.Equal(TestProfileOutcome.Passed, result.Outcome);
            Assert.DoesNotContain(secret, result.StandardOutput, StringComparison.Ordinal);
            Assert.Contains("[REDACTED]", result.StandardOutput, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
        }
    }

    [Fact]
    public async Task MissingExecutableReturnsSafeStartFailure()
    {
        var profile = CreateProfile([]) with { Executable = System.IO.Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")) };

        var result = await CreateRunner().RunAsync(profile, Path.GetTempPath(), TestContext.Current.CancellationToken);

        Assert.Equal(TestProfileOutcome.StartFailed, result.Outcome);
        Assert.Equal("test.start_failed", result.ErrorCode);
        Assert.DoesNotContain(profile.Executable, result.ErrorMessage, StringComparison.Ordinal);
    }

    private static ProcessTestProfileRunner CreateRunner() => new();

    private static TestProfileRegistration CreateProfile(IReadOnlyList<string> helperArguments) =>
        new(
            "test-profile",
            Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
            [FindHelperAssembly(), .. helperArguments],
            ".",
            15,
            ["PATH", "DOTNET_ROOT"]);

    private static string FindHelperAssembly()
    {
        var outputDirectory = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        var configuration = Directory.GetParent(outputDirectory)?.Name
            ?? throw new InvalidOperationException("Unable to resolve the test build configuration.");
        var repositoryRoot = Path.GetFullPath(Path.Combine(outputDirectory, "..", "..", "..", ".."));
        return Path.Combine(repositoryRoot, "PushDaLimits.TestProcess", "bin", configuration, "net11.0", "PushDaLimits.TestProcess.dll");
    }
}
