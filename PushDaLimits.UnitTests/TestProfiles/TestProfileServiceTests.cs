using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.Git;
using PushDaLimits.Core.Projects;
using PushDaLimits.Core.TestProfiles;
using PushDaLimits.Infrastructure.AgentExchange;
using PushDaLimits.Infrastructure.Configuration;
using PushDaLimits.Infrastructure.Git;
using PushDaLimits.UnitTests.Helpers;

namespace PushDaLimits.UnitTests.TestProfiles;

public sealed class TestProfileServiceTests
{
    [Fact]
    public async Task PersistsTestRunTiedToCleanHeadAndReturnsReportPaths()
    {
        using var fixture = await Fixture.CreateAsync();

        var result = await fixture.Service.RunAsync("alpha", "fast-tests", cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal(fixture.HeadSha, result.TestedHeadSha);
        Assert.Equal(fixture.HeadSha, result.CurrentHeadSha);
        Assert.False(result.IsStale);
        Assert.Equal(TestProfileOutcome.Passed, result.Outcome);
        Assert.StartsWith($"outbox/tests/fast-tests/{fixture.HeadSha}/", result.MarkdownPath, StringComparison.Ordinal);
        Assert.True(File.Exists(System.IO.Path.Combine(fixture.ExchangeDirectory, result.MarkdownPath!.Replace('/', System.IO.Path.DirectorySeparatorChar))));
        Assert.True(File.Exists(System.IO.Path.Combine(fixture.ExchangeDirectory, result.JsonPath!.Replace('/', System.IO.Path.DirectorySeparatorChar))));
        Assert.True(fixture.Runner.WasCalled);
    }

    [Fact]
    public async Task RejectsDirtyRepositoryWithoutRunningOrPersistingResult()
    {
        using var fixture = await Fixture.CreateAsync();
        fixture.Repository.CreateFile("uncommitted.txt", "not part of HEAD");

        var exception = await Assert.ThrowsAsync<TestProfileOperationException>(
            () => fixture.Service.RunAsync("alpha", "fast-tests", cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("test.repository.dirty", exception.Code);
        Assert.False(fixture.Runner.WasCalled);
        Assert.Empty(Directory.GetFiles(System.IO.Path.Combine(fixture.ExchangeDirectory, "outbox", "tests"), "*.json", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task RejectsRequestWithStaleShaBeforeLaunchingProfile()
    {
        using var fixture = await Fixture.CreateAsync();

        var exception = await Assert.ThrowsAsync<TestProfileOperationException>(
            () => fixture.Service.RunAsync(
                "alpha",
                "fast-tests",
                expectedBranch: "main",
                expectedHeadSha: new string('f', 40),
                cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("test.head.stale", exception.Code);
        Assert.False(fixture.Runner.WasCalled);
    }

    [Fact]
    public async Task MarksResultStaleWhenRepositoryChangesDuringTestRun()
    {
        using var fixture = await Fixture.CreateAsync();
        fixture.Runner.BeforeReturn = () =>
        {
            fixture.Repository.CreateFile("after-start.txt", "created while the test was running");
            fixture.Repository.Commit("concurrent commit");
        };

        var result = await fixture.Service.RunAsync("alpha", "fast-tests", cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal(fixture.HeadSha, result.TestedHeadSha);
        Assert.NotEqual(fixture.HeadSha, result.CurrentHeadSha);
        Assert.True(result.IsStale);
        Assert.Equal(TestProfileOutcome.Passed, result.Outcome);
    }

    [Fact]
    public async Task RejectsMissingProfileWithStableCode()
    {
        using var fixture = await Fixture.CreateAsync();

        var exception = await Assert.ThrowsAsync<TestProfileOperationException>(
            () => fixture.Service.RunAsync("alpha", "missing", cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("test.profile.not_found", exception.Code);
        Assert.False(fixture.Runner.WasCalled);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly ProjectRegistry _registry;

        private Fixture(
            GitTestRepository repository,
            string exchangeDirectory,
            ProjectRegistry registry,
            TestProfileService service,
            FakeRunner runner,
            string headSha)
        {
            Repository = repository;
            ExchangeDirectory = exchangeDirectory;
            _registry = registry;
            Service = service;
            Runner = runner;
            HeadSha = headSha;
        }

        public GitTestRepository Repository { get; }
        public string ExchangeDirectory { get; }
        public TestProfileService Service { get; }
        public FakeRunner Runner { get; }
        public string HeadSha { get; }

        public static async Task<Fixture> CreateAsync()
        {
            var repository = new GitTestRepository();
            repository.CreateFile("readme.txt", "initial\n");
            var headSha = repository.Commit("initial");
            var exchangeDirectory = System.IO.Path.Combine(repository.WorkspaceRoot, "exchange");
            Directory.CreateDirectory(exchangeDirectory);
            var profile = new TestProfileRegistration("fast-tests", "dotnet", ["test"], ".", 60, ["PATH"]);
            var registry = new ProjectRegistry(new JsonAppConfigurationStore(System.IO.Path.Combine(repository.WorkspaceRoot, "config.json")));
            await registry.InitializeAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
            await registry.AddAsync(
                new ProjectRegistration("alpha", "Alpha", repository.Root, exchangeDirectory)
                {
                    TestProfiles = [profile]
                },
                TestContext.Current.CancellationToken).ConfigureAwait(false);
            var status = new GitStatusService(registry, new GitRepositoryInspector(new GitCommandRunner()));
            var store = new FileAgentExchangeStore();
            var runner = new FakeRunner();
            var service = new TestProfileService(registry, status, runner, store, store);
            return new Fixture(repository, exchangeDirectory, registry, service, runner, headSha);
        }

        public void Dispose()
        {
            _registry.Dispose();
            Repository.Dispose();
        }
    }

    private sealed class FakeRunner : ITestProfileRunner
    {
        public bool WasCalled { get; private set; }
        public Action? BeforeReturn { get; set; }

        public Task<TestProfileExecution> RunAsync(
            TestProfileRegistration profile,
            string workingDirectory,
            CancellationToken cancellationToken = default)
        {
            WasCalled = true;
            BeforeReturn?.Invoke();
            var now = DateTimeOffset.UtcNow;
            return Task.FromResult(new TestProfileExecution(
                now,
                now.AddMilliseconds(10),
                10,
                0,
                TestProfileOutcome.Passed,
                "passed",
                string.Empty,
                false,
                null,
                null));
        }
    }
}
