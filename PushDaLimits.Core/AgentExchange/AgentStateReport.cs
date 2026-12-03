using PushDaLimits.Core.Git;

namespace PushDaLimits.Core.AgentExchange;

public sealed record AgentStateReport(
    int SchemaVersion,
    string ProjectId,
    DateTimeOffset GeneratedAtUtc,
    string? Branch,
    bool IsDetachedHead,
    string? HeadSha,
    bool IsDirty,
    int? TotalChangeCount,
    int? TotalStagedCount,
    int? TotalUnstagedCount,
    int? TotalUntrackedCount,
    int? TotalConflictCount,
    bool ChangesTruncated,
    UpstreamComparisonState UpstreamState,
    int? Ahead,
    int? Behind,
    string DataFreshness,
    IReadOnlyList<string> Warnings)
{
    public static AgentStateReport From(ProjectGitStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        var snapshot = status.Snapshot;
        var warnings = snapshot.Warnings.Count == 0
            ? Array.Empty<string>()
            : ["Git reported warnings; run project status locally for details."];

        return new AgentStateReport(
            AgentExchangeContract.CurrentSchemaVersion,
            status.Project.Id,
            snapshot.CapturedAtUtc.ToUniversalTime(),
            snapshot.Branch,
            snapshot.IsDetachedHead,
            snapshot.HeadSha,
            snapshot.IsDirty,
            snapshot.TotalChangeCount,
            snapshot.TotalStagedCount,
            snapshot.TotalUnstagedCount,
            snapshot.TotalUntrackedCount,
            snapshot.TotalConflictCount,
            snapshot.ChangesTruncated,
            snapshot.UpstreamState,
            snapshot.Ahead,
            snapshot.Behind,
            "unknown",
            warnings);
    }
}
