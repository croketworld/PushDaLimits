using System.Text.Json;
using PushDaLimits.Cli;
using PushDaLimits.Core.AgentExchange;
using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.Git;
using PushDaLimits.Core.Projects;
using PushDaLimits.Core.TestProfiles;
using PushDaLimits.Infrastructure.AgentExchange;
using PushDaLimits.Infrastructure.Configuration;
using PushDaLimits.Infrastructure.Git;
using PushDaLimits.Infrastructure.TestProfiles;
using PushDaLimits.UnitTests.Helpers;

namespace PushDaLimits.UnitTests.AgentExchange;

public sealed class AgentExchangeCliCommandTests
{
    [Fact]
    public async Task ProjectSyncWritesBothProjectionsAndReturnsJsonSnapshot()
    {
        using var fixture = await TestFixture.CreateAsync();

        var exitCode = await fixture.Application.RunAsync(
            ["project", "sync", "alpha", "--json"],
            inputIsRedirected: true,
            TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Empty(fixture.Error.ToString());
        using var json = JsonDocument.Parse(fixture.Output.ToString());
        var report = json.RootElement;
        Assert.Equal(fixture.HeadSha, report.GetProperty("headSha").GetString());
        Assert.True(report.GetProperty("generatedAtUtc").GetDateTimeOffset() > DateTimeOffset.MinValue);
        Assert.True(File.Exists(System.IO.Path.Combine(fixture.ExchangeDirectory, "outbox", "state", "alpha.md")));
        Assert.True(File.Exists(System.IO.Path.Combine(fixture.ExchangeDirectory, "outbox", "state", "alpha.json")));
    }

    [Fact]
    public async Task ProcessAndRequestStatusCommandsExposeStructuredReceipts()
    {
        using var fixture = await TestFixture.CreateAsync();
        var inbox = Directory.CreateDirectory(System.IO.Path.Combine(fixture.ExchangeDirectory, "inbox")).FullName;
        await File.WriteAllTextAsync(
            System.IO.Path.Combine(inbox, "request.md"),
            CreateRequest("cli-request", fixture.HeadSha),
            TestContext.Current.CancellationToken);

        var processExitCode = await fixture.Application.RunAsync(
            ["project", "process-requests", "alpha", "--json"],
            inputIsRedirected: true,
            TestContext.Current.CancellationToken);

        Assert.Equal(0, processExitCode);
        using (var json = JsonDocument.Parse(fixture.Output.ToString()))
        {
            var receipt = json.RootElement.GetProperty("items")[0].GetProperty("receipt");
            Assert.Equal("completed", receipt.GetProperty("outcome").GetString());
            Assert.Equal("cli-request", receipt.GetProperty("requestId").GetString());
        }

        fixture.Output.GetStringBuilder().Clear();
        var statusExitCode = await fixture.Application.RunAsync(
            ["project", "request-status", "alpha", "cli-request", "--json"],
            inputIsRedirected: true,
            TestContext.Current.CancellationToken);

        Assert.Equal(0, statusExitCode);
        using var status = JsonDocument.Parse(fixture.Output.ToString());
        Assert.Equal("completed", status.RootElement.GetProperty("outcome").GetString());
        Assert.Equal("cli-request", status.RootElement.GetProperty("requestId").GetString());
        Assert.Empty(fixture.Error.ToString());
    }

    [Fact]
    public async Task ProcessRequestsForUnknownProjectReturnsStructuredError()
    {
        using var fixture = await TestFixture.CreateAsync();

        var exitCode = await fixture.Application.RunAsync(
            ["project", "process-requests", "missing", "--json"],
            inputIsRedirected: true,
            TestContext.Current.CancellationToken);

        Assert.Equal(2, exitCode);
        Assert.Empty(fixture.Error.ToString());
        using var json = JsonDocument.Parse(fixture.Output.ToString());
        Assert.Equal("project.not_found", json.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task InteractiveMenuCanRefreshProjectState()
    {
        using var fixture = await TestFixture.CreateAsync("7" + Environment.NewLine + "alpha" + Environment.NewLine + "0" + Environment.NewLine);

        var exitCode = await fixture.Application.RunAsync(
            [],
            inputIsRedirected: false,
            TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains("State report updated", fixture.Output.ToString(), StringComparison.Ordinal);
        Assert.True(File.Exists(System.IO.Path.Combine(fixture.ExchangeDirectory, "outbox", "state", "alpha.md")));
        Assert.Empty(fixture.Error.ToString());
    }

    [Fact]
    public async Task ProfileCommandsConfigureListRunAndRemoveProfile()
    {
        using var fixture = await TestFixture.CreateAsync();
        var addExitCode = await fixture.Application.RunAsync([
            "project", "profile", "add", "alpha",
            "--id", "fast-tests",
            "--executable", "dotnet",
            "--working-directory", ".",
            "--timeout-seconds", "60",
            "--arg", "test project.sln",
            "--allow-request",
            "--json"], true, TestContext.Current.CancellationToken);

        Assert.Equal(0, addExitCode);
        using (var profileJson = JsonDocument.Parse(fixture.Output.ToString()))
        {
            Assert.Equal("fast-tests", profileJson.RootElement.GetProperty("id").GetString());
            Assert.Equal("test project.sln", profileJson.RootElement.GetProperty("arguments")[0].GetString());
        }

        fixture.Output.GetStringBuilder().Clear();
        Assert.Equal(0, await fixture.Application.RunAsync(
            ["project", "profile", "list", "alpha", "--json"], true, TestContext.Current.CancellationToken));
        using (var profileList = JsonDocument.Parse(fixture.Output.ToString()))
        {
            Assert.Equal("fast-tests", profileList.RootElement[0].GetProperty("id").GetString());
        }

        fixture.Output.GetStringBuilder().Clear();
        Assert.Equal(0, await fixture.Application.RunAsync(
            ["project", "test", "alpha", "fast-tests", "--json"], true, TestContext.Current.CancellationToken));
        using (var run = JsonDocument.Parse(fixture.Output.ToString()))
        {
            Assert.Equal("passed", run.RootElement.GetProperty("outcome").GetString());
            Assert.Equal(fixture.HeadSha, run.RootElement.GetProperty("testedHeadSha").GetString());
            Assert.False(run.RootElement.GetProperty("isStale").GetBoolean());
        }

        fixture.Output.GetStringBuilder().Clear();
        Assert.Equal(0, await fixture.Application.RunAsync(
            ["project", "profile", "remove", "alpha", "fast-tests"], true, TestContext.Current.CancellationToken));
        Assert.Contains("Removed test profile", fixture.Output.ToString(), StringComparison.Ordinal);
        Assert.Empty(fixture.Error.ToString());
    }

    [Fact]
    public async Task InteractiveMenuCanRunConfiguredTestProfile()
    {
        using var fixture = await TestFixture.CreateAsync(
            "10" + Environment.NewLine + "alpha" + Environment.NewLine + "fast-tests" + Environment.NewLine + "0" + Environment.NewLine,
            includeProfile: true);

        var exitCode = await fixture.Application.RunAsync([], false, TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains("Passed:", fixture.Output.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.True(Directory.Exists(System.IO.Path.Combine(fixture.ExchangeDirectory, "outbox", "tests")));
        Assert.Empty(fixture.Error.ToString());
    }

    private static string CreateRequest(string requestId, string headSha)
    {
        var json = JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            requestId,
            projectId = "alpha",
            action = "refresh-state",
            branch = "main",
            expectedHeadSha = headSha,
            createdAtUtc = "2026-12-03T10:00:00Z"
        }, RequestJsonOptions);
        return $"<!-- pushdalimits-request:v1{Environment.NewLine}{json}{Environment.NewLine}-->{Environment.NewLine}";
    }

    private static readonly JsonSerializerOptions RequestJsonOptions = new() { WriteIndented = true };

    private sealed class TestFixture : IDisposable
    {
        private readonly GitTestRepository _repository;
        private readonly ProjectRegistry _registry;

        private TestFixture(
            GitTestRepository repository,
            ProjectRegistry registry,
            string exchangeDirectory,
            string headSha,
            CliApplication application,
            StringWriter output,
            StringWriter error)
        {
            _repository = repository;
            _registry = registry;
            ExchangeDirectory = exchangeDirectory;
            HeadSha = headSha;
            Application = application;
            Output = output;
            Error = error;
        }

        public string ExchangeDirectory { get; }

        public string HeadSha { get; }

        public CliApplication Application { get; }

        public StringWriter Output { get; }

        public StringWriter Error { get; }

        public static async Task<TestFixture> CreateAsync(string input = "", bool includeProfile = false)
        {
            var repository = new GitTestRepository();
            repository.CreateFile("readme.txt", "initial\n");
            var headSha = repository.Commit("initial");
            var exchangeDirectory = System.IO.Path.Combine(repository.WorkspaceRoot, "exchange");
            Directory.CreateDirectory(exchangeDirectory);
            var registry = new ProjectRegistry(
                new JsonAppConfigurationStore(System.IO.Path.Combine(repository.WorkspaceRoot, "config.json")));
            await registry.InitializeAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
            var profile = new TestProfileRegistration("fast-tests", "dotnet", ["test"], ".", 30, ["PATH"]);
            await registry.AddAsync(
                new ProjectRegistration("alpha", "Alpha", repository.Root, exchangeDirectory)
                {
                    AllowedAgentActions = ["refresh-state"],
                    TestProfiles = includeProfile ? [profile] : []
                },
                TestContext.Current.CancellationToken).ConfigureAwait(false);

            var gitStatus = new GitStatusService(registry, new GitRepositoryInspector(new GitCommandRunner()));
            var exchangeStore = new FileAgentExchangeStore();
            var testProfileService = new TestProfileService(registry, gitStatus, new FakeTestProfileRunner(), exchangeStore, exchangeStore);
            var output = new StringWriter();
            var error = new StringWriter();
            var application = new CliApplication(
                registry,
                new StringReader(input),
                output,
                error,
                gitStatus,
                new GitRepositoryDiscovery(),
                new AgentExchangeService(registry, gitStatus, exchangeStore, testProfileService: testProfileService),
                testProfileService);
            return new TestFixture(repository, registry, exchangeDirectory, headSha, application, output, error);
        }

        public void Dispose()
        {
            _registry.Dispose();
            _repository.Dispose();
            Output.Dispose();
            Error.Dispose();
        }
    }

    private sealed class FakeTestProfileRunner : ITestProfileRunner
    {
        public Task<TestProfileExecution> RunAsync(
            TestProfileRegistration profile,
            string workingDirectory,
            CancellationToken cancellationToken = default)
        {
            var now = DateTimeOffset.UtcNow;
            return Task.FromResult(new TestProfileExecution(
                now,
                now.AddMilliseconds(5),
                5,
                0,
                TestProfileOutcome.Passed,
                "all tests passed",
                string.Empty,
                false,
                null,
                null));
        }
    }
}
