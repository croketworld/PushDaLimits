namespace PushDaLimits.Core.Git;

public sealed record RepositorySnapshot(
    string ProjectId,
    string RepositoryRoot,
    string? Branch,
    bool IsDetachedHead,
    string? HeadSha,
    bool HasCommit,
    IReadOnlyList<WorkingTreePath> Changes,
    string? SelectedRemote,
    string? Upstream,
    UpstreamComparisonState UpstreamState,
    int? Ahead,
    int? Behind,
    DateTimeOffset CapturedAtUtc,
    IReadOnlyList<string> Warnings)
{
    public bool IsDirty => Changes.Count > 0;

    public int StagedCount => Changes.Count(change => change.IsStaged);

    public int UnstagedCount => Changes.Count(change => change.IsUnstaged);

    public int UntrackedCount => Changes.Count(change => change.IsUntracked);

    public int ConflictCount => Changes.Count(change => change.IsConflicted);
}
