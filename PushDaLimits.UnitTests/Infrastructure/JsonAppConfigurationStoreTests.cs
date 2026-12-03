using PushDaLimits.Core.Configuration;
using PushDaLimits.Infrastructure.Configuration;
using PushDaLimits.UnitTests.Helpers;

namespace PushDaLimits.UnitTests.Infrastructure;

public sealed class JsonAppConfigurationStoreTests
{
    [Fact]
    public async Task MissingConfigurationLoadsAsEmptyAndCanBeCreated()
    {
        using var temp = new TemporaryDirectory();
        var path = System.IO.Path.Combine(temp.Path, "settings", "config.json");
        var store = new JsonAppConfigurationStore(path);

        var configuration = await store.LoadAsync(TestContext.Current.CancellationToken);
        await store.SaveAsync(configuration, TestContext.Current.CancellationToken);

        Assert.Equal(AppConfiguration.CurrentSchemaVersion, configuration.SchemaVersion);
        Assert.True(File.Exists(path));
        Assert.True(await store.ExistsAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SaveAndLoadPreservesRegisteredProjects()
    {
        using var temp = new TemporaryDirectory();
        var path = System.IO.Path.Combine(temp.Path, "config.json");
        var store = new JsonAppConfigurationStore(path);
        var project = new ProjectRegistration("alpha", "Alpha", temp.Path, temp.Path);

        await store.SaveAsync(new AppConfiguration { Projects = [project] }, TestContext.Current.CancellationToken);
        var loaded = await store.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(project, Assert.Single(loaded.Projects));
    }

    [Fact]
    public async Task MalformedJsonRaisesActionableConfigurationException()
    {
        using var temp = new TemporaryDirectory();
        var path = System.IO.Path.Combine(temp.Path, "config.json");
        await File.WriteAllTextAsync(path, "{ this is not json", TestContext.Current.CancellationToken);
        var store = new JsonAppConfigurationStore(path);

        var exception = await Assert.ThrowsAsync<ConfigurationStoreException>(() => store.LoadAsync(TestContext.Current.CancellationToken));

        Assert.Contains("valid JSON", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
    [Fact]
    public async Task MissingSchemaVersionIsRejectedAsInvalidConfigurationJson()
    {
        using var temp = new TemporaryDirectory();
        var path = System.IO.Path.Combine(temp.Path, "config.json");
        await File.WriteAllTextAsync(path, """{"projects":[]}""", TestContext.Current.CancellationToken);
        var store = new JsonAppConfigurationStore(path);

        var exception = await Assert.ThrowsAsync<ConfigurationStoreException>(
            () => store.LoadAsync(TestContext.Current.CancellationToken));

        Assert.Contains("valid JSON", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
