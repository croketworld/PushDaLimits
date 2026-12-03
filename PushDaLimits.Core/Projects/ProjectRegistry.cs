using System.Collections.ObjectModel;
using PushDaLimits.Core.Configuration;

namespace PushDaLimits.Core.Projects;

public sealed class ProjectRegistry : IDisposable
{
    private readonly IAppConfigurationStore _configurationStore;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public ProjectRegistry(IAppConfigurationStore configurationStore)
    {
        _configurationStore = configurationStore ?? throw new ArgumentNullException(nameof(configurationStore));
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await _configurationStore.ExistsAsync(cancellationToken).ConfigureAwait(false))
            {
                _ = await LoadValidatedAsync(cancellationToken).ConfigureAwait(false);
                return;
            }

            await _configurationStore.SaveAsync(new AppConfiguration(), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IList<ProjectRegistration>> ListAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var configuration = await LoadValidatedAsync(cancellationToken).ConfigureAwait(false);
            return configuration.Projects.ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ProjectRegistration?> FindAsync(string id, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var configuration = await LoadValidatedAsync(cancellationToken).ConfigureAwait(false);
            return configuration.Projects.FirstOrDefault(project =>
                string.Equals(project.Id, id, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task AddAsync(ProjectRegistration project, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var configuration = await LoadValidatedAsync(cancellationToken).ConfigureAwait(false);
            var projects = new Collection<ProjectRegistration>(configuration.Projects.ToList());
            projects.Add(project);
            var updated = configuration with
            {
                Projects = projects
            };

            ValidateOrThrow(updated);
            await _configurationStore.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> RemoveAsync(string id, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var configuration = await _configurationStore.LoadAsync(cancellationToken).ConfigureAwait(false);
            if (configuration.SchemaVersion != AppConfiguration.CurrentSchemaVersion || configuration.Projects is null)
            {
                ValidateOrThrow(configuration);
            }

            var projects = configuration.Projects ?? [];
            var existing = projects.FirstOrDefault(project =>
                project is not null
                && string.Equals(project.Id, id, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                ValidateOrThrow(configuration);
                return false;
            }

            var remainingProjects = projects
                .Where(project => !string.Equals(project.Id, id, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var updated = configuration with
            {
                Projects = new Collection<ProjectRegistration>(remainingProjects)
            };

            ValidateOrThrow(updated);
            await _configurationStore.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }
    private async Task<AppConfiguration> LoadValidatedAsync(CancellationToken cancellationToken)
    {
        var configuration = await _configurationStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        ValidateOrThrow(configuration);
        return configuration;
    }

    private static void ValidateOrThrow(AppConfiguration configuration)
    {
        var validation = AppConfigurationValidator.Validate(configuration);
        if (!validation.IsValid)
        {
            throw new ConfigurationValidationException(validation.Issues);
        }
    }

    public void Dispose() => _gate.Dispose();
}
