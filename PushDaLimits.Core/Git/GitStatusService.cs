using PushDaLimits.Core.Projects;

namespace PushDaLimits.Core.Git;

public sealed class GitStatusService
{
    private readonly ProjectRegistry _projectRegistry;
    private readonly IGitRepositoryInspector _repositoryInspector;

    public GitStatusService(ProjectRegistry projectRegistry, IGitRepositoryInspector repositoryInspector)
    {
        _projectRegistry = projectRegistry;
        _repositoryInspector = repositoryInspector;
    }

    public async Task<ProjectGitStatus?> InspectAsync(
        string projectId,
        CancellationToken cancellationToken = default)
    {
        var project = await _projectRegistry.FindAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (project is null)
        {
            return null;
        }

        var snapshot = await _repositoryInspector.InspectAsync(project, cancellationToken).ConfigureAwait(false);
        return new ProjectGitStatus(project, snapshot);
    }
}
