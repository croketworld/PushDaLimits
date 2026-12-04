using PushDaLimits.Core.Git;
using PushDaLimits.Core.Projects;
using PushDaLimits.Core.TestProfiles;

namespace PushDaLimits.Core.AgentExchange;

public sealed class AgentExchangeService(
    ProjectRegistry projectRegistry,
    GitStatusService gitStatusService,
    IAgentExchangeStore exchangeStore,
    TimeProvider? timeProvider = null,
    TestProfileService? testProfileService = null)
{
    private readonly ProjectRegistry _projectRegistry = projectRegistry ?? throw new ArgumentNullException(nameof(projectRegistry));
    private readonly GitStatusService _gitStatusService = gitStatusService ?? throw new ArgumentNullException(nameof(gitStatusService));
    private readonly IAgentExchangeStore _exchangeStore = exchangeStore ?? throw new ArgumentNullException(nameof(exchangeStore));
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly TestProfileService? _testProfileService = testProfileService;

    public async Task<AgentStateSyncResult?> SyncStateAsync(
        string projectId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectId);
        var project = await _projectRegistry.FindAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (project is null)
        {
            return null;
        }

        using var projectLock = _exchangeStore.AcquireProjectLock(project.ExchangeDirectory, cancellationToken);
        var status = await _gitStatusService.InspectAsync(project.Id, cancellationToken).ConfigureAwait(false);
        if (status is null)
        {
            return null;
        }

        var report = AgentStateReport.From(status);
        var paths = await _exchangeStore
            .WriteStateReportAsync(project.ExchangeDirectory, report, cancellationToken)
            .ConfigureAwait(false);
        return new AgentStateSyncResult(report, paths.MarkdownPath, paths.JsonPath);
    }

    public async Task<AgentRequestBatchResult?> ProcessRequestsAsync(
        string projectId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectId);
        var project = await _projectRegistry.FindAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (project is null)
        {
            return null;
        }

        using var projectLock = _exchangeStore.AcquireProjectLock(project.ExchangeDirectory, cancellationToken);
        var items = new List<AgentRequestProcessingItem>();
        while (items.Count < AgentExchangeContract.MaximumRequestsPerBatch)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var claim = await _exchangeStore
                .ClaimNextAsync(project.ExchangeDirectory, cancellationToken)
                .ConfigureAwait(false);
            if (claim is null)
            {
                break;
            }

            items.Add(await ProcessClaimAsync(project, claim, cancellationToken).ConfigureAwait(false));
        }

        var morePending = items.Count == AgentExchangeContract.MaximumRequestsPerBatch
            && await _exchangeStore.HasPendingAsync(project.ExchangeDirectory, cancellationToken).ConfigureAwait(false);
        return new AgentRequestBatchResult(items, morePending);
    }

    public async Task<AgentRequestReceipt?> GetRequestStatusAsync(
        string projectId,
        string requestId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectId);
        if (!AgentRequestParser.IsValidRequestId(requestId))
        {
            return null;
        }

        var project = await _projectRegistry.FindAsync(projectId, cancellationToken).ConfigureAwait(false);
        return project is null
            ? null
            : await _exchangeStore
                .FindReceiptAsync(project.ExchangeDirectory, requestId, cancellationToken)
                .ConfigureAwait(false);
    }

    private async Task<AgentRequestProcessingItem> ProcessClaimAsync(
        PushDaLimits.Core.Configuration.ProjectRegistration project,
        AgentRequestClaim claim,
        CancellationToken cancellationToken)
    {
        var startedAt = _timeProvider.GetUtcNow();
        AgentRequest? request = null;
        AgentRequestReceipt receipt;
        var succeeded = false;

        if (claim.ErrorCode is not null)
        {
            receipt = CreateReceipt(
                claim,
                project.Id,
                null,
                AgentRequestOutcome.Rejected,
                claim.ErrorCode,
                claim.ErrorMessage ?? "The request file could not be read.",
                startedAt);
        }
        else
        {
            try
            {
                request = AgentRequestParser.Parse(claim.Payload!.Value.Span);
                var previousReceipt = await _exchangeStore
                    .FindReceiptAsync(project.ExchangeDirectory, request.RequestId, cancellationToken)
                    .ConfigureAwait(false);
                if (previousReceipt is not null)
                {
                    await _exchangeStore
                        .MoveToTerminalAsync(
                            project.ExchangeDirectory,
                            claim.Token,
                            previousReceipt.Outcome == AgentRequestOutcome.Completed,
                            cancellationToken)
                        .ConfigureAwait(false);
                    return new AgentRequestProcessingItem(previousReceipt, IsDuplicate: true);
                }

                receipt = await ExecuteRequestAsync(project, claim, request, startedAt, cancellationToken).ConfigureAwait(false);
                succeeded = receipt.Outcome == AgentRequestOutcome.Completed;
            }
            catch (AgentRequestParseException exception)
            {
                receipt = CreateReceipt(
                    claim,
                    project.Id,
                    request?.RequestId,
                    AgentRequestOutcome.Rejected,
                    exception.Code,
                    exception.Message,
                    startedAt);
            }
            catch (GitOperationException exception)
            {
                receipt = CreateReceipt(
                    claim,
                    project.Id,
                    request?.RequestId,
                    AgentRequestOutcome.Failed,
                    $"git.{GitErrorToken(exception.Kind)}",
                    "Git inspection failed while processing the request.",
                    startedAt);
            }
        }

        await _exchangeStore.WriteReceiptAsync(project.ExchangeDirectory, receipt, cancellationToken).ConfigureAwait(false);
        await _exchangeStore
            .MoveToTerminalAsync(project.ExchangeDirectory, claim.Token, succeeded, cancellationToken)
            .ConfigureAwait(false);
        return new AgentRequestProcessingItem(receipt, IsDuplicate: false);
    }

    private async Task<AgentRequestReceipt> ExecuteRequestAsync(
        PushDaLimits.Core.Configuration.ProjectRegistration project,
        AgentRequestClaim claim,
        AgentRequest request,
        DateTimeOffset startedAt,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(request.ProjectId, project.Id, StringComparison.Ordinal))
        {
            return CreateReceipt(
                claim,
                project.Id,
                request.RequestId,
                AgentRequestOutcome.Rejected,
                "request.project.mismatch",
                "The request project ID does not match the project exchange directory.",
                startedAt);
        }

        var refreshState = request.SchemaVersion == AgentExchangeContract.RequestSchemaVersionV1
            && string.Equals(request.Action, "refresh-state", StringComparison.Ordinal);
        var runTestProfile = request.SchemaVersion == AgentExchangeContract.RequestSchemaVersionV2
            && string.Equals(request.Action, TestProfileContract.AgentRequestAction, StringComparison.Ordinal)
            && request.Profile is not null;
        if (!refreshState && !runTestProfile)
        {
            return CreateReceipt(
                claim,
                project.Id,
                request.RequestId,
                AgentRequestOutcome.Rejected,
                "request.action.unsupported",
                "This action is not available in the current release.",
                startedAt);
        }

        if (project.AllowedAgentActions?.Contains(request.Action, StringComparer.Ordinal) != true)
        {
            return CreateReceipt(
                claim,
                project.Id,
                request.RequestId,
                AgentRequestOutcome.Rejected,
                "request.action.denied",
                "The action is not enabled in the registered project policy.",
                startedAt);
        }

        var status = await _gitStatusService.InspectAsync(project.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new GitOperationException(
                GitFailureKind.RepositoryMissing,
                "The registered project could not be inspected.");
        var snapshot = status.Snapshot;
        if (!string.Equals(request.Branch, snapshot.IsDetachedHead ? "HEAD" : snapshot.Branch, StringComparison.Ordinal))
        {
            return CreateReceipt(
                claim,
                project.Id,
                request.RequestId,
                AgentRequestOutcome.Rejected,
                "request.branch.stale",
                "The request branch no longer matches the current local checkout.",
                startedAt,
                snapshot.HeadSha);
        }

        if (snapshot.HeadSha is null
            || !string.Equals(request.ExpectedHeadSha, snapshot.HeadSha, StringComparison.OrdinalIgnoreCase))
        {
            return CreateReceipt(
                claim,
                project.Id,
                request.RequestId,
                AgentRequestOutcome.Rejected,
                "request.head.stale",
                "The request expected HEAD no longer matches the current local commit.",
                startedAt,
                snapshot.HeadSha);
        }

        if (runTestProfile)
        {
            if (_testProfileService is null)
            {
                return CreateReceipt(
                    claim,
                    project.Id,
                    request.RequestId,
                    AgentRequestOutcome.Rejected,
                    "request.action.unsupported",
                    "Test profile execution is not configured in this host.",
                    startedAt,
                    snapshot.HeadSha);
            }

            TestRunRecord result;
            try
            {
                result = await _testProfileService.RunForRequestAsync(
                    project,
                    request.Profile!,
                    request.Branch,
                    request.ExpectedHeadSha,
                    claim.Token,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (TestProfileOperationException exception)
            {
                return CreateReceipt(
                    claim,
                    project.Id,
                    request.RequestId,
                    AgentRequestOutcome.Rejected,
                    exception.Code,
                    exception.Message,
                    startedAt,
                    snapshot.HeadSha);
            }

            var passed = result.Outcome == TestProfileOutcome.Passed && !result.IsStale;
            var runOutcome = passed ? AgentRequestOutcome.Completed : AgentRequestOutcome.Failed;
            var outcomeName = GetOutcomeName(result.Outcome);
            var resultCode = result.IsStale ? "test.result.stale" : $"test.result.{outcomeName}";
            var resultMessage = $"Test profile '{result.ProfileId}' finished with {outcomeName}; report: {result.MarkdownPath}";
            return CreateReceipt(
                claim,
                project.Id,
                request.RequestId,
                runOutcome,
                resultCode,
                resultMessage,
                startedAt,
                result.TestedHeadSha);
        }

        var report = AgentStateReport.From(status);
        var paths = await _exchangeStore
            .WriteStateReportAsync(project.ExchangeDirectory, report, cancellationToken)
            .ConfigureAwait(false);
        return CreateReceipt(
            claim,
            project.Id,
            request.RequestId,
            AgentRequestOutcome.Completed,
            "request.completed",
            "The local state report was refreshed.",
            startedAt,
            snapshot.HeadSha,
            paths.MarkdownPath,
            paths.JsonPath);
    }

    private AgentRequestReceipt CreateReceipt(
        AgentRequestClaim claim,
        string projectId,
        string? requestId,
        AgentRequestOutcome outcome,
        string code,
        string message,
        DateTimeOffset startedAt,
        string? headSha = null,
        string? stateMarkdownPath = null,
        string? stateJsonPath = null) =>
        new(
            AgentExchangeContract.CurrentSchemaVersion,
            claim.Token,
            requestId,
            projectId,
            outcome,
            code,
            message,
            startedAt,
            _timeProvider.GetUtcNow(),
            headSha,
            stateMarkdownPath,
            stateJsonPath);

    private static string GetOutcomeName(TestProfileOutcome outcome) => outcome switch
    {
        TestProfileOutcome.Passed => "passed",
        TestProfileOutcome.Failed => "failed",
        TestProfileOutcome.TimedOut => "timedout",
        TestProfileOutcome.Cancelled => "cancelled",
        TestProfileOutcome.StartFailed => "startfailed",
        _ => "unknown"
    };

    private static string GitErrorToken(GitFailureKind kind) => kind switch
    {
        GitFailureKind.GitNotInstalled => "not_installed",
        GitFailureKind.RepositoryMissing => "repository_missing",
        GitFailureKind.NotRepository => "not_repository",
        GitFailureKind.Timeout => "timeout",
        _ => "operation_failed"
    };
}
