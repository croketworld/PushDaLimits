using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.TestProfiles;
using PushDaLimits.Infrastructure.Configuration;
using PushDaLimits.UnitTests.Helpers;
using System.Text.Json;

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

        var loadedProject = Assert.Single(loaded.Projects);
        Assert.Equal(project.Id, loadedProject.Id);
        Assert.Equal(project.Name, loadedProject.Name);
        Assert.Equal(project.RepositoryPath, loadedProject.RepositoryPath);
        Assert.Equal(project.ExchangeDirectory, loadedProject.ExchangeDirectory);
        Assert.Empty(loadedProject.AllowedAgentActions!);
        Assert.Empty(loadedProject.TestProfiles!);
    }

    [Fact]
    public async Task LegacyProjectConfigurationDefaultsAgentActionsToDisabled()
    {
        using var temp = new TemporaryDirectory();
        var path = System.IO.Path.Combine(temp.Path, "config.json");
        var json = JsonSerializer.Serialize(new
        {
            schemaVersion = AppConfiguration.CurrentSchemaVersion,
            projects = new[]
            {
                new
                {
                    id = "alpha",
                    name = "Alpha",
                    repositoryPath = temp.Path,
                    exchangeDirectory = temp.Path
                }
            }
        });
        await File.WriteAllTextAsync(path, json, TestContext.Current.CancellationToken);
        var store = new JsonAppConfigurationStore(path);

        var loaded = await store.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Empty(Assert.Single(loaded.Projects).AllowedAgentActions!);
        Assert.Empty(Assert.Single(loaded.Projects).TestProfiles!);
    }

    [Fact]
    public async Task SaveAndLoadPreservesTestProfileArgumentsAndPolicy()
    {
        using var temp = new TemporaryDirectory();
        var path = System.IO.Path.Combine(temp.Path, "config.json");
        var store = new JsonAppConfigurationStore(path);
        var profile = new TestProfileRegistration(
            "fast-tests",
            "dotnet",
            ["test", "file with spaces.sln", "--filter", "Name~A Test"],
            ".",
            300,
            ["PATH", "DOTNET_ROOT"])
        {
            MaximumOutputCharacters = 8_192
        };
        var project = new ProjectRegistration("alpha", "Alpha", temp.Path, temp.Path)
        {
            AllowedAgentActions = ["run-test-profile"],
            TestProfiles = [profile]
        };
        await store.SaveAsync(new AppConfiguration { Projects = [project] }, TestContext.Current.CancellationToken);

        var loaded = await store.LoadAsync(TestContext.Current.CancellationToken);

        var loadedProject = Assert.Single(loaded.Projects);
        var loadedProfile = Assert.Single(loadedProject.TestProfiles!);
        Assert.Equal(profile.Arguments, loadedProfile.Arguments);
        Assert.Equal(profile.AllowedEnvironmentVariables, loadedProfile.AllowedEnvironmentVariables);
        Assert.Equal(profile.MaximumOutputCharacters, loadedProfile.MaximumOutputCharacters);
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
