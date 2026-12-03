using PushDaLimits.Core.Configuration;

namespace PushDaLimits.Core.Git;

public interface IGitRepositoryInspector
{
    Task<RepositorySnapshot> InspectAsync(
        ProjectRegistration project,
        CancellationToken cancellationToken = default);
}
