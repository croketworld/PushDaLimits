using PushDaLimits.Core.Configuration;
using PushDaLimits.UnitTests.Helpers;

namespace PushDaLimits.UnitTests.Configuration;

public sealed class AppConfigurationValidatorTests
{
    [Fact]
    public void EmptyConfigurationIsValid()
    {
        var result = AppConfigurationValidator.Validate(new AppConfiguration());

        Assert.True(result.IsValid);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void UnsupportedSchemaVersionIsRejected()
    {
        var result = AppConfigurationValidator.Validate(new AppConfiguration { SchemaVersion = 99 });

        Assert.Contains(result.Issues, issue => issue.Code == "configuration.version.unsupported");
    }

    [Fact]
    public void RelativePathsAreRejected()
    {
        using var temp = new TemporaryDirectory();
        var exchange = temp.CreateDirectory("exchange");
        var project = new ProjectRegistration("alpha", "Alpha", "relative/repo", exchange);

        var result = AppConfigurationValidator.Validate(new AppConfiguration { Projects = [project] });

        Assert.Contains(result.Issues, issue => issue.Code == "project.repository.absolute");
    }

    [Fact]
    public void DuplicateProjectIdsAreComparedWithoutCaseSensitivity()
    {
        using var temp = new TemporaryDirectory();
        var first = CreateProject("alpha", temp, "repo-a", "exchange-a");
        var second = CreateProject("ALPHA", temp, "repo-b", "exchange-b");

        var result = AppConfigurationValidator.Validate(new AppConfiguration
        {
            Projects = [first, second]
        });

        Assert.Contains(result.Issues, issue => issue.Code == "project.id.duplicate");
        Assert.Contains(result.Issues, issue => issue.Code == "project.id.invalid");
    }

    [Fact]
    public void MissingRepositoryAndExchangeDirectoriesAreReported()
    {
        using var temp = new TemporaryDirectory();
        var project = new ProjectRegistration(
            "alpha",
            "Alpha",
            System.IO.Path.Combine(temp.Path, "missing-repo"),
            System.IO.Path.Combine(temp.Path, "missing-exchange"));

        var result = AppConfigurationValidator.Validate(new AppConfiguration { Projects = [project] });

        Assert.Contains(result.Issues, issue => issue.Code == "project.repository.missing");
        Assert.Contains(result.Issues, issue => issue.Code == "project.exchange.missing");
    }

    [Fact]
    public void FilesystemRootCannotBeAnExchangeDirectory()
    {
        using var temp = new TemporaryDirectory();
        var repository = temp.CreateDirectory("repo");
        var root = System.IO.Path.GetPathRoot(repository)!;
        var project = new ProjectRegistration("alpha", "Alpha", repository, root);

        var result = AppConfigurationValidator.Validate(new AppConfiguration { Projects = [project] });

        Assert.Contains(result.Issues, issue => issue.Code == "project.exchange.root");
    }

    [Fact]
    public void SameRepositoryCannotBeRegisteredTwice()
    {
        using var temp = new TemporaryDirectory();
        var repository = temp.CreateDirectory("repo");
        var exchangeA = temp.CreateDirectory("exchange-a");
        var exchangeB = temp.CreateDirectory("exchange-b");
        var projects = new[]
        {
            new ProjectRegistration("alpha", "Alpha", repository, exchangeA),
            new ProjectRegistration("beta", "Beta", repository, exchangeB)
        };

        var result = AppConfigurationValidator.Validate(new AppConfiguration { Projects = [.. projects] });

        Assert.Contains(result.Issues, issue => issue.Code == "project.repository.duplicate");
    }

    [Fact]
    public void SameExchangeDirectoryCannotBeSharedBetweenProjects()
    {
        using var temp = new TemporaryDirectory();
        var repositoryA = temp.CreateDirectory("repo-a");
        var repositoryB = temp.CreateDirectory("repo-b");
        var exchange = temp.CreateDirectory("shared-exchange");
        var projects = new[]
        {
            new ProjectRegistration("alpha", "Alpha", repositoryA, exchange),
            new ProjectRegistration("beta", "Beta", repositoryB, exchange)
        };

        var result = AppConfigurationValidator.Validate(new AppConfiguration { Projects = [.. projects] });

        Assert.Contains(result.Issues, issue => issue.Code == "project.exchange.duplicate");
    }

    [Fact]
    public void AgentActionAllowlistRejectsInvalidAndDuplicateEntries()
    {
        using var temp = new TemporaryDirectory();
        var project = CreateProject("alpha", temp, "repo", "exchange") with
        {
            AllowedAgentActions = ["refresh-state", "refresh-state", "Run Command"]
        };

        var result = AppConfigurationValidator.Validate(new AppConfiguration { Projects = [project] });

        Assert.Contains(result.Issues, issue => issue.Code == "project.agent-action.invalid");
        Assert.Contains(result.Issues, issue => issue.Code == "project.agent-action.duplicate");
    }

    [Fact]
    public void AgentActionsAreDisabledByDefaultForNewRegistrations()
    {
        var project = new ProjectRegistration("alpha", "Alpha", "C:/repo", "C:/exchange");

        Assert.Empty(project.AllowedAgentActions!);
    }

    private static ProjectRegistration CreateProject(string id, TemporaryDirectory temp, string repoName, string exchangeName)
    {
        return new ProjectRegistration(
            id,
            id,
            temp.CreateDirectory(repoName),
            temp.CreateDirectory(exchangeName));
    }
}
