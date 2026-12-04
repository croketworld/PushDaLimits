using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.TestProfiles;
using PushDaLimits.UnitTests.Helpers;

namespace PushDaLimits.UnitTests.Configuration;

public sealed class TestProfileConfigurationTests
{
    [Fact]
    public void AcceptsProfileWithProjectRelativeWorkingDirectoryAndSeparateArguments()
    {
        using var temp = new TemporaryDirectory();
        var repository = temp.CreateDirectory("repo");
        Directory.CreateDirectory(System.IO.Path.Combine(repository, "tests"));
        var project = CreateProject(repository, temp.CreateDirectory("exchange"),
        [
            new TestProfileRegistration(
                "fast-tests",
                "dotnet",
                ["test", "PushDaLimits.sln", "--filter", "FullyQualifiedName~A Test"],
                "tests",
                300,
                ["PATH", "DOTNET_ROOT"])
        ]);

        var validation = AppConfigurationValidator.Validate(new AppConfiguration { Projects = [project] });

        Assert.True(validation.IsValid, string.Join(Environment.NewLine, validation.Issues.Select(issue => issue.Message)));
    }

    [Theory]
    [InlineData("../outside", 300, "test-profile.working-directory.invalid")]
    [InlineData(".", 0, "test-profile.timeout.invalid")]
    [InlineData(".", 300, "test-profile.output-limit.invalid")]
    public void RejectsUnsafeProfileConfiguration(string workingDirectory, int timeout, string issueCode)
    {
        using var temp = new TemporaryDirectory();
        var repository = temp.CreateDirectory("repo");
        var profile = new TestProfileRegistration(
            "fast-tests",
            "dotnet",
            ["test"],
            workingDirectory,
            timeout,
            ["PATH"])
        {
            MaximumOutputCharacters = issueCode == "test-profile.output-limit.invalid" ? 0 : TestProfileRegistration.DefaultMaximumOutputCharacters
        };
        var project = CreateProject(repository, temp.CreateDirectory("exchange"), [profile]);

        var validation = AppConfigurationValidator.Validate(new AppConfiguration { Projects = [project] });

        Assert.Contains(validation.Issues, issue => issue.Code == issueCode);
    }

    [Fact]
    public void RejectsDuplicateProfileAndEnvironmentEntries()
    {
        using var temp = new TemporaryDirectory();
        var repository = temp.CreateDirectory("repo");
        var exchange = temp.CreateDirectory("exchange");
        var profile = new TestProfileRegistration(
            "fast-tests",
            "dotnet",
            ["test"],
            ".",
            300,
            ["PATH", "PATH"]);
        var project = CreateProject(repository, exchange, [profile, profile]);

        var validation = AppConfigurationValidator.Validate(new AppConfiguration { Projects = [project] });

        Assert.Contains(validation.Issues, issue => issue.Code == "test-profile.id.duplicate");
        Assert.Contains(validation.Issues, issue => issue.Code == "test-profile.environment.duplicate");
    }

    private static ProjectRegistration CreateProject(
        string repository,
        string exchange,
        IReadOnlyList<TestProfileRegistration> profiles) =>
        new("alpha", "Alpha", repository, exchange)
        {
            TestProfiles = profiles
        };
}
