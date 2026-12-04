using System.Text;
using System.Text.Json;
using PushDaLimits.Core.AgentExchange;
using PushDaLimits.Core.Git;
using PushDaLimits.Core.TestProfiles;
using PushDaLimits.Infrastructure.AgentExchange;
using PushDaLimits.UnitTests.Helpers;

namespace PushDaLimits.UnitTests.AgentExchange;

public sealed class FileAgentExchangeStoreTests
{
    [Fact]
    public async Task ClaimsRequestMovesItToProcessingAndThenDone()
    {
        using var temp = new TemporaryDirectory();
        var exchangeDirectory = temp.CreateDirectory("exchange");
        var inbox = Directory.CreateDirectory(System.IO.Path.Combine(exchangeDirectory, "inbox")).FullName;
        var requestPath = System.IO.Path.Combine(inbox, "agent-request.md");
        await File.WriteAllTextAsync(requestPath, "small payload", TestContext.Current.CancellationToken);
        var store = new FileAgentExchangeStore();

        using var projectLock = store.AcquireProjectLock(exchangeDirectory, TestContext.Current.CancellationToken);
        var claim = await store.ClaimNextAsync(exchangeDirectory, TestContext.Current.CancellationToken);

        Assert.NotNull(claim);
        Assert.True(Guid.TryParseExact(claim.Token, "N", out _));
        Assert.Equal("small payload", Encoding.UTF8.GetString(claim.Payload!.Value.Span));
        Assert.False(File.Exists(requestPath));
        Assert.True(File.Exists(System.IO.Path.Combine(exchangeDirectory, "processing", claim.Token + ".md")));

        await store.MoveToTerminalAsync(exchangeDirectory, claim.Token, succeeded: true, TestContext.Current.CancellationToken);

        Assert.True(File.Exists(System.IO.Path.Combine(exchangeDirectory, "done", claim.Token + ".md")));
        Assert.False(await store.HasPendingAsync(exchangeDirectory, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task OversizedQueueFileIsClaimedWithoutReadingItsContents()
    {
        using var temp = new TemporaryDirectory();
        var exchangeDirectory = temp.CreateDirectory("exchange");
        var inbox = Directory.CreateDirectory(System.IO.Path.Combine(exchangeDirectory, "inbox")).FullName;
        await File.WriteAllBytesAsync(
            System.IO.Path.Combine(inbox, "large.md"),
            new byte[AgentExchangeContract.MaximumRequestBytes + 1],
            TestContext.Current.CancellationToken);
        var store = new FileAgentExchangeStore();

        using var projectLock = store.AcquireProjectLock(exchangeDirectory, TestContext.Current.CancellationToken);
        var claim = await store.ClaimNextAsync(exchangeDirectory, TestContext.Current.CancellationToken);

        Assert.NotNull(claim);
        Assert.Null(claim.Payload);
        Assert.Equal("request.size.exceeded", claim.ErrorCode);
    }

    [Fact]
    public async Task ReportProjectionsAreAtomicUtf8AndContainShaAndTimestamp()
    {
        using var temp = new TemporaryDirectory();
        var exchangeDirectory = temp.CreateDirectory("exchange");
        var report = CreateReport();
        var store = new FileAgentExchangeStore();

        var paths = await store.WriteStateReportAsync(exchangeDirectory, report, TestContext.Current.CancellationToken);

        Assert.Equal("outbox/state/alpha.md", paths.MarkdownPath);
        Assert.Equal("outbox/state/alpha.json", paths.JsonPath);
        var markdownPath = System.IO.Path.Combine(exchangeDirectory, "outbox", "state", "alpha.md");
        var jsonPath = System.IO.Path.Combine(exchangeDirectory, "outbox", "state", "alpha.json");
        var markdownBytes = await File.ReadAllBytesAsync(markdownPath, TestContext.Current.CancellationToken);
        var markdown = Encoding.UTF8.GetString(markdownBytes);
        Assert.False(markdownBytes.AsSpan().StartsWith(Encoding.UTF8.Preamble));
        Assert.Contains(new string('a', 40), markdown, StringComparison.Ordinal);
        Assert.Contains("2026-12-03T10:00:00.0000000+00:00", markdown, StringComparison.Ordinal);
        Assert.EndsWith("\n", markdown, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(jsonPath, TestContext.Current.CancellationToken));
        Assert.Equal(new string('a', 40), json.RootElement.GetProperty("headSha").GetString());
        Assert.Equal("2026-12-03T10:00:00+00:00", json.RootElement.GetProperty("generatedAtUtc").GetString());
        Assert.Empty(Directory.EnumerateFiles(System.IO.Path.GetDirectoryName(markdownPath)!, "*.tmp"));
    }

    [Fact]
    public async Task WritingReceiptCreatesMarkdownAndJsonLookupProjections()
    {
        using var temp = new TemporaryDirectory();
        var exchangeDirectory = temp.CreateDirectory("exchange");
        var receipt = new AgentRequestReceipt(
            AgentExchangeContract.CurrentSchemaVersion,
            "operation-1",
            "request-1",
            "alpha",
            AgentRequestOutcome.Completed,
            "request.completed",
            "The state report was refreshed.",
            new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 3, 10, 0, 1, TimeSpan.Zero),
            new string('a', 40),
            "outbox/state/alpha.md",
            "outbox/state/alpha.json");
        var store = new FileAgentExchangeStore();

        await store.WriteReceiptAsync(exchangeDirectory, receipt, TestContext.Current.CancellationToken);

        var operationDirectory = System.IO.Path.Combine(exchangeDirectory, "outbox", "operations");
        var markdownPath = Assert.Single(Directory.GetFiles(operationDirectory, "*.md"));
        var jsonPath = Assert.Single(Directory.GetFiles(operationDirectory, "*.json"));
        Assert.Contains("request-1", await File.ReadAllTextAsync(markdownPath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(receipt, await store.FindReceiptAsync(exchangeDirectory, "request-1", TestContext.Current.CancellationToken));
        Assert.EndsWith(".json", jsonPath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TestRunHistoryIsStoredByProfileShaAndRunIdWithEscapedMarkdown()
    {
        using var temp = new TemporaryDirectory();
        var exchangeDirectory = temp.CreateDirectory("exchange");
        var headSha = new string('b', 40);
        var runId = Guid.NewGuid().ToString("N");
        var run = new TestRunRecord(
            TestProfileContract.ResultSchemaVersion,
            runId,
            "alpha",
            "fast-tests",
            headSha,
            headSha,
            false,
            new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 4, 10, 0, 1, TimeSpan.Zero),
            1_000,
            0,
            TestProfileOutcome.Passed,
            "result\n```\n# still process output",
            string.Empty,
            false,
            null,
            null,
            null,
            null);
        var store = new FileAgentExchangeStore();

        var paths = await store.WriteAsync(exchangeDirectory, run, TestContext.Current.CancellationToken);

        Assert.Equal($"outbox/tests/fast-tests/{headSha}/{runId}.md", paths.MarkdownPath);
        Assert.Equal($"outbox/tests/fast-tests/{headSha}/{runId}.json", paths.JsonPath);
        var markdownPath = System.IO.Path.Combine(exchangeDirectory, paths.MarkdownPath.Replace('/', System.IO.Path.DirectorySeparatorChar));
        var jsonPath = System.IO.Path.Combine(exchangeDirectory, paths.JsonPath.Replace('/', System.IO.Path.DirectorySeparatorChar));
        var markdown = await File.ReadAllTextAsync(markdownPath, TestContext.Current.CancellationToken);
        Assert.Contains("Tested HEAD:", markdown, StringComparison.Ordinal);
        Assert.Contains("````", markdown, StringComparison.Ordinal);
        Assert.Contains("# still process output", markdown, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(jsonPath, TestContext.Current.CancellationToken));
        Assert.Equal(headSha, json.RootElement.GetProperty("testedHeadSha").GetString());
        Assert.Equal("passed", json.RootElement.GetProperty("outcome").GetString());
        Assert.Equal(paths.MarkdownPath, json.RootElement.GetProperty("markdownPath").GetString());
    }

    [Fact]
    public async Task CancelledReportWriteLeavesNoPartialProjectionOrTemporaryFile()
    {
        using var temp = new TemporaryDirectory();
        var exchangeDirectory = temp.CreateDirectory("exchange");
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync().ConfigureAwait(true);
        var store = new FileAgentExchangeStore();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => store.WriteStateReportAsync(exchangeDirectory, CreateReport(), cancellation.Token));

        var stateDirectory = System.IO.Path.Combine(exchangeDirectory, "outbox", "state");
        Assert.False(File.Exists(System.IO.Path.Combine(stateDirectory, "alpha.md")));
        Assert.False(File.Exists(System.IO.Path.Combine(stateDirectory, "alpha.json")));
        Assert.Empty(Directory.GetFiles(stateDirectory, "*.tmp"));
    }

    [Fact]
    public async Task RejectsReportProjectIdThatWouldEscapeStateDirectory()
    {
        using var temp = new TemporaryDirectory();
        var exchangeDirectory = temp.CreateDirectory("exchange");
        var store = new FileAgentExchangeStore();

        await Assert.ThrowsAsync<AgentExchangeStorageException>(
            () => store.WriteStateReportAsync(exchangeDirectory, CreateReport("../outside"), TestContext.Current.CancellationToken));

        Assert.False(File.Exists(System.IO.Path.Combine(temp.Path, "outside.md")));
        Assert.False(File.Exists(System.IO.Path.Combine(temp.Path, "outside.json")));
    }

    [Fact]
    public void MarkdownStateReportEscapesControlCharactersInBranchNames()
    {
        var report = CreateReport(branch: "main\n# injected ` heading");

        var markdown = AgentStateReportSerializer.ToMarkdown(report);

        Assert.DoesNotContain("\n# injected", markdown, StringComparison.Ordinal);
        Assert.Contains("Branch: `main # injected &#96; heading`", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void ProjectLockPreventsConcurrentRequestProcessing()
    {
        using var temp = new TemporaryDirectory();
        var exchangeDirectory = temp.CreateDirectory("exchange");
        var store = new FileAgentExchangeStore();
        using var firstLock = store.AcquireProjectLock(exchangeDirectory, TestContext.Current.CancellationToken);

        var exception = Assert.Throws<AgentExchangeStorageException>(
            () => store.AcquireProjectLock(exchangeDirectory, TestContext.Current.CancellationToken));

        Assert.Contains("already working", exception.Message, StringComparison.Ordinal);
    }

    private static AgentStateReport CreateReport(string projectId = "alpha", string? branch = "feature/refresh") =>
        new(
            AgentExchangeContract.CurrentSchemaVersion,
            projectId,
            new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero),
            branch,
            false,
            new string('a', 40),
            false,
            0,
            0,
            0,
            0,
            0,
            false,
            UpstreamComparisonState.NoUpstream,
            null,
            null,
            "unknown",
            []);
}
