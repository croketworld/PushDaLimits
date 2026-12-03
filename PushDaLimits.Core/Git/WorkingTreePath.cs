namespace PushDaLimits.Core.Git;

public sealed record WorkingTreePath(string Path, char IndexStatus, char WorktreeStatus)
{
    public bool IsStaged => IndexStatus is not (' ' or '?' or '!');

    public bool IsUnstaged => WorktreeStatus is not (' ' or '?' or '!');

    public bool IsUntracked => IndexStatus == '?' && WorktreeStatus == '?';

    public bool IsConflicted =>
        IndexStatus == 'U'
        || WorktreeStatus == 'U'
        || (IndexStatus, WorktreeStatus) is ('D', 'D') or ('A', 'U') or ('U', 'A') or ('D', 'U') or ('U', 'D') or ('A', 'A');
}
