namespace PushDaLimits.Core.Git;

public sealed record RepositoryDiscoveryResult(
    string Root,
    int RequestedMaxDepth,
    int DirectoriesVisited,
    bool IsComplete,
    bool IsTruncated,
    IList<DiscoveredRepository> Repositories,
    IList<string> Warnings);
