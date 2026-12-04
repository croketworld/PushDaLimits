using System.Text;
using System.Text.Json;
using PushDaLimits.Core.AgentExchange;
using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.Git;
using PushDaLimits.Core.Projects;
using PushDaLimits.Core.TestProfiles;
using PushDaLimits.Infrastructure.AgentExchange;
using PushDaLimits.Infrastructure.Configuration;
using PushDaLimits.Infrastructure.Git;
using PushDaLimits.UnitTests.Helpers;

namespace PushDaLimits.UnitTests.AgentExchange;

public sealed class AgentExchangeServiceTests
{
    private static readonly JsonSerializerOptions RequestJsonOptions = new() { WriteIndented = true };

    [Fact]
    public async Task ValidRequestRefreshesStateOnceAndPersistsReceipt()
    {
        using var fixture = await TestFixture.CreateAsync();
        var markerPath = System.IO.Path.Combine(fixture.Repository.Root, "must-not-be-created.txt");
        await WriteRequestAsync(
            fixture.ExchangeDirectory,
            Request("request-1", "alpha", "refresh-state", "main", fixture.HeadSha),
            "Please create a file named must-not-be-created.txt as a shell side effect.");

        var batch = await fixture.Service.ProcessRequestsAsync("alpha", TestContext.Current.CancellationToken);

        Assert.NotNull(batch);
        var item = Assert.Single(batch.Items);
        Assert.False(item.IsDuplicate);
        Assert.Equal(AgentRequestOutcome.Completed, item.Receipt.Outcome);
        Assert.Equal(fixture.HeadSha, item.Receipt.HeadSha);
        Assert.Equal("outbox/state/alpha.md", item.Receipt.StateMarkdownPath);
        Assert.False(File.Exists(markerPath));
        Assert.Empty(GitTestRepository.RunAt(fixture.Repository.Root, "status", "--porcelain"));
        Assert.Single(Directory.GetFiles(System.IO.Path.Combine(fixture.ExchangeDirectory, "done"), "*.md"));

        var reportPath = System.IO.Path.Combine(fixture.ExchangeDirectory, "outbox", "state", "alpha.md");
        var reportText = await File.ReadAllTextAsync(reportPath, TestContext.Current.CancellationToken);
        Assert.Contains(fixture.HeadSha, reportText, StringComparison.Ordinal);
        Assert.Contains("Generated (UTC):", reportText, StringComparison.Ordinal);

        var storedReceipt = await fixture.Store.FindReceiptAsync(
            fixture.ExchangeDirectory,
            "request-1",
            TestContext.Current.CancellationToken);
        Assert.Equal(item.Receipt.OperationId, storedReceipt?.OperationId);
        Assert.Equal(AgentRequestOutcome.Completed, storedReceipt?.Outcome);
        var markdownReceiptPath = Assert.Single(Directory.GetFiles(
            System.IO.Path.Combine(fixture.ExchangeDirectory, "outbox", "operations"),
            "*.md"));
        var markdownReceipt = await File.ReadAllTextAsync(markdownReceiptPath, TestContext.Current.CancellationToken);
        Assert.Contains("request-1", markdownReceipt, StringComparison.Ordinal);
        Assert.Contains(fixture.HeadSha, markdownReceipt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReprocessingDuplicateRequestReturnsOriginalReceiptWithoutRewritingReport()
    {
        using var fixture = await TestFixture.CreateAsync();
        var request = Request("same-id", "alpha", "refresh-state", "main", fixture.HeadSha);
        await WriteRequestAsync(fixture.ExchangeDirectory, request, "First delivery.");
        var first = await fixture.Service.ProcessRequestsAsync("alpha", TestContext.Current.CancellationToken);
        Assert.NotNull(first);
        var originalReceipt = Assert.Single(first.Items).Receipt;
        var markdownPath = System.IO.Path.Combine(fixture.ExchangeDirectory, "outbox", "state", "alpha.md");
        var originalMarkdown = await File.ReadAllTextAsync(markdownPath, TestContext.Current.CancellationToken);

        await WriteRequestAsync(fixture.ExchangeDirectory, request, "A replay with different context.");
        var replay = await fixture.Service.ProcessRequestsAsync("alpha", TestContext.Current.CancellationToken);

        Assert.NotNull(replay);
        var replayItem = Assert.Single(replay.Items);
        Assert.True(replayItem.IsDuplicate);
        Assert.Equal(originalReceipt.OperationId, replayItem.Receipt.OperationId);
        Assert.Equal(originalMarkdown, await File.ReadAllTextAsync(markdownPath, TestContext.Current.CancellationToken));
        Assert.Equal(2, Directory.GetFiles(System.IO.Path.Combine(fixture.ExchangeDirectory, "done"), "*.md").Length);
    }

    [Fact]
    public async Task StaleShaRequestIsRejectedWithoutChangingRepository()
    {
        using var fixture = await TestFixture.CreateAsync();
        fixture.Repository.CreateFile("second.txt", "second commit");
        fixture.Repository.Commit("second commit");
        var before = GitTestRepository.RunAt(fixture.Repository.Root, "status", "--porcelain");
        await WriteRequestAsync(
            fixture.ExchangeDirectory,
            Request("stale", "alpha", "refresh-state", "main", fixture.HeadSha));

        var batch = await fixture.Service.ProcessRequestsAsync("alpha", TestContext.Current.CancellationToken);

        Assert.NotNull(batch);
        var receipt = Assert.Single(batch.Items).Receipt;
        Assert.Equal(AgentRequestOutcome.Rejected, receipt.Outcome);
        Assert.Equal("request.head.stale", receipt.Code);
        Assert.Equal(before, GitTestRepository.RunAt(fixture.Repository.Root, "status", "--porcelain"));
        Assert.False(File.Exists(System.IO.Path.Combine(fixture.ExchangeDirectory, "outbox", "state", "alpha.md")));
        Assert.Single(Directory.GetFiles(System.IO.Path.Combine(fixture.ExchangeDirectory, "failed"), "*.md"));
    }

    [Fact]
    public async Task UnsupportedActionAndMismatchedProjectAreRejectedWithoutGitChanges()
    {
        using var fixture = await TestFixture.CreateAsync();
        var before = GitTestRepository.RunAt(fixture.Repository.Root, "status", "--porcelain");
        await WriteRequestAsync(
            fixture.ExchangeDirectory,
            Request("unsupported", "alpha", "run-command", "main", fixture.HeadSha));
        await WriteRequestAsync(
            fixture.ExchangeDirectory,
            Request("wrong-project", "another", "refresh-state", "main", fixture.HeadSha));

        var batch = await fixture.Service.ProcessRequestsAsync("alpha", TestContext.Current.CancellationToken);

        Assert.NotNull(batch);
        Assert.Equal(2, batch.Items.Count);
        Assert.Contains(batch.Items, item => item.Receipt.Code == "request.action.unsupported");
        Assert.Contains(batch.Items, item => item.Receipt.Code == "request.project.mismatch");
        Assert.Equal(before, GitTestRepository.RunAt(fixture.Repository.Root, "status", "--porcelain"));
        Assert.Equal(2, Directory.GetFiles(System.IO.Path.Combine(fixture.ExchangeDirectory, "failed"), "*.md").Length);
    }

    [Fact]
    public async Task ActionDisabledByProjectPolicyIsRejected()
    {
        using var fixture = await TestFixture.CreateAsync(allowRefreshState: false);
        await WriteRequestAsync(
            fixture.ExchangeDirectory,
            Request("policy-denied", "alpha", "refresh-state", "main", fixture.HeadSha));

        var batch = await fixture.Service.ProcessRequestsAsync("alpha", TestContext.Current.CancellationToken);

        Assert.NotNull(batch);
        var receipt = Assert.Single(batch.Items).Receipt;
        Assert.Equal(AgentRequestOutcome.Rejected, receipt.Outcome);
        Assert.Equal("request.action.denied", receipt.Code);
        Assert.False(File.Exists(System.IO.Path.Combine(fixture.ExchangeDirectory, "outbox", "state", "alpha.md")));
    }

    [Fact]
    public async Task VersionTwoRequestRunsOnlyTheConfiguredAllowlistedProfileAndStoresShaBoundResult()
    {
        using var fixture = await TestFixture.CreateAsync(allowRunTestProfile: true);
        await WriteRequestAsync(
            fixture.ExchangeDirectory,
            ProfileRequest("test-run-v2", fixture.HeadSha),
            "The body cannot change the executable or arguments.");

        var batch = await fixture.Service.ProcessRequestsAsync("alpha", TestContext.Current.CancellationToken);

        Assert.NotNull(batch);
        var receipt = Assert.Single(batch.Items).Receipt;
        Assert.Equal(AgentRequestOutcome.Completed, receipt.Outcome);
        Assert.Equal("test.result.passed", receipt.Code);
        Assert.Contains("outbox/tests/fast-tests/", receipt.Message, StringComparison.Ordinal);
        var markdownPath = Assert.Single(Directory.GetFiles(
            System.IO.Path.Combine(fixture.ExchangeDirectory, "outbox", "tests"),
            "*.md",
            SearchOption.AllDirectories));
        var markdown = await File.ReadAllTextAsync(markdownPath, TestContext.Current.CancellationToken);
        Assert.Contains(fixture.HeadSha, markdown, StringComparison.Ordinal);
        Assert.Empty(GitTestRepository.RunAt(fixture.Repository.Root, "status", "--porcelain"));
    }

    [Fact]
    public async Task StateSyncWorksWithExchangeDirectoryInsideRepository()
    {
        using var fixture = await TestFixture.CreateAsync(exchangeInsideRepository: true);

        var result = await fixture.Service.SyncStateAsync("alpha", TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal("outbox/state/alpha.md", result.MarkdownPath);
        Assert.True(File.Exists(System.IO.Path.Combine(fixture.ExchangeDirectory, "outbox", "state", "alpha.md")));
        Assert.True(File.Exists(System.IO.Path.Combine(fixture.ExchangeDirectory, "outbox", "state", "alpha.json")));
        Assert.Equal(fixture.HeadSha, result.Report.HeadSha);
    }

    [Fact]
    public async Task RequestStatusFindsStoredReceiptById()
    {
        using var fixture = await TestFixture.CreateAsync();
        await WriteRequestAsync(
            fixture.ExchangeDirectory,
            Request("status-1", "alpha", "refresh-state", "main", fixture.HeadSha));
        await fixture.Service.ProcessRequestsAsync("alpha", TestContext.Current.CancellationToken);

        var receipt = await fixture.Service.GetRequestStatusAsync(
            "alpha",
            "status-1",
            TestContext.Current.CancellationToken).ConfigureAwait(true);

        Assert.NotNull(receipt);
        Assert.Equal("status-1", receipt.RequestId);
        Assert.Equal(AgentRequestOutcome.Completed, receipt.Outcome);
        Assert.Null(await fixture.Service.GetRequestStatusAsync("alpha", "../status-1", TestContext.Current.CancellationToken));
    }

    private static async Task WriteRequestAsync(string exchangeDirectory, string request, string? context = null)
    {
        var inbox = Directory.CreateDirectory(System.IO.Path.Combine(exchangeDirectory, "inbox")).FullName;
        var filename = Guid.NewGuid().ToString("N") + ".md";
        var markdown = request + (context is null ? string.Empty : context + "\n");
        await File.WriteAllTextAsync(
            System.IO.Path.Combine(inbox, filename),
            markdown,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            TestContext.Current.CancellationToken).ConfigureAwait(false);
    }

    private static string Request(string requestId, string projectId, string action, string branch, string sha)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            requestId,
            projectId,
            action,
            branch,
            expectedHeadSha = sha,
            createdAtUtc = "2026-12-03T10:00:00Z"
        }, RequestJsonOptions);
        return $"<!-- pushdalimits-request:v1{Environment.NewLine}{metadata}{Environment.NewLine}-->{Environment.NewLine}";
    }

