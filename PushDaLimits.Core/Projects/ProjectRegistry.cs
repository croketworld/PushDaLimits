using PushDaLimits.Core.Configuration;

namespace PushDaLimits.Core.Projects;

public sealed class ProjectRegistry
{
    private readonly IAppConfigurationStore _configurationStore;
    private readonly AppConfigurationValidator _validator;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public ProjectRegistry(IAppConfigurationStore configurationStore, AppConfigurationValidator validator)
    {
        _configurationStore = configurationStore;
        _validator = validator;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (await _configurationStore.ExistsAsync(cancellationToken))
            {
                _ = await LoadValidatedAsync(cancellationToken);
                return;
            }

            await _configurationStore.SaveAsync(new AppConfiguration(), cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<ProjectRegistration>> ListAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var configuration = await LoadValidatedAsync(cancellationToken);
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
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var configuration = await LoadValidatedAsync(cancellationToken);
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
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var configuration = await LoadValidatedAsync(cancellationToken);
            var updated = configuration with
            {
                Projects = [.. configuration.Projects, project]
            };

            ValidateOrThrow(updated);
            await _configurationStore.SaveAsync(updated, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> RemoveAsync(string id, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var configuration = await _configurationStore.LoadAsync(cancellationToken);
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

            var updated = configuration with
            {
                Projects = projects
                    .Where(project => !string.Equals(project.Id, id, StringComparison.OrdinalIgnoreCase))
                    .ToList()
            };

            ValidateOrThrow(updated);
            await _configurationStore.SaveAsync(updated, cancellationToken);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }
    private async Task<AppConfiguration> LoadValidatedAsync(CancellationToken cancellationToken)
    {
        var configuration = await _configurationStore.LoadAsync(cancellationToken);
        ValidateOrThrow(configuration);
        return configuration;
    }

    private void ValidateOrThrow(AppConfiguration configuration)
    {
        var validation = _validator.Validate(configuration);
        if (!validation.IsValid)
        {
            throw new ConfigurationValidationException(validation.Issues);
        }
    }
}
