namespace PushDaLimits.Core.Git;

public interface IRepositoryDiscovery
{
    Task<RepositoryDiscoveryResult> FindRepositoriesAsync(
        string root,
        int maxDepth,
        CancellationToken cancellationToken = default);
}