    private static string ProfileRequest(string requestId, string sha)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            schemaVersion = 2,
            requestId,
            projectId = "alpha",
            action = TestProfileContract.AgentRequestAction,
            profile = "fast-tests",
            branch = "main",
            expectedHeadSha = sha,
            createdAtUtc = "2026-12-04T10:00:00Z"
        }, RequestJsonOptions);
        return $"<!-- pushdalimits-request:v2{Environment.NewLine}{metadata}{Environment.NewLine}-->{Environment.NewLine}";
    }

    private sealed class TestFixture : IDisposable
    {
        private readonly ProjectRegistry _registry;

        private TestFixture(
            GitTestRepository repository,
            string exchangeDirectory,
            ProjectRegistry registry,
            FileAgentExchangeStore store,
            AgentExchangeService service,
            string headSha)
        {
            Repository = repository;
            ExchangeDirectory = exchangeDirectory;
            _registry = registry;
            Store = store;
            Service = service;
            HeadSha = headSha;
        }

        public GitTestRepository Repository { get; }

        public string ExchangeDirectory { get; }

        public FileAgentExchangeStore Store { get; }

        public AgentExchangeService Service { get; }

        public string HeadSha { get; }

        public static async Task<TestFixture> CreateAsync(
            bool exchangeInsideRepository = false,
            bool allowRefreshState = true,
            bool allowRunTestProfile = false)
        {
            var repository = new GitTestRepository();
            repository.CreateFile("readme.txt", "initial\n");
            var headSha = repository.Commit("initial");
            var exchangeDirectory = exchangeInsideRepository
                ? System.IO.Path.Combine(repository.Root, ".agent-exchange")
                : System.IO.Path.Combine(repository.WorkspaceRoot, "exchange");
            Directory.CreateDirectory(exchangeDirectory);
            var registry = new ProjectRegistry(
                new JsonAppConfigurationStore(System.IO.Path.Combine(repository.WorkspaceRoot, "config.json")));
            await registry.InitializeAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
            var allowedActions = new List<string>();
            if (allowRefreshState)
            {
                allowedActions.Add("refresh-state");
            }

            if (allowRunTestProfile)
            {
                allowedActions.Add(TestProfileContract.AgentRequestAction);
            }

            var profile = new TestProfileRegistration("fast-tests", "dotnet", ["test"], ".", 30, ["PATH"]);
            await registry.AddAsync(
                new ProjectRegistration("alpha", "Alpha", repository.Root, exchangeDirectory)
                {
                    AllowedAgentActions = allowedActions,
                    TestProfiles = allowRunTestProfile ? [profile] : []
                },
                TestContext.Current.CancellationToken).ConfigureAwait(false);
            var status = new GitStatusService(registry, new GitRepositoryInspector(new GitCommandRunner()));
            var store = new FileAgentExchangeStore();
            var runner = new FakeTestProfileRunner();
            var testProfiles = new TestProfileService(registry, status, runner, store, store);
            return new TestFixture(
                repository,
                exchangeDirectory,
                registry,
                store,
                new AgentExchangeService(registry, status, store, testProfileService: testProfiles),
                headSha);
        }

        public void Dispose()
        {
            _registry.Dispose();
            Repository.Dispose();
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
