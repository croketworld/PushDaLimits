using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.Projects;
using PushDaLimits.UnitTests.Helpers;

namespace PushDaLimits.UnitTests.Configuration;

public sealed class ProjectRegistryTests
{
    [Fact]
    public async Task InitializeCreatesAnEmptyConfiguration()
    {
        var store = new InMemoryAppConfigurationStore();
        var registry = new ProjectRegistry(store, new AppConfigurationValidator());

        await registry.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, store.SaveCount);
        Assert.Empty(await registry.ListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AddAndListRoundTripRegisteredProject()
    {
        using var temp = new TemporaryDirectory();
        var store = new InMemoryAppConfigurationStore();
        var registry = new ProjectRegistry(store, new AppConfigurationValidator());
        var project = CreateProject(temp);

        await registry.AddAsync(project, TestContext.Current.CancellationToken);
        var projects = await registry.ListAsync(TestContext.Current.CancellationToken);

        Assert.Single(projects);
        Assert.Equal(project, projects[0]);
    }

    [Fact]
    public async Task DuplicateIdIsRejectedWithoutSavingInvalidConfiguration()
    {
        using var temp = new TemporaryDirectory();
        var store = new InMemoryAppConfigurationStore();
        var registry = new ProjectRegistry(store, new AppConfigurationValidator());
        await registry.AddAsync(CreateProject(temp, id: "alpha"), TestContext.Current.CancellationToken);
        var saveCount = store.SaveCount;

        var exception = await Assert.ThrowsAsync<ConfigurationValidationException>(
            () => registry.AddAsync(CreateProject(temp, id: "ALPHA", suffix: "second"), TestContext.Current.CancellationToken));

        Assert.Contains(exception.Issues, issue => issue.Code == "project.id.duplicate");
        Assert.Equal(saveCount, store.SaveCount);
    }

    [Fact]
    public async Task RemoveOnlyUnregistersProjectAndDoesNotDeleteRepository()
    {
        using var temp = new TemporaryDirectory();
        var store = new InMemoryAppConfigurationStore();
        var registry = new ProjectRegistry(store, new AppConfigurationValidator());
        var project = CreateProject(temp);
        await registry.AddAsync(project, TestContext.Current.CancellationToken);

        var removed = await registry.RemoveAsync(project.Id, TestContext.Current.CancellationToken);

        Assert.True(removed);
        Assert.True(Directory.Exists(project.RepositoryPath));
        Assert.Empty(await registry.ListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task BrokenProjectCanBeUnregisteredWithoutDeletingExchangeFiles()
    {
        using var temp = new TemporaryDirectory();
        var store = new InMemoryAppConfigurationStore();
        var registry = new ProjectRegistry(store, new AppConfigurationValidator());
        var project = CreateProject(temp);
        await registry.AddAsync(project, TestContext.Current.CancellationToken);
        Directory.Delete(project.RepositoryPath);

        var removed = await registry.RemoveAsync(project.Id, TestContext.Current.CancellationToken);

        Assert.True(removed);
        Assert.False(Directory.Exists(project.RepositoryPath));
        Assert.True(Directory.Exists(project.ExchangeDirectory));
        Assert.Empty(await registry.ListAsync(TestContext.Current.CancellationToken));
    }
    private static ProjectRegistration CreateProject(TemporaryDirectory temp, string id = "alpha", string suffix = "first")
    {
        return new ProjectRegistration(
            id,
            "Alpha",
            temp.CreateDirectory("repo-" + suffix),
            temp.CreateDirectory("exchange-" + suffix));
    }

    private sealed class InMemoryAppConfigurationStore : IAppConfigurationStore
    {
        private AppConfiguration _configuration = new();

        public int SaveCount { get; private set; }

        public Task<AppConfiguration> LoadAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_configuration);
        }

        public Task SaveAsync(AppConfiguration configuration, CancellationToken cancellationToken = default)
        {
            _configuration = configuration;
            SaveCount++;
            return Task.CompletedTask;
        }

        public Task<bool> ExistsAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(SaveCount > 0);
        }
    }
}
