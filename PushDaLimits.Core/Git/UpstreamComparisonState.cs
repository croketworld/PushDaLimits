namespace PushDaLimits.Core.Git;

public enum UpstreamComparisonState
{
    NoUpstream,
    TrackingReferenceMissing,
    Unavailable,
    Equal,
    Ahead,
    Behind,
    Diverged
}
