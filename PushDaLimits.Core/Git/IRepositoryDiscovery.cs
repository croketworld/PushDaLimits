namespace PushDaLimits.Core.Git;

public interface IRepositoryDiscovery
{
    Task<IReadOnlyList<DiscoveredRepository>> FindRepositoriesAsync(
        string root,
        int maxDepth,
        CancellationToken cancellationToken = default);
}
