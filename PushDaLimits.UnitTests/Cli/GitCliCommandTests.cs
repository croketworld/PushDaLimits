using System.Text.Json;
using PushDaLimits.Cli;
using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.Git;
using PushDaLimits.Core.Projects;
using PushDaLimits.Infrastructure.Configuration;
using PushDaLimits.Infrastructure.Git;
using PushDaLimits.UnitTests.Helpers;

namespace PushDaLimits.UnitTests.Cli;

public sealed class GitCliCommandTests
{
    [Fact]
    public void ParsesProjectStatusWithJsonOption()
    {
        var result = CliCommandParser.Parse(["project", "status", "alpha", "--json"]);

        Assert.True(result.IsSuccess);
        Assert.Equal(CliCommandKind.ProjectStatus, result.Command!.Kind);
        Assert.Equal("alpha", result.Command.Id);
        Assert.True(result.Command.Json);
    }

    [Fact]
    public void ParsesBoundedProjectDiscoveryOptions()
    {
        var result = CliCommandParser.Parse([
            "project", "discover",
            "--root", "C:/work",
            "--max-depth", "4",
            "--json"
        ]);

        Assert.True(result.IsSuccess);
        Assert.Equal(CliCommandKind.ProjectDiscover, result.Command!.Kind);
        Assert.Equal("C:/work", result.Command.RepositoryPath);
        Assert.Equal(4, result.Command.MaxDepth);
        Assert.True(result.Command.Json);
    }

    [Fact]
    public void RejectsInvalidDiscoveryDepth()
    {
        var result = CliCommandParser.Parse([
            "project", "discover",
            "--root", "C:/work",
            "--max-depth", "-1"
        ]);

        Assert.False(result.IsSuccess);
        Assert.Contains("max-depth", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void ParsesOptionalRemoteOnProjectRegistration()
    {
        var result = CliCommandParser.Parse([
            "project", "add",
            "--id", "alpha",
            "--name", "Alpha",
            "--repo", "C:/work/repo",
            "--exchange-dir", "C:/work/exchange",
            "--remote", "upstream"
        ]);

        Assert.True(result.IsSuccess);
        Assert.Equal("upstream", result.Command!.RemoteName);
    }

    [Fact]
    public async Task ProjectStatusCommandReturnsStructuredLocalSnapshot()
    {
        using var repository = new GitTestRepository();
        repository.CreateFile("readme.txt", "hello");
        var head = repository.Commit("initial");
        var exchange = Directory.CreateDirectory(System.IO.Path.Combine(repository.WorkspaceRoot, "exchange")).FullName;
        using var registry = new ProjectRegistry(
            new JsonAppConfigurationStore(System.IO.Path.Combine(repository.WorkspaceRoot, "config.json")));
        await registry.InitializeAsync(TestContext.Current.CancellationToken);
        await registry.AddAsync(
            new ProjectRegistration("alpha", "Alpha", repository.Root, exchange),
            TestContext.Current.CancellationToken);

        var output = new StringWriter();
        var error = new StringWriter();
        var application = new CliApplication(
            registry,
            new StringReader(string.Empty),
            output,
            error,
            gitStatusService: new GitStatusService(registry, new GitRepositoryInspector(new GitCommandRunner())));

        var exitCode = await application.RunAsync(
            ["project", "status", "alpha", "--json"],
            inputIsRedirected: true,
            TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Empty(error.ToString());
        using var json = JsonDocument.Parse(output.ToString());
        var snapshot = json.RootElement;
        Assert.Equal(head, snapshot.GetProperty("headSha").GetString());
        Assert.Equal("main", snapshot.GetProperty("branch").GetString());
        Assert.False(snapshot.GetProperty("isDirty").GetBoolean());
        Assert.Equal("noUpstream", snapshot.GetProperty("upstreamState").GetString());
    }

    [Fact]
    public async Task ProjectStatusReportsGitFailuresAsJsonWithoutWritingToStderr()
    {
        using var temp = new TemporaryDirectory();
        var repositoryPath = temp.CreateDirectory("plain-folder");
        var exchangePath = temp.CreateDirectory("exchange");
        using var registry = new ProjectRegistry(
            new JsonAppConfigurationStore(System.IO.Path.Combine(temp.Path, "config.json")));
        await registry.InitializeAsync(TestContext.Current.CancellationToken);
        await registry.AddAsync(
            new ProjectRegistration("plain", "Plain folder", repositoryPath, exchangePath),
            TestContext.Current.CancellationToken);

        var output = new StringWriter();
        var error = new StringWriter();
        var application = new CliApplication(
            registry,
            new StringReader(string.Empty),
            output,
            error,
            gitStatusService: new GitStatusService(
                registry,
                new GitRepositoryInspector(new GitCommandRunner())));

        var exitCode = await application.RunAsync(
            ["project", "status", "plain", "--json"],
            inputIsRedirected: true,
            TestContext.Current.CancellationToken);

        Assert.Equal(4, exitCode);
        Assert.Empty(error.ToString());
        using var json = JsonDocument.Parse(output.ToString());
        Assert.Equal("git.not_repository", json.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task ProjectDiscoverCommandReturnsCandidatesWithoutRegisteringThem()
    {
        using var repository = new GitTestRepository();
        using var registry = new ProjectRegistry(
            new JsonAppConfigurationStore(System.IO.Path.Combine(repository.WorkspaceRoot, "config.json")));
        await registry.InitializeAsync(TestContext.Current.CancellationToken);
        var output = new StringWriter();
        var application = new CliApplication(
            registry,
            new StringReader(string.Empty),
            output,
            new StringWriter(),
            repositoryDiscovery: new GitRepositoryDiscovery());

        var exitCode = await application.RunAsync(
            ["project", "discover", "--root", repository.WorkspaceRoot, "--max-depth", "0", "--json"],
            inputIsRedirected: true,
            TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        using var json = JsonDocument.Parse(output.ToString());
        var repositories = json.RootElement.GetProperty("repositories");
        Assert.Equal(1, repositories.GetArrayLength());
        Assert.Equal(repository.Root, repositories[0].GetProperty("path").GetString(), StringComparer.OrdinalIgnoreCase);
        Assert.Empty(await registry.ListAsync(TestContext.Current.CancellationToken));
    }
}
