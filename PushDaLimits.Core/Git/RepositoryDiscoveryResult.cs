namespace PushDaLimits.Core.Git;

public sealed record RepositoryDiscoveryResult(
    string Root,
    int RequestedMaxDepth,
    int DirectoriesVisited,
    bool IsComplete,
    bool IsTruncated,
    IReadOnlyList<DiscoveredRepository> Repositories,
    IReadOnlyList<string> Warnings);
